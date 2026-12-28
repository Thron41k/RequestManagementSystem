namespace RequestManagement.Server.Services;

public interface IWarehouseTransferService
{
    Task<List<RequestManagement.Common.Models.Expense>> GetTransfersAsync(
        int warehouseId,
        DateTime dateFrom,
        DateTime dateTo,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateDocumentNumberAsync(
        int warehouseId,
        IReadOnlyCollection<int> expenseIds,
        string documentNumber,
        CancellationToken cancellationToken = default);

    Task<bool?> TryUpdateTransferExpenseAsync(
        RequestManagement.Common.Models.Expense expense,
        int destinationWarehouseId,
        CancellationToken cancellationToken = default);
}
