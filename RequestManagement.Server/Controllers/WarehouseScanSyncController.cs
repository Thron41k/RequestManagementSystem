using System.Security.Cryptography;
using System.Text.Json;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using RequestManagement.Server.Data;
using RequestManagement.Server.Services;

namespace RequestManagement.Server.Controllers;

public sealed class WarehouseScanSyncController(
    ApplicationDbContext dbContext,
    WarehouseScanIssueUploadService issueUploadService,
    ILogger<WarehouseScanSyncController> logger)
    : WarehouseScanSyncService.WarehouseScanSyncServiceBase
{
    private readonly ApplicationDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    private readonly ILogger<WarehouseScanSyncController> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    private readonly WarehouseScanIssueUploadService _issueUploadService =
        issueUploadService ?? throw new ArgumentNullException(nameof(issueUploadService));

    public override async Task<WarehouseScanSyncResponse> GetSnapshot(
        WarehouseScanSyncRequest request,
        ServerCallContext context)
    {
        if (context.GetHttpContext().User.Identity?.IsAuthenticated != true)
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated."));
        }

        var cancellationToken = context.CancellationToken;

        var nomenclatures = await _dbContext.Nomenclatures
            .AsNoTracking()
            .Where(item => item.Id > 1)
            .OrderBy(item => item.Id)
            .Select(item => new NomenclatureSnapshot(
                item.Id,
                item.Code,
                item.Name,
                item.Article ?? string.Empty,
                item.UnitOfMeasure))
            .ToListAsync(cancellationToken);

        var warehouses = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(item => item.Id > 0 && item.Name != string.Empty)
            .OrderBy(item => item.Id)
            .Select(item => new WarehouseSnapshot(
                item.Id,
                item.Name,
                item.Code ?? string.Empty))
            .ToListAsync(cancellationToken);

        var stocks = await _dbContext.Stocks
            .AsNoTracking()
            .Where(item => item.WarehouseId > 0 && item.NomenclatureId > 1)
            .OrderBy(item => item.Id)
            .Select(item => new StockSnapshot(
                item.Id,
                item.WarehouseId,
                item.NomenclatureId,
                item.InitialQuantity,
                item.ReceivedQuantity,
                item.ConsumedQuantity))
            .ToListAsync(cancellationToken);

        // LabelPrinter currently encodes Incoming.Id in the QR payload.
        // Keep this mapping so existing physical labels remain readable.
        var incomingQrLinks = await _dbContext.Incomings
            .AsNoTracking()
            .Where(item => item.Id > 0 && item.Stock.NomenclatureId > 1)
            .OrderBy(item => item.Id)
            .Select(item => new IncomingQrSnapshot(
                item.Id,
                item.Stock.NomenclatureId))
            .ToListAsync(cancellationToken);

        var equipment = await _dbContext.Equipments
            .AsNoTracking()
            .Where(item => item.Id > 1 && item.Name != string.Empty)
            .OrderBy(item => item.Id)
            .Select(item => new EquipmentSnapshot(
                item.Id,
                item.Name,
                item.StateNumber ?? string.Empty,
                item.Code ?? string.Empty,
                item.ShortName ?? string.Empty))
            .ToListAsync(cancellationToken);

        var drivers = await _dbContext.Drivers
            .AsNoTracking()
            .Where(item => item.Id > 1 && item.FullName != string.Empty)
            .OrderBy(item => item.Id)
            .Select(item => new DriverSnapshot(
                item.Id,
                item.FullName,
                item.ShortName ?? string.Empty,
                item.Position ?? string.Empty,
                item.Code ?? string.Empty))
            .ToListAsync(cancellationToken);

        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Nomenclatures = nomenclatures,
            Warehouses = warehouses,
            Stocks = stocks,
            IncomingQrLinks = incomingQrLinks,
            Equipment = equipment,
            Drivers = drivers
        });

        var version = Convert.ToHexString(SHA256.HashData(payload));

        var response = new WarehouseScanSyncResponse
        {
            Version = version,
            IsUpToDate = string.Equals(
                request.CurrentVersion,
                version,
                StringComparison.Ordinal)
        };

        if (response.IsUpToDate)
        {
            return response;
        }

        response.Nomenclatures.AddRange(nomenclatures.Select(item =>
            new WarehouseScanNomenclatureItem
            {
                Id = item.Id,
                Code = item.Code,
                Name = item.Name,
                Article = item.Article,
                UnitOfMeasure = item.UnitOfMeasure
            }));

        response.Warehouses.AddRange(warehouses.Select(item =>
            new WarehouseScanWarehouseItem
            {
                Id = item.Id,
                Name = item.Name,
                Code = item.Code
            }));

        response.Stocks.AddRange(stocks.Select(item =>
            new WarehouseScanStockItem
            {
                Id = item.Id,
                WarehouseId = item.WarehouseId,
                NomenclatureId = item.NomenclatureId,
                InitialQuantity = (double)item.InitialQuantity,
                ReceivedQuantity = (double)item.ReceivedQuantity,
                ConsumedQuantity = (double)item.ConsumedQuantity
            }));

        response.IncomingQrLinks.AddRange(incomingQrLinks.Select(item =>
            new WarehouseScanIncomingQrLink
            {
                IncomingId = item.IncomingId,
                NomenclatureId = item.NomenclatureId
            }));

        response.Equipment.AddRange(equipment.Select(item =>
            new WarehouseScanEquipmentItem
            {
                Id = item.Id,
                Name = item.Name,
                LicensePlate = item.LicensePlate,
                Code = item.Code,
                ShortName = item.ShortName
            }));

        response.Drivers.AddRange(drivers.Select(item =>
            new WarehouseScanDriverItem
            {
                Id = item.Id,
                FullName = item.FullName,
                ShortName = item.ShortName,
                Position = item.Position,
                Code = item.Code
            }));

        _logger.LogInformation(
            "WarehouseScan snapshot {Version} prepared: {Nomenclatures} nomenclatures, {Warehouses} warehouses, {Stocks} stocks, {QrLinks} QR links, {Equipment} equipment, {Drivers} drivers.",
            version,
            nomenclatures.Count,
            warehouses.Count,
            stocks.Count,
            incomingQrLinks.Count,
            equipment.Count,
            drivers.Count);

        return response;
    }

    public override async Task<UploadWarehouseScanIssuesResponse> UploadIssues(
        UploadWarehouseScanIssuesRequest request,
        ServerCallContext context)
    {
        if (context.GetHttpContext().User.Identity?.IsAuthenticated != true)
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated."));
        }

        if (request.Issues.Count > 100)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "За один запрос можно передать не более 100 выдач."));
        }

        var response = new UploadWarehouseScanIssuesResponse();
        foreach (var issue in request.Issues)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            response.Results.Add(await _issueUploadService.UploadAsync(
                issue,
                context.CancellationToken));
        }

        _logger.LogInformation(
            "WarehouseScan issue upload processed: {Requested}, {Succeeded}.",
            request.Issues.Count,
            response.Results.Count(result => result.Success));

        return response;
    }

    private sealed record NomenclatureSnapshot(
        int Id,
        string Code,
        string Name,
        string Article,
        string UnitOfMeasure);

    private sealed record WarehouseSnapshot(
        int Id,
        string Name,
        string Code);

    private sealed record StockSnapshot(
        int Id,
        int WarehouseId,
        int NomenclatureId,
        decimal InitialQuantity,
        decimal ReceivedQuantity,
        decimal ConsumedQuantity);

    private sealed record IncomingQrSnapshot(
        int IncomingId,
        int NomenclatureId);

    private sealed record EquipmentSnapshot(
        int Id,
        string Name,
        string LicensePlate,
        string Code,
        string ShortName);

    private sealed record DriverSnapshot(
        int Id,
        string FullName,
        string ShortName,
        string Position,
        string Code);
}
