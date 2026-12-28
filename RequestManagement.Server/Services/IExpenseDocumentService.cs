namespace RequestManagement.Server.Services;

public interface IExpenseDocumentService
{
    Task<bool> UpdateDocumentHeaderAsync(
        IReadOnlyCollection<int> expenseIds,
        string documentNumber,
        DateTime date,
        int equipmentId,
        int driverId,
        int destinationWarehouseId,
        CancellationToken cancellationToken = default);
}
