using System.Data;
using Microsoft.EntityFrameworkCore;
using RequestManagement.Common.Models;
using RequestManagement.Server.Data;

namespace RequestManagement.Server.Services;

/// <summary>
/// Updates all rows belonging to one expense document as a single atomic operation.
/// Transfer receipts and destination stock balances are updated together with the
/// expense rows so a partial document update can never be committed.
/// </summary>
public sealed class ExpenseDocumentService(ApplicationDbContext dbContext)
    : IExpenseDocumentService
{
    private const string TransferDefectName = "Перемещение";
    private const string LegacyTransferDocumentType = "Перемещение";
    private const string WarehouseScanTransferDocumentType = "Перемещение WarehouseScan";

    private readonly ApplicationDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    private sealed record TransferLink(
        Incoming Incoming,
        IReadOnlyList<Expense> Expenses);

    private sealed record ExpenseDocumentSnapshot(
        IReadOnlyList<Expense> Expenses,
        IReadOnlyList<TransferLink> TransferLinks,
        bool IsWarehouseTransfer);

    public async Task<bool> UpdateDocumentHeaderAsync(
        IReadOnlyCollection<int> expenseIds,
        string documentNumber,
        DateTime date,
        int equipmentId,
        int driverId,
        int destinationWarehouseId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expenseIds);

        var ids = expenseIds
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

        if (ids.Length == 0 || ids.Length != expenseIds.Count)
        {
            throw new ArgumentException(
                "Необходимо передать полный список строк документа без повторов.",
                nameof(expenseIds));
        }

        if (date == DateTime.MinValue || equipmentId <= 0 || driverId <= 0)
        {
            throw new ArgumentException("Укажите корректные дату, технику и водителя.");
        }

        var normalizedNumber = documentNumber?.Trim() ?? string.Empty;
        var normalizedDate = date.Date;

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var requestedRows = await ExpenseQuery()
                .Where(expense => ids.Contains(expense.Id))
                .ToListAsync(cancellationToken);

            if (requestedRows.Count != ids.Length)
            {
                throw new InvalidOperationException(
                    "Часть строк документа уже удалена или недоступна. Обновите список расходов.");
            }

            var snapshot = await LoadDocumentSnapshotAsync(
                requestedRows,
                ids,
                cancellationToken);

            if (snapshot.Expenses.Count != ids.Length ||
                !snapshot.Expenses.Select(expense => expense.Id).ToHashSet().SetEquals(ids))
            {
                throw new InvalidOperationException(
                    "Документ загружен не полностью. Снимите фильтры по номенклатуре и дефекту, " +
                    "обновите список и повторите редактирование.");
            }

            if (!await _dbContext.Equipments.AnyAsync(
                    equipment => equipment.Id == equipmentId,
                    cancellationToken))
            {
                throw new InvalidOperationException("Выбранная техника не найдена.");
            }

            if (!await _dbContext.Drivers.AnyAsync(
                    driver => driver.Id == driverId,
                    cancellationToken))
            {
                throw new InvalidOperationException("Выбранный водитель не найден.");
            }

            if (snapshot.IsWarehouseTransfer)
            {
                if (destinationWarehouseId <= 0)
                {
                    throw new InvalidOperationException("Для перемещения необходимо выбрать склад получателя.");
                }

                var sourceWarehouseIds = snapshot.Expenses
                    .Select(expense => expense.Stock.WarehouseId)
                    .Distinct()
                    .ToArray();

                if (sourceWarehouseIds.Length != 1)
                {
                    throw new InvalidOperationException(
                        "Строки документа относятся к разным складам отправителя. Изменения отменены.");
                }

                var sourceWarehouseId = sourceWarehouseIds[0];
                if (destinationWarehouseId == sourceWarehouseId)
                {
                    throw new InvalidOperationException(
                        "Склад получателя не может совпадать со складом отправителя.");
                }

                if (!await _dbContext.Warehouses.AnyAsync(
                        warehouse => warehouse.Id == destinationWarehouseId,
                        cancellationToken))
                {
                    throw new InvalidOperationException("Выбранный склад получателя не найден.");
                }

                var existingDestinationIds = snapshot.TransferLinks
                    .Select(link => link.Incoming.Stock.WarehouseId)
                    .Distinct()
                    .ToArray();

                if (existingDestinationIds.Length != 1)
                {
                    throw new InvalidOperationException(
                        "У строк документа разные или неоднозначные склады получателя. " +
                        "Безопасное редактирование невозможно.");
                }

                ValidateTransferLinks(snapshot.TransferLinks);

                // A legacy transfer without ClientIssueId is linked by Code + Date + nomenclature.
                // Do not allow changing that key to an empty or already-used value, otherwise
                // subsequent edits could no longer resolve the paired receipt safely.
                var hasLegacyLinks = snapshot.TransferLinks.Any(link =>
                    link.Expenses.Any(expense => !expense.ClientIssueId.HasValue));
                if (hasLegacyLinks)
                {
                    if (normalizedNumber.Length == 0)
                    {
                        throw new InvalidOperationException(
                            "Нельзя очищать номер старого перемещения: у него нет устойчивого идентификатора связи.");
                    }

                    var nomenclatureIds = snapshot.Expenses
                        .Select(expense => expense.Stock.NomenclatureId)
                        .Distinct()
                        .ToArray();
                    var incomingIds = snapshot.TransferLinks
                        .Select(link => link.Incoming.Id)
                        .ToArray();
                    var normalizedNumberUpper = normalizedNumber.ToUpperInvariant();

                    var collidesWithExpense = await _dbContext.Expenses.AnyAsync(expense =>
                        !ids.Contains(expense.Id) &&
                        expense.Stock.WarehouseId == sourceWarehouseId &&
                        expense.Defect.Name == TransferDefectName &&
                        expense.Date.Date == normalizedDate &&
                        (expense.Code ?? string.Empty).Trim().ToUpper() == normalizedNumberUpper &&
                        nomenclatureIds.Contains(expense.Stock.NomenclatureId),
                        cancellationToken);

                    var collidesWithIncoming = await _dbContext.Incomings.AnyAsync(incoming =>
                        !incomingIds.Contains(incoming.Id) &&
                        (incoming.DocType == LegacyTransferDocumentType ||
                         incoming.DocType == WarehouseScanTransferDocumentType) &&
                        (!incoming.InWarehouseId.HasValue ||
                         incoming.InWarehouseId.Value == sourceWarehouseId) &&
                        incoming.Date.Date == normalizedDate &&
                        (incoming.Code ?? string.Empty).Trim().ToUpper() == normalizedNumberUpper &&
                        nomenclatureIds.Contains(incoming.Stock.NomenclatureId),
                        cancellationToken);

                    if (collidesWithExpense || collidesWithIncoming)
                    {
                        throw new InvalidOperationException(
                            "Документ с таким номером и датой уже существует для этой номенклатуры. " +
                            "Выберите другой номер или дату, чтобы не создать неоднозначную связь с приходом.");
                    }
                }

                var destinationStockCache = new Dictionary<(int WarehouseId, int NomenclatureId), Stock>();

                foreach (var link in snapshot.TransferLinks)
                {
                    var incoming = link.Incoming;
                    var oldStock = incoming.Stock;

                    var cacheKey = (destinationWarehouseId, oldStock.NomenclatureId);
                    Stock newStock;

                    if (oldStock.WarehouseId == destinationWarehouseId)
                    {
                        // Keep the exact existing stock row when the destination does not change.
                        newStock = oldStock;
                    }
                    else if (destinationStockCache.TryGetValue(cacheKey, out var cachedStock))
                    {
                        newStock = cachedStock;
                    }
                    else
                    {
                        newStock = await _dbContext.Stocks
                            .Where(stock =>
                                stock.WarehouseId == destinationWarehouseId &&
                                stock.NomenclatureId == oldStock.NomenclatureId)
                            .OrderBy(stock => stock.Id)
                            .FirstOrDefaultAsync(cancellationToken)
                            ?? new Stock
                            {
                                WarehouseId = destinationWarehouseId,
                                NomenclatureId = oldStock.NomenclatureId,
                                InitialQuantity = 0,
                                ReceivedQuantity = 0,
                                ConsumedQuantity = 0
                            };

                        if (newStock.Id == 0)
                        {
                            _dbContext.Stocks.Add(newStock);
                        }

                        destinationStockCache[cacheKey] = newStock;
                    }

                    if (oldStock.ReceivedQuantity < incoming.Quantity)
                    {
                        throw new InvalidOperationException(
                            "Остаток склада получателя не соответствует парному приходу. " +
                            "Изменения документа отменены.");
                    }

                    oldStock.ReceivedQuantity -= incoming.Quantity;
                    newStock.ReceivedQuantity += incoming.Quantity;

                    incoming.Stock = newStock;
                    incoming.Code = normalizedNumber;
                    incoming.Date = normalizedDate;
                }
            }
            else if (destinationWarehouseId > 0)
            {
                throw new InvalidOperationException(
                    "Склад получателя можно указывать только для документа перемещения.");
            }

            foreach (var expense in snapshot.Expenses)
            {
                expense.Code = normalizedNumber;
                expense.Date = normalizedDate;
                expense.EquipmentId = equipmentId;
                expense.DriverId = driverId;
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

    private IQueryable<Expense> ExpenseQuery() =>
        _dbContext.Expenses
            .Include(expense => expense.Stock)
            .Include(expense => expense.Defect);

    private async Task<ExpenseDocumentSnapshot> LoadDocumentSnapshotAsync(
        IReadOnlyList<Expense> requestedRows,
        IReadOnlyCollection<int> requestedIds,
        CancellationToken cancellationToken)
    {
        var first = requestedRows[0];
        var sourceWarehouseId = first.Stock.WarehouseId;
        var isTransfer = IsTransfer(first);
        var normalizedCode = NormalizeCode(first.Code);

        if (requestedRows.Any(expense =>
                expense.Stock.WarehouseId != sourceWarehouseId ||
                IsTransfer(expense) != isTransfer ||
                !string.Equals(
                    NormalizeCode(expense.Code),
                    normalizedCode,
                    StringComparison.OrdinalIgnoreCase) ||
                expense.Date.Date != first.Date.Date ||
                expense.EquipmentId != first.EquipmentId ||
                expense.DriverId != first.DriverId))
        {
            throw new InvalidOperationException(
                "Выбранные строки не образуют один документ с одинаковыми реквизитами.");
        }

        List<Expense> documentRows;

        if (normalizedCode.Length > 0)
        {
            // A real document number can span several WarehouseScan ClientIssueId values.
            // Query the full document header, not just the first local issue.
            IQueryable<Expense> documentQuery = ExpenseQuery()
                .Where(expense =>
                    expense.Stock.WarehouseId == sourceWarehouseId &&
                    expense.Date.Date == first.Date.Date &&
                    expense.EquipmentId == first.EquipmentId &&
                    expense.DriverId == first.DriverId &&
                    (expense.Code ?? string.Empty).Trim().ToUpper() == normalizedCode.ToUpper());

            documentQuery = isTransfer
                ? documentQuery.Where(expense => expense.Defect.Name == TransferDefectName)
                : documentQuery.Where(expense => expense.Defect.Name != TransferDefectName);

            documentRows = await documentQuery.ToListAsync(cancellationToken);
        }
        else
        {
            var issueIds = requestedRows
                .Where(expense => expense.ClientIssueId.HasValue)
                .Select(expense => expense.ClientIssueId!.Value)
                .Distinct()
                .ToArray();

            if (issueIds.Length > 0)
            {
                if (issueIds.Length != 1 || requestedRows.Any(expense => !expense.ClientIssueId.HasValue))
                {
                    throw new InvalidOperationException(
                        "Документ без номера содержит несколько разных локальных выдач. " +
                        "Сначала присвойте им единый номер документа.");
                }

                var issueId = issueIds[0];
                documentRows = await ExpenseQuery()
                    .Where(expense => expense.ClientIssueId == issueId)
                    .ToListAsync(cancellationToken);
            }
            else
            {
                if (isTransfer)
                {
                    throw new InvalidOperationException(
                        "У старого перемещения отсутствует номер и устойчивый идентификатор связи. " +
                        "Нельзя однозначно найти парный приход, поэтому редактирование запрещено.");
                }

                documentRows = await ExpenseQuery()
                    .Where(expense =>
                        expense.ClientIssueId == null &&
                        expense.Stock.WarehouseId == sourceWarehouseId &&
                        expense.Date.Date == first.Date.Date &&
                        expense.EquipmentId == first.EquipmentId &&
                        expense.DriverId == first.DriverId &&
                        string.IsNullOrWhiteSpace(expense.Code) &&
                        expense.Defect.Name != TransferDefectName)
                    .ToListAsync(cancellationToken);
            }
        }

        if (documentRows.Count == 0 ||
            documentRows.Any(expense =>
                expense.Stock.WarehouseId != sourceWarehouseId ||
                IsTransfer(expense) != isTransfer ||
                !string.Equals(
                    NormalizeCode(expense.Code),
                    normalizedCode,
                    StringComparison.OrdinalIgnoreCase) ||
                expense.Date.Date != first.Date.Date ||
                expense.EquipmentId != first.EquipmentId ||
                expense.DriverId != first.DriverId))
        {
            throw new InvalidOperationException(
                "Строки документа имеют разные реквизиты или не могут быть однозначно сгруппированы.");
        }

        if (!isTransfer)
        {
            return new ExpenseDocumentSnapshot(documentRows, Array.Empty<TransferLink>(), false);
        }

        var links = await ResolveTransferLinksAsync(
            documentRows,
            sourceWarehouseId,
            cancellationToken);

        var requestedIdSet = requestedIds.ToHashSet();
        var selectedDestinationIds = links
            .Where(link => link.Expenses.Any(expense => requestedIdSet.Contains(expense.Id)))
            .Select(link => link.Incoming.Stock.WarehouseId)
            .Distinct()
            .ToArray();

        if (selectedDestinationIds.Length != 1)
        {
            throw new InvalidOperationException(
                "Не удалось однозначно определить склад получателя выбранного документа.");
        }

        var selectedDestinationId = selectedDestinationIds[0];
        var selectedLinks = links
            .Where(link => link.Incoming.Stock.WarehouseId == selectedDestinationId)
            .ToArray();

        var selectedRows = selectedLinks
            .SelectMany(link => link.Expenses)
            .DistinctBy(expense => expense.Id)
            .ToArray();

        return new ExpenseDocumentSnapshot(selectedRows, selectedLinks, true);
    }

    private async Task<IReadOnlyList<TransferLink>> ResolveTransferLinksAsync(
        IReadOnlyList<Expense> expenses,
        int sourceWarehouseId,
        CancellationToken cancellationToken)
    {
        if (expenses.Count == 0)
        {
            throw new InvalidOperationException("Документ перемещения не содержит строк.");
        }

        var issueIds = expenses
            .Where(expense => expense.ClientIssueId.HasValue)
            .Select(expense => expense.ClientIssueId!.Value)
            .Distinct()
            .ToArray();

        var legacyRows = expenses
            .Where(expense => !expense.ClientIssueId.HasValue)
            .ToArray();

        var nomenclatureIds = expenses
            .Select(expense => expense.Stock.NomenclatureId)
            .Distinct()
            .ToArray();

        var documentNumbers = legacyRows
            .Select(expense => NormalizeCode(expense.Code))
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(code => code.ToUpperInvariant())
            .ToArray();

        var documentDates = legacyRows
            .Select(expense => expense.Date)
            .Distinct()
            .ToArray();

        if (issueIds.Length == 0 && documentNumbers.Length == 0)
        {
            throw new InvalidOperationException(
                "Невозможно определить парные приходы: у документа отсутствует номер и ClientIssueId.");
        }

        IQueryable<Incoming> incomingQuery = _dbContext.Incomings
            .Include(incoming => incoming.Stock)
            .Where(incoming =>
                (incoming.DocType == LegacyTransferDocumentType ||
                 incoming.DocType == WarehouseScanTransferDocumentType) &&
                (!incoming.InWarehouseId.HasValue ||
                 incoming.InWarehouseId.Value == sourceWarehouseId) &&
                nomenclatureIds.Contains(incoming.Stock.NomenclatureId) &&
                ((incoming.ClientIssueId.HasValue &&
                  issueIds.Contains(incoming.ClientIssueId.Value)) ||
                 (documentNumbers.Contains((incoming.Code ?? string.Empty).Trim().ToUpper()) &&
                  documentDates.Contains(incoming.Date))));

        var incomingCandidates = await incomingQuery.ToListAsync(cancellationToken);
        var links = new List<TransferLink>();

        var expenseGroups = expenses.GroupBy(expense => (
            IssueId: expense.ClientIssueId,
            NomenclatureId: expense.Stock.NomenclatureId,
            LinkCode: expense.ClientIssueId.HasValue ? string.Empty : NormalizeCode(expense.Code),
            LinkDate: expense.ClientIssueId.HasValue ? (DateTime?)null : expense.Date));

        foreach (var group in expenseGroups)
        {
            var groupRows = group.ToArray();
            var first = groupRows[0];

            var matchingIncomings = incomingCandidates
                .Where(incoming =>
                    incoming.Stock.NomenclatureId == first.Stock.NomenclatureId &&
                    (first.ClientIssueId.HasValue
                        ? incoming.ClientIssueId == first.ClientIssueId
                        : NormalizeCode(incoming.Code).Equals(
                              NormalizeCode(first.Code),
                              StringComparison.OrdinalIgnoreCase) &&
                          incoming.Date == first.Date))
                .ToArray();

            if (matchingIncomings.Length != 1)
            {
                throw new InvalidOperationException(
                    "Не удалось однозначно определить парный приход одной или нескольких строк. " +
                    "Изменения документа отменены.");
            }

            var incoming = matchingIncomings[0];
            if (incoming.Stock is null || incoming.Stock.WarehouseId <= 0)
            {
                throw new InvalidOperationException("Не найден склад получателя для парного прихода.");
            }

            links.Add(new TransferLink(incoming, groupRows));
        }

        if (links.Select(link => link.Incoming.Id).Distinct().Count() != links.Count)
        {
            throw new InvalidOperationException(
                "Один приход связан с несколькими группами строк. Изменения документа отменены.");
        }

        return links;
    }

    private static void ValidateTransferLinks(IReadOnlyList<TransferLink> links)
    {
        foreach (var link in links)
        {
            var expenseQuantity = link.Expenses.Sum(expense => expense.Quantity);
            if (expenseQuantity <= 0 || expenseQuantity != link.Incoming.Quantity)
            {
                throw new InvalidOperationException(
                    "Суммарное количество расхода не совпадает с парным приходом. " +
                    "Остатки не изменены.");
            }

            if (link.Incoming.Stock.ReceivedQuantity < link.Incoming.Quantity)
            {
                throw new InvalidOperationException(
                    "Остаток склада получателя меньше количества парного прихода. " +
                    "Остатки не изменены.");
            }
        }
    }

    private static bool IsTransfer(Expense expense) =>
        string.Equals(
            expense.Defect?.Name,
            TransferDefectName,
            StringComparison.OrdinalIgnoreCase);

    private static string NormalizeCode(string? value) =>
        value?.Trim() ?? string.Empty;
}
