using Grpc.Core;
using OneCOverlayClient.Services.Interfaces;
using CommonWarehouse = RequestManagement.Common.Models.Warehouse;
using RequestManagement.Server.Controllers;

namespace OneCOverlayClient.Services;

public sealed class GrpcWarehouseLookupService(
    IGrpcClientFactory clientFactory,
    AuthTokenStore tokenStore) : IWarehouseLookupService
{
    public async Task<IReadOnlyList<CommonWarehouse>> GetByMolIdAsync(
        int molId,
        CancellationToken cancellationToken = default)
    {
        if (molId <= 0)
        {
            return [];
        }

        var headers = new Metadata();
        var token = tokenStore.GetToken();
        if (!string.IsNullOrWhiteSpace(token))
        {
            headers.Add("Authorization", $"Bearer {token}");
        }

        var response = await clientFactory.CreateWarehouseClient()
            .GetAllWarehousesByMolIdAsync(
                new GetAllWarehousesByMolIdRequest { MolId = molId },
                headers,
                cancellationToken: cancellationToken);

        return response.Warehouse
            .Select(warehouse => new CommonWarehouse
            {
                Id = warehouse.Id,
                Name = warehouse.Name,
                Code = warehouse.Code,
                FinanciallyResponsiblePersonId = warehouse.FinanciallyResponsiblePersonId
            })
            .OrderBy(warehouse => warehouse.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }
}