using RequestManagement.Common.Models;

namespace OneCOverlayClient.Services.Interfaces;

public interface IWarehouseLookupService
{
    Task<IReadOnlyList<Warehouse>> GetByMolIdAsync(
        int molId,
        CancellationToken cancellationToken = default);
}