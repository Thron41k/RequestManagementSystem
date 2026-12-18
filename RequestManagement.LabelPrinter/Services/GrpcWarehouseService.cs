using RequestManagement.Server.Controllers;
using CommonWarehouse = RequestManagement.Common.Models.Warehouse;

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

        var source = response.Warehouse;
        return new CommonWarehouse
        {
            Id = source.Id,
            Name = source.Name,
            Code = source.Code,
            LastUpdated = DateTime.TryParse(source.LastUpdated, out var updated)
                ? updated
                : DateTime.MinValue,
            FinanciallyResponsiblePersonId = source.FinanciallyResponsiblePersonId
        };
    }

    public async Task<IReadOnlyList<CommonWarehouse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllWarehousesAsync(
            new GetAllWarehousesRequest(),
            cancellationToken: cancellationToken);

        return response.Warehouse.Select(item => new CommonWarehouse
        {
            Id = item.Id,
            Name = item.Name,
            Code = item.Code,
            LastUpdated = DateTime.TryParse(item.LastUpdated, out var updated) ? updated : DateTime.MinValue,
            FinanciallyResponsiblePersonId = item.FinanciallyResponsiblePersonId
        }).ToList();
    }
}
