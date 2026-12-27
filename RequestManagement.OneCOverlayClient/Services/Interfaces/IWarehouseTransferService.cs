using RequestManagement.Common.Models;

namespace OneCOverlayClient.Services.Interfaces;

public interface IWarehouseTransferService
{
    Task<IReadOnlyList<Expense>> GetTransfersAsync(
        int warehouseId,
        DateTime dateFrom,
        DateTime dateTo,
        CancellationToken cancellationToken = default);

    Task<bool> SaveDocumentNumberAsync(
        int warehouseId,
        IReadOnlyCollection<int> expenseIds,
        string documentNumber,
        CancellationToken cancellationToken = default);
}
