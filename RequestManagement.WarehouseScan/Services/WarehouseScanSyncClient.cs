using Grpc.Core;
using RequestManagement.Server.Controllers;
using RequestManagement.WarehouseScan.Models;

namespace RequestManagement.WarehouseScan.Services;

public sealed class WarehouseScanSyncClient(
    WarehouseScanSyncService.WarehouseScanSyncServiceClient grpcClient,
    LocalDatabaseService localDatabase,
    AuthTokenStore tokenStore)
{
    private readonly WarehouseScanSyncService.WarehouseScanSyncServiceClient _grpcClient =
        grpcClient ?? throw new ArgumentNullException(nameof(grpcClient));

    private readonly LocalDatabaseService _localDatabase =
        localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));

    private readonly AuthTokenStore _tokenStore =
        tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));

    private static readonly TimeSpan SyncTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan UploadTimeout = TimeSpan.FromMinutes(2);
    private const int UploadBatchSize = 100;

    public async Task<bool> SynchronizeAsync(CancellationToken cancellationToken = default)
    {
        var headers = CreateAuthorizationHeaders();
        var response = await _grpcClient.GetSnapshotAsync(
            new WarehouseScanSyncRequest
            {
                CurrentVersion = await _localDatabase.GetVersionAsync()
            },
            headers,
            deadline: DateTime.UtcNow.Add(SyncTimeout),
            cancellationToken: cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var synchronizedAt = DateTime.UtcNow;
        if (response.IsUpToDate)
        {
            await _localDatabase.MarkSynchronizedAsync(synchronizedAt);
            return false;
        }

        var nomenclatures = response.Nomenclatures.Select(item => new LocalNomenclature
        {
            Id = item.Id,
            Code = item.Code,
            Name = item.Name,
            Article = item.Article,
            UnitOfMeasure = item.UnitOfMeasure
        }).ToList();

        var warehouses = response.Warehouses.Select(item => new LocalWarehouse
        {
            Id = item.Id,
            Name = item.Name,
            Code = item.Code
        }).ToList();

        var stocks = response.Stocks.Select(item => new LocalStock
        {
            Id = item.Id,
            WarehouseId = item.WarehouseId,
            NomenclatureId = item.NomenclatureId,
            InitialQuantity = item.InitialQuantity,
            ReceivedQuantity = item.ReceivedQuantity,
            ConsumedQuantity = item.ConsumedQuantity
        }).ToList();

        var incomingQrLinks = response.IncomingQrLinks.Select(item => new LocalIncomingQrLink
        {
            IncomingId = item.IncomingId,
            NomenclatureId = item.NomenclatureId
        }).ToList();

        var equipment = response.Equipment.Select(item => new LocalEquipment
        {
            Id = item.Id,
            Name = item.Name,
            LicensePlate = item.LicensePlate,
            Code = item.Code,
            ShortName = item.ShortName
        }).ToList();

        var drivers = response.Drivers.Select(item => new LocalDriver
        {
            Id = item.Id,
            FullName = item.FullName,
            ShortName = item.ShortName,
            Position = item.Position,
            Code = item.Code
        }).ToList();

        cancellationToken.ThrowIfCancellationRequested();

        await _localDatabase.ApplySnapshotAsync(
            response.Version,
            nomenclatures,
            warehouses,
            stocks,
            incomingQrLinks,
            equipment,
            drivers,
            synchronizedAt);

        return true;
    }

    public async Task<WarehouseScanUploadSummary> UploadPendingIssuesAsync(
        CancellationToken cancellationToken = default)
    {
        var issues = await _localDatabase.GetPendingIssuesAsync();
        if (issues.Count == 0)
        {
            return new WarehouseScanUploadSummary(0, 0, 0, null);
        }

        var headers = CreateAuthorizationHeaders();
        var uploadedCount = 0;
        string? transportError = null;

        for (var offset = 0; offset < issues.Count; offset += UploadBatchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var batch = issues.Skip(offset).Take(UploadBatchSize).ToList();
            var request = new UploadWarehouseScanIssuesRequest();
            request.Issues.AddRange(batch.Select(issue => new WarehouseScanIssueUploadItem
            {
                ClientIssueId = issue.ClientIssueId,
                NomenclatureId = issue.NomenclatureId,
                SourceWarehouseId = issue.SourceWarehouseId,
                DestinationWarehouseId = issue.DestinationWarehouseId,
                Quantity = issue.Quantity,
                EquipmentId = issue.EquipmentId ?? 0,
                DriverId = issue.DriverId ?? 0,
                CreatedAtUtc = issue.CreatedAtUtc
            }));

            UploadWarehouseScanIssuesResponse response;
            try
            {
                response = await _grpcClient.UploadIssuesAsync(
                    request,
                    headers,
                    deadline: DateTime.UtcNow.Add(UploadTimeout),
                    cancellationToken: cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                transportError = exception.Message;
                foreach (var pendingIssue in issues.Skip(offset))
                {
                    await _localDatabase.SetPendingIssueUploadErrorAsync(
                        pendingIssue.Id,
                        "Не получено подтверждение от сервера. Повторная отправка безопасна.");
                }

                break;
            }

            var results = response.Results
                .GroupBy(result => result.ClientIssueId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var issue in batch)
            {
                if (results.TryGetValue(issue.ClientIssueId, out var result) && result.Success)
                {
                    // Delete only after the server confirms both documents were committed.
                    await _localDatabase.DeletePendingIssueAsync(issue.Id);
                    uploadedCount++;
                    continue;
                }

                var error = results.TryGetValue(issue.ClientIssueId, out result)
                    ? result.Error
                    : "Сервер не вернул результат обработки этой выдачи.";

                await _localDatabase.SetPendingIssueUploadErrorAsync(
                    issue.Id,
                    string.IsNullOrWhiteSpace(error) ? "Сервер отклонил перемещение." : error);
            }
        }

        var failedCount = issues.Count - uploadedCount;
        return new WarehouseScanUploadSummary(
            issues.Count,
            uploadedCount,
            failedCount,
            transportError);
    }

    private Metadata CreateAuthorizationHeaders()
    {
        var token = _tokenStore.GetToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Для синхронизации необходимо войти в систему.");
        }

        return new Metadata
        {
            { "Authorization", $"Bearer {token}" }
        };
    }
}

public sealed record WarehouseScanUploadSummary(
    int TotalCount,
    int UploadedCount,
    int FailedCount,
    string? TransportError);
