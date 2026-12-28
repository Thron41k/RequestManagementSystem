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

    public async Task<bool?> TryUpdateTransferExpenseAsync(
        RequestManagement.Common.Models.Expense expense,
        int destinationWarehouseId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expense);

        if (expense.Id <= 0 || destinationWarehouseId < 0 || expense.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expense), "Укажите расход и положительное количество.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var existingExpense = await _dbContext.Expenses
                .Include(item => item.Stock)
                    .ThenInclude(stock => stock.Nomenclature)
                .Include(item => item.Defect)
                .FirstOrDefaultAsync(item => item.Id == expense.Id, cancellationToken);

            if (existingExpense is null)
            {
                return false;
            }

            if (existingExpense.Defect.Name != TransferDefectName)
            {
                if (destinationWarehouseId > 0)
                {
                    throw new InvalidOperationException("Склад получателя можно изменить только для расходов-перемещений.");
                }

                await transaction.RollbackAsync(cancellationToken);
                return null;
            }

            if (existingExpense.StockId != expense.StockId)
            {
                throw new InvalidOperationException("Исходный склад перемещения нельзя изменить при редактировании расхода.");
            }

            var sourceWarehouseId = existingExpense.Stock.WarehouseId;

            var availableQuantity = existingExpense.Stock.FinalQuantity + existingExpense.Quantity;
            if (expense.Quantity > availableQuantity)
            {
                throw new InvalidOperationException("Введенное количество больше доступного остатка на складе отправителя.");
            }

            IQueryable<RequestManagement.Common.Models.Incoming> incomingQuery = _dbContext.Incomings
                .Include(item => item.Stock)
                .Where(item =>
                    (item.DocType == LegacyTransferDocumentType ||
                     item.DocType == WarehouseScanTransferDocumentType) &&
                    item.Stock.NomenclatureId == existingExpense.Stock.NomenclatureId &&
                    (!item.InWarehouseId.HasValue || item.InWarehouseId.Value == sourceWarehouseId));

            if (existingExpense.ClientIssueId.HasValue)
            {
                var issueId = existingExpense.ClientIssueId.Value;
                incomingQuery = incomingQuery.Where(item => item.ClientIssueId == issueId);
            }
            else
            {
                var documentCode = existingExpense.Code?.Trim();
                if (string.IsNullOrWhiteSpace(documentCode))
                {
                    throw new InvalidOperationException("Не удалось определить парный приход перемещения.");
                }

                var originalDate = existingExpense.Date;
                incomingQuery = incomingQuery.Where(item =>
                    item.Code == documentCode &&
                    item.Date == originalDate);
            }

            var linkedIncomings = await incomingQuery
                .Take(2)
                .ToListAsync(cancellationToken);

            if (linkedIncomings.Count != 1)
            {
                throw new InvalidOperationException(
                    "Не удалось однозначно определить парный приход. Склад получателя не изменён.");
            }

            var linkedIncoming = linkedIncomings[0];
            var oldDestinationStock = linkedIncoming.Stock;
            if (oldDestinationStock is null)
            {
                throw new InvalidOperationException("Не найден остаток склада получателя для парного прихода.");
            }

            // A WarehouseScan issue may be split into several expense rows when
            // the source warehouse has duplicate stock rows for one nomenclature.
            // Those rows share one ClientIssueId and one incoming receipt.
            IQueryable<RequestManagement.Common.Models.Expense> relatedExpensesQuery =
                _dbContext.Expenses
                    .Include(item => item.Stock)
                    .Include(item => item.Defect)
                    .Where(item =>
                        item.Stock.WarehouseId == sourceWarehouseId &&
                        item.Stock.NomenclatureId == existingExpense.Stock.NomenclatureId &&
                        item.Defect.Name == TransferDefectName);

            if (existingExpense.ClientIssueId is Guid relatedIssueId)
            {
                relatedExpensesQuery = relatedExpensesQuery.Where(
                    item => item.ClientIssueId == relatedIssueId);
            }
            else
            {
                relatedExpensesQuery = relatedExpensesQuery.Where(item =>
                    item.Code == existingExpense.Code &&
                    item.Date == existingExpense.Date);
            }

            var relatedExpenses = await relatedExpensesQuery.ToListAsync(cancellationToken);
            if (!relatedExpenses.Any(item => item.Id == existingExpense.Id))
            {
                throw new InvalidOperationException(
                    "Не удалось определить все строки расхода, связанные с парным приходом.");
            }

            var originalTransferQuantity = relatedExpenses.Sum(item => item.Quantity);
            if (originalTransferQuantity != linkedIncoming.Quantity)
            {
                throw new InvalidOperationException(
                    "Суммарное количество строк расхода не совпадает с парным приходом. Изменения отменены.");
            }

            var updatedTransferQuantity =
                originalTransferQuantity - existingExpense.Quantity + expense.Quantity;

            if (updatedTransferQuantity <= 0)
            {
                throw new InvalidOperationException("Суммарное количество перемещения должно быть положительным.");
            }

            // Older clients do not send a destination warehouse. Keep the existing
            // destination in that case, while still synchronizing quantity and date.
            var targetDestinationWarehouseId = destinationWarehouseId > 0
                ? destinationWarehouseId
                : oldDestinationStock.WarehouseId;

            if (targetDestinationWarehouseId == sourceWarehouseId)
            {
                throw new InvalidOperationException("Склад получателя не может совпадать со складом отправителя.");
            }

            if (!await _dbContext.Warehouses.AnyAsync(
                    warehouse => warehouse.Id == targetDestinationWarehouseId,
                    cancellationToken))
            {
                throw new InvalidOperationException("Выбранный склад получателя не найден.");
            }

            var newDestinationStock = targetDestinationWarehouseId == oldDestinationStock.WarehouseId
                ? oldDestinationStock
                : await _dbContext.Stocks
                    .Where(stock =>
                        stock.WarehouseId == targetDestinationWarehouseId &&
                        stock.NomenclatureId == existingExpense.Stock.NomenclatureId)
                    .OrderBy(stock => stock.Id)
                    .FirstOrDefaultAsync(cancellationToken);

            if (newDestinationStock is null)
            {
                newDestinationStock = new RequestManagement.Common.Models.Stock
                {
                    WarehouseId = targetDestinationWarehouseId,
                    NomenclatureId = existingExpense.Stock.NomenclatureId,
                    InitialQuantity = 0,
                    ReceivedQuantity = 0,
                    ConsumedQuantity = 0
                };
                _dbContext.Stocks.Add(newDestinationStock);
            }

            if (oldDestinationStock.ReceivedQuantity < linkedIncoming.Quantity)
            {
                throw new InvalidOperationException("Остаток получателя не соответствует парному приходу. Операция отменена.");
            }

            oldDestinationStock.ReceivedQuantity -= linkedIncoming.Quantity;
            newDestinationStock.ReceivedQuantity += updatedTransferQuantity;

            existingExpense.Stock.ConsumedQuantity -= existingExpense.Quantity;
            existingExpense.Stock.ConsumedQuantity += expense.Quantity;
            existingExpense.Quantity = expense.Quantity;
            existingExpense.EquipmentId = expense.EquipmentId;
            existingExpense.DriverId = expense.DriverId;
            existingExpense.DefectId = expense.DefectId;
            existingExpense.Term = expense.Term;

            // Date belongs to the grouped transfer issue, so keep its split
            // expense rows and single incoming receipt on the same date.
            foreach (var relatedExpense in relatedExpenses)
            {
                relatedExpense.Date = expense.Date;
            }

            linkedIncoming.Stock = newDestinationStock;
            linkedIncoming.Quantity = updatedTransferQuantity;
            linkedIncoming.Date = expense.Date;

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
