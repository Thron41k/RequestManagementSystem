using RequestManagement.Server.Controllers;
using CommonIncoming = RequestManagement.Common.Models.Incoming;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcIncomingService(IncomingService.IncomingServiceClient client)
{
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
