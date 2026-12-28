using System.Globalization;
using RequestManagement.Server.Controllers;
using CommonWarehouse = RequestManagement.Common.Models.Warehouse;
using CommonDriver = RequestManagement.Common.Models.Driver;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcWarehouseService(WarehouseService.WarehouseServiceClient client)
{
    public async Task<CommonWarehouse> GetOrCreateAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var response = await client.GetOrCreateWarehouseAsync(
            new GetOrCreateWarehouseRequest { Filter = name.Trim() },
            cancellationToken: cancellationToken);
        return Map(response.Warehouse);
    }

    public async Task<IReadOnlyList<CommonWarehouse>> GetAllAsync(
        string filter = "",
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllWarehousesAsync(
            new GetAllWarehousesRequest { Filter = filter?.Trim() ?? string.Empty },
            cancellationToken: cancellationToken);
        return response.Warehouse.Select(Map).ToList();
    }

    public async Task<int> CreateAsync(
        CommonWarehouse warehouse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        var response = await client.CreateWarehouseAsync(
            new CreateWarehouseRequest { Warehouse = ToGrpc(warehouse) },
            cancellationToken: cancellationToken);
        return response.Id;
    }

    public async Task<bool> UpdateAsync(
        CommonWarehouse warehouse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        var response = await client.UpdateWarehouseAsync(
            new UpdateWarehouseRequest { Warehouse = ToGrpc(warehouse) },
            cancellationToken: cancellationToken);
        return response.Success;
    }

    public async Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        if (id <= 0) return false;
        var response = await client.DeleteWarehouseAsync(
            new DeleteWarehouseRequest { Id = id },
            cancellationToken: cancellationToken);
        return response.Success;
    }

    private static CommonWarehouse Map(RequestManagement.Server.Controllers.Warehouse source)
    {
        var result = new CommonWarehouse
        {
            Id = source.Id,
            Name = source.Name,
            Code = source.Code,
            LastUpdated = DateTime.TryParse(source.LastUpdated, out var updated)
                ? updated
                : DateTime.MinValue,
            FinanciallyResponsiblePersonId = source.FinanciallyResponsiblePersonId
        };

        if (source.FinanciallyResponsiblePerson is not null)
        {
            result.FinanciallyResponsiblePerson = new CommonDriver
            {
                Id = source.FinanciallyResponsiblePerson.Id,
                FullName = source.FinanciallyResponsiblePerson.FullName,
                ShortName = source.FinanciallyResponsiblePerson.ShortName,
                Position = source.FinanciallyResponsiblePerson.Position,
                Code = source.FinanciallyResponsiblePerson.Code
            };
        }

        return result;
    }

    private static RequestManagement.Server.Controllers.Warehouse ToGrpc(CommonWarehouse source)
    {
        var result = new RequestManagement.Server.Controllers.Warehouse
        {
            Id = source.Id,
            Name = source.Name?.Trim() ?? string.Empty,
            LastUpdated = (source.LastUpdated == DateTime.MinValue
                    ? DateTime.Now
                    : source.LastUpdated)
                .ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            Code = source.Code?.Trim() ?? string.Empty,
            FinanciallyResponsiblePersonId = source.FinanciallyResponsiblePerson?.Id
                ?? source.FinanciallyResponsiblePersonId
                ?? 0
        };

        if (source.FinanciallyResponsiblePerson is not null)
        {
            result.FinanciallyResponsiblePerson = new WarehouseDriver
            {
                Id = source.FinanciallyResponsiblePerson.Id,
                FullName = source.FinanciallyResponsiblePerson.FullName,
                ShortName = source.FinanciallyResponsiblePerson.ShortName,
                Position = source.FinanciallyResponsiblePerson.Position,
                Code = source.FinanciallyResponsiblePerson.Code
            };
        }

        return result;
    }
}