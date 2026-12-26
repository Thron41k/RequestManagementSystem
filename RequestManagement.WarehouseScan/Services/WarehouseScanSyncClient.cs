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

    public async Task<bool> SynchronizeAsync(CancellationToken cancellationToken = default)
    {
        var token = _tokenStore.GetToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Для синхронизации необходимо войти в систему.");
        }

        var headers = new Metadata
        {
            { "Authorization", $"Bearer {token}" }
        };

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
}
