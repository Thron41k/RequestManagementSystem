using System.Data;
using Microsoft.EntityFrameworkCore;
using RequestManagement.Server.Data;

namespace RequestManagement.Server.Services;

/// <summary>
/// Reads and updates the expense side of warehouse transfers.
/// When a transfer has a linked receipt, its document number is updated in the
/// same transaction so the expense and receipt keep the same document number.
/// </summary>
public sealed class WarehouseTransferService(ApplicationDbContext dbContext)
    : IWarehouseTransferService
{
    private const string TransferDefectName = "Перемещение";
    private const string LegacyTransferDocumentType = "Перемещение";
    private const string WarehouseScanTransferDocumentType = "Перемещение WarehouseScan";

    private readonly ApplicationDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    public async Task<List<RequestManagement.Common.Models.Expense>> GetTransfersAsync(
        int warehouseId,
        DateTime dateFrom,
        DateTime dateTo,
        CancellationToken cancellationToken = default)
    {
        if (warehouseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(warehouseId));
        }

        var start = dateFrom.Date;
        var endExclusive = dateTo.Date.AddDays(1);
        if (endExclusive <= start)
        {
            throw new ArgumentException(
                "Начало периода не может быть позже его окончания.",
                nameof(dateFrom));
        }

        var expenses = await _dbContext.Expenses
            .AsNoTracking()
            .Include(expense => expense.Stock)
                .ThenInclude(stock => stock.Warehouse)
            .Include(expense => expense.Stock)
                .ThenInclude(stock => stock.Nomenclature)
            .Include(expense => expense.Equipment)
            .Include(expense => expense.Driver)
            .Include(expense => expense.Defect)
                .ThenInclude(defect => defect.DefectGroup)
            .Where(expense =>
                expense.Stock.WarehouseId == warehouseId &&
                expense.Defect.Name == TransferDefectName)
            .Where(expense => expense.Date >= start && expense.Date < endExclusive)
            .OrderBy(expense => expense.Date)
            .ThenBy(expense => expense.Code)
            .ThenBy(expense => expense.Id)
            .ToListAsync(cancellationToken);

        if (expenses.Count == 0)
        {
            return expenses;
        }

        var issueIds = expenses
            .Where(expense => expense.ClientIssueId.HasValue)
            .Select(expense => expense.ClientIssueId!.Value)
            .Distinct()
            .ToArray();

        var documentCodes = expenses
            .Select(expense => expense.Code?.Trim())
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var incomingCandidates = await _dbContext.Incomings
            .AsNoTracking()
            .Include(incoming => incoming.Stock)
                .ThenInclude(stock => stock.Warehouse)
            .Where(incoming =>
                incoming.DocType == LegacyTransferDocumentType ||
                incoming.DocType == WarehouseScanTransferDocumentType)
            .Where(incoming =>
                !incoming.InWarehouseId.HasValue ||
                incoming.InWarehouseId.Value == warehouseId)
            .Where(incoming =>
                (incoming.ClientIssueId.HasValue &&
                 issueIds.Contains(incoming.ClientIssueId.Value)) ||
                (documentCodes.Contains(incoming.Code) &&
                 incoming.Date >= start &&
                 incoming.Date < endExclusive))
            .ToListAsync(cancellationToken);

        foreach (var expense in expenses)
        {
            var linkedCandidates = expense.ClientIssueId is Guid issueId
                ? incomingCandidates.Where(incoming =>
                    incoming.ClientIssueId == issueId &&
                    incoming.Stock.NomenclatureId == expense.Stock.NomenclatureId)
                : Enumerable.Empty<RequestManagement.Common.Models.Incoming>();

            var legacyCandidates = incomingCandidates.Where(incoming =>
                !string.IsNullOrWhiteSpace(expense.Code) &&
                string.Equals(
                    incoming.Code?.Trim(),
                    expense.Code.Trim(),
                    StringComparison.OrdinalIgnoreCase) &&
                incoming.Date == expense.Date &&
                incoming.Stock.NomenclatureId == expense.Stock.NomenclatureId);

            var destinationCandidates = linkedCandidates.Any()
                ? linkedCandidates
                : legacyCandidates;

            var destinationWarehouses = destinationCandidates
                .Select(incoming => incoming.Stock.Warehouse)
                .Where(warehouse => warehouse is not null)
                .DistinctBy(warehouse => warehouse.Id)
                .ToArray();

            // Do not guess if the historical data points to multiple destination
            // warehouses. The UI will clearly mark such a destination as unknown.
            expense.DestinationWarehouse = destinationWarehouses.Length == 1
                ? destinationWarehouses[0]
                : null;
        }

        return expenses;
    }

    public async Task<bool> UpdateDocumentNumberAsync(
        int warehouseId,
        IReadOnlyCollection<int> expenseIds,
        string documentNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expenseIds);

        if (warehouseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(warehouseId));
        }

        var ids = expenseIds
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

        if (ids.Length == 0)
        {
            return false;
        }

        var normalizedDocumentNumber = documentNumber?.Trim() ?? string.Empty;

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var expenses = await _dbContext.Expenses
                .Include(expense => expense.Stock)
                .Include(expense => expense.Defect)
                .Where(expense => ids.Contains(expense.Id))
                .ToListAsync(cancellationToken);

            if (expenses.Count != ids.Length ||
                expenses.Any(expense =>
                    expense.Stock.WarehouseId != warehouseId ||
                    expense.Defect.Name != TransferDefectName))
            {
                throw new InvalidOperationException(
                    "Часть выбранных строк не относится к перемещению или выбранному складу. Обновление отменено.");
            }

            var issueIds = expenses
                .Where(expense => expense.ClientIssueId.HasValue)
                .Select(expense => expense.ClientIssueId!.Value)
                .Distinct()
                .ToArray();

            var originalCodes = expenses
                .Select(expense => expense.Code?.Trim())
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            // Prefer the stable WarehouseScan link. Legacy transfers are linked
            // by the old document number and source warehouse when available.
            List<RequestManagement.Common.Models.Incoming> linkedIncomings = issueIds.Length == 0
                ? []
                : await _dbContext.Incomings
                    .Where(incoming =>
                        incoming.ClientIssueId.HasValue &&
                        issueIds.Contains(incoming.ClientIssueId.Value))
                    .ToListAsync(cancellationToken);

            var invalidLinkedIncomings = linkedIncomings
                .Where(incoming =>
                    (incoming.InWarehouseId.HasValue &&
                     incoming.InWarehouseId.Value != warehouseId) ||
                    (incoming.DocType != LegacyTransferDocumentType &&
                     incoming.DocType != WarehouseScanTransferDocumentType))
                .ToArray();

            var duplicateIssueLinks = linkedIncomings
                .Where(incoming => incoming.ClientIssueId.HasValue)
                .GroupBy(incoming => incoming.ClientIssueId!.Value)
                .Any(group => group.Count() != 1);

            if (invalidLinkedIncomings.Length > 0 || duplicateIssueLinks)
            {
                throw new InvalidOperationException(
                    "Связанные приходные строки не соответствуют выбранному складу или документу перемещения. " +
                    "Номер документа не изменён.");
            }

            List<RequestManagement.Common.Models.Incoming> legacyIncomingCandidates = originalCodes.Length == 0
                ? []
                : await _dbContext.Incomings
                    .Where(incoming =>
                        originalCodes.Contains(incoming.Code) &&
                        (!incoming.InWarehouseId.HasValue ||
                         incoming.InWarehouseId.Value == warehouseId) &&
                        (incoming.DocType == LegacyTransferDocumentType ||
                         incoming.DocType == WarehouseScanTransferDocumentType))
                    .ToListAsync(cancellationToken);

            // Legacy rows may not carry ClientIssueId. Match their paired
            // incoming by document number, exact transaction date and source
            // warehouse instead of updating every incoming with a reused code.
            var legacyIncomings = legacyIncomingCandidates
                .Where(incoming => expenses.Any(expense =>
                    string.Equals(
                        expense.Code?.Trim(),
                        incoming.Code?.Trim(),
                        StringComparison.OrdinalIgnoreCase) &&
                    expense.Date == incoming.Date))
                .ToArray();

            var incomings = linkedIncomings
                .Concat(legacyIncomings)
                .DistinctBy(incoming => incoming.Id)
                .ToList();

            var linkedIssueIds = incomings
                .Where(incoming => incoming.ClientIssueId.HasValue)
                .Select(incoming => incoming.ClientIssueId!.Value)
                .ToHashSet();

            var missingIssueIds = issueIds
                .Where(issueId => !linkedIssueIds.Contains(issueId))
                .ToArray();

            if (missingIssueIds.Length > 0)
            {
                throw new InvalidOperationException(
                    "Не найдены парные приходные строки для некоторых перемещений WarehouseScan. " +
                    "Номер документа не изменён.");
            }

            foreach (var expense in expenses)
            {
                expense.Code = normalizedDocumentNumber;
            }

            foreach (var incoming in incomings)
            {
                incoming.Code = normalizedDocumentNumber;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return true;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();
            throw;
        }
    }
}
