using System.Globalization;
using RequestManagement.Server.Controllers;
using WpfClient.Models;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcStockService(StockService.StockServiceClient client)
{
    public async Task<bool> UploadInitialBalancesAsync(
        IReadOnlyCollection<MaterialStock> materials,
        int warehouseId,
        DateTime date,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(materials);

        if (warehouseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(warehouseId), "Не выбран склад.");
        }

        if (materials.Count == 0)
        {
            throw new ArgumentException(
                "Для загрузки начальных остатков необходим хотя бы один материал.",
                nameof(materials));
        }

        return await SendAsync(materials, warehouseId, date, cancellationToken);
    }

    public async Task<bool> ClearWarehouseAsync(
        int warehouseId,
        DateTime date,
        CancellationToken cancellationToken = default)
    {
        if (warehouseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(warehouseId), "Не выбран склад.");
        }

        // The server clears a warehouse when UploadMaterialStock receives an empty list.
        return await SendAsync([], warehouseId, date, cancellationToken);
    }

    private async Task<bool> SendAsync(
        IEnumerable<MaterialStock> materials,
        int warehouseId,
        DateTime date,
        CancellationToken cancellationToken)
    {
        var request = new UploadMaterialStockRequest
        {
            WarehouseId = warehouseId,
            Date = date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
        };

        request.Materials.AddRange(materials.Select(material => new MaterialStockMessage
        {
            Name = material.ItemName,
            Code = material.Code,
            Article = material.Article,
            Unit = material.Unit,
            FinalBalance = material.FinalBalance
        }));

        var response = await client.UploadMaterialStockAsync(
            request,
            cancellationToken: cancellationToken);

        return response.Success;
    }
}
