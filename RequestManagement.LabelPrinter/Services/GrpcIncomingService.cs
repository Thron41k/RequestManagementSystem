using RequestManagement.Server.Controllers;
using RequestManagement.Common.Models;
using CommonIncoming = RequestManagement.Common.Models.Incoming;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcIncomingService(IncomingService.IncomingServiceClient client)
{
    public async Task<bool> UploadAsync(
        MaterialIncoming incoming,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(incoming);

        if (string.IsNullOrWhiteSpace(incoming.WarehouseName) || incoming.Items.Count == 0)
        {
            throw new ArgumentException("Для импорта необходимо указать склад и хотя бы один документ.", nameof(incoming));
        }

        var request = new UploadMaterialIncomingRequest
        {
            WarehouseName = incoming.WarehouseName.Trim()
        };

        foreach (var sourceItem in incoming.Items)
        {
            var item = new IncomingMaterialItem
            {
                RegistratorType = sourceItem.RegistratorType ?? string.Empty,
                RegistratorNumber = sourceItem.RegistratorNumber ?? string.Empty,
                RegistratorDate = sourceItem.RegistratorDate ?? string.Empty,
                ReceiptOrderNumber = sourceItem.ReceiptOrderNumber ?? string.Empty,
                ReceiptOrderDate = sourceItem.ReceiptOrderDate ?? string.Empty,
                ApplicationNumber = sourceItem.ApplicationNumber ?? string.Empty,
                ApplicationDate = sourceItem.ApplicationDate ?? string.Empty,
                ApplicationResponsibleName = sourceItem.ApplicationResponsibleName ?? string.Empty,
                ApplicationEquipmentName = sourceItem.ApplicationEquipmentName ?? string.Empty,
                ApplicationEquipmentCode = sourceItem.ApplicationEquipmentCode ?? string.Empty,
                InWarehouseName = sourceItem.InWarehouseName ?? string.Empty,
                InWarehouseCode = sourceItem.InWarehouseCode ?? string.Empty
            };

            item.Items.AddRange(sourceItem.Items.Select(stock => new IncomingMaterialStockMessage
            {
                Name = stock.ItemName ?? string.Empty,
                Code = stock.Code ?? string.Empty,
                Article = stock.Article ?? string.Empty,
                Unit = stock.Unit ?? string.Empty,
                FinalBalance = stock.FinalBalance
            }));

            request.Items.Add(item);
        }

        var response = await client.UploadMaterialIncomingAsync(
            request,
            cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<IReadOnlyList<CommonIncoming>> GetAllAsync(
        string filter,
        int warehouseId,
        DateTime fromDate,
        DateTime toDate,
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllIncomingsAsync(
            new GetAllIncomingsRequest
            {
                Filter = filter ?? string.Empty,
                WarehouseId = warehouseId,
                FromDate = fromDate.ToString("dd.MM.yyyy"),
                ToDate = toDate.ToString("dd.MM.yyyy")
            },
            cancellationToken: cancellationToken);

        return IncomingConverter.FromGrpc(response);
    }
}
