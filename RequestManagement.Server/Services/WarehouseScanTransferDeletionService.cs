using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RequestManagement.Common.Models;
using RequestManagement.Server.Data;

namespace RequestManagement.Server.Services;

/// <summary>
/// Deletes WarehouseScan transfers as one operation, reversing both sides
/// of the stock movement. Ordinary incoming and expense records keep their
/// existing single-sided deletion behavior.
/// </summary>
public sealed class WarehouseScanTransferDeletionService(
    ApplicationDbContext dbContext,
    ILogger<WarehouseScanTransferDeletionService> logger)
{
    private const string WarehouseScanDocumentType = "Перемещение WarehouseScan";

    private readonly ApplicationDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    private readonly ILogger<WarehouseScanTransferDeletionService> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public Task<bool> DeleteIncomingAsync(int id, CancellationToken cancellationToken = default) =>
        DeleteIncomingsAsync([id], cancellationToken);

    public Task<bool> DeleteExpenseAsync(int id, CancellationToken cancellationToken = default) =>
        DeleteExpensesAsync([id], cancellationToken);

    public async Task<bool> DeleteIncomingsAsync(
        IReadOnlyCollection<int> requestIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestIds);

        var ids = requestIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return false;
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var incomings = await _dbContext.Incomings
                .Include(incoming => incoming.Stock)
                .Where(incoming => ids.Contains(incoming.Id))
                .ToListAsync(cancellationToken);

            if (incomings.Count == 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return false;
            }

            var expensesToDelete = new Dictionary<int, Expense>();

            foreach (var incoming in incomings.Where(IsWarehouseScanIncoming))
            {
                if (incoming.ClientIssueId is not Guid clientIssueId)
                {
                    throw new InvalidOperationException(
                        $"Приход WarehouseScan #{incoming.Id} не связан с локальной выдачей. Удаление остановлено, чтобы не оставить расход без парного прихода.");
                }

                var transferExpenses = await LoadTransferExpensesAsync(
                    incoming,
                    clientIssueId,
                    cancellationToken);

                foreach (var expense in transferExpenses)
                {
                    expensesToDelete.TryAdd(expense.Id, expense);
                }
            }

            foreach (var expense in expensesToDelete.Values)
            {
                expense.Stock.ConsumedQuantity -= expense.Quantity;
            }

            foreach (var incoming in incomings)
            {
                incoming.Stock.ReceivedQuantity -= incoming.Quantity;
            }

            _dbContext.Expenses.RemoveRange(expensesToDelete.Values);
            _dbContext.Incomings.RemoveRange(incomings);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation(
                "Deleted {IncomingCount} incoming records and {ExpenseCount} expense records; WarehouseScan transfers were reversed on both warehouses.",
                incomings.Count,
                expensesToDelete.Count);

            return true;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<bool> DeleteExpensesAsync(
        IReadOnlyCollection<int> requestIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestIds);

        var ids = requestIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return false;
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var selectedExpenses = await _dbContext.Expenses
                .Include(expense => expense.Stock)
                .Where(expense => ids.Contains(expense.Id))
                .ToListAsync(cancellationToken);

            if (selectedExpenses.Count == 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return false;
            }

            var transferIssueIds = new HashSet<Guid>();
            var standaloneExpenses = new Dictionary<int, Expense>();

            foreach (var expense in selectedExpenses)
            {
                var clientIssueId = expense.ClientIssueId ??
                    await ResolveLegacyClientIssueIdAsync(expense, cancellationToken);

                if (clientIssueId.HasValue)
                {
                    transferIssueIds.Add(clientIssueId.Value);
                }
                else
                {
                    standaloneExpenses.TryAdd(expense.Id, expense);
                }
            }

            var incomingsByIssue = transferIssueIds.Count == 0
                ? new List<Incoming>()
                : await _dbContext.Incomings
                    .Include(incoming => incoming.Stock)
                    .Where(incoming =>
                        incoming.ClientIssueId.HasValue &&
                        transferIssueIds.Contains(incoming.ClientIssueId.Value))
                    .ToListAsync(cancellationToken);

            if (incomingsByIssue.Count != transferIssueIds.Count ||
                incomingsByIssue.Any(incoming => !IsWarehouseScanIncoming(incoming)))
            {
                throw new InvalidOperationException(
                    "Для выбранного расхода WarehouseScan не найден ровно один парный приход. Удаление остановлено, чтобы не нарушить остатки.");
            }

            var expensesToDelete = new Dictionary<int, Expense>(standaloneExpenses);

            foreach (var incoming in incomingsByIssue)
            {
                var clientIssueId = incoming.ClientIssueId!.Value;
                var transferExpenses = await LoadTransferExpensesAsync(
                    incoming,
                    clientIssueId,
                    cancellationToken);

                foreach (var expense in transferExpenses)
                {
                    expensesToDelete.TryAdd(expense.Id, expense);
                }
            }

            foreach (var expense in expensesToDelete.Values)
            {
                expense.Stock.ConsumedQuantity -= expense.Quantity;
            }

            foreach (var incoming in incomingsByIssue)
            {
                incoming.Stock.ReceivedQuantity -= incoming.Quantity;
            }

            _dbContext.Expenses.RemoveRange(expensesToDelete.Values);
            _dbContext.Incomings.RemoveRange(incomingsByIssue);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation(
                "Deleted {ExpenseCount} expense records and {IncomingCount} paired incoming records; WarehouseScan transfers were reversed on both warehouses.",
                expensesToDelete.Count,
                incomingsByIssue.Count);

            return true;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<List<Expense>> LoadTransferExpensesAsync(
        Incoming incoming,
        Guid clientIssueId,
        CancellationToken cancellationToken)
    {
        if (incoming.InWarehouseId is not int sourceWarehouseId)
        {
            throw new InvalidOperationException(
                $"У прихода WarehouseScan #{incoming.Id} не указан склад списания. Удаление остановлено.");
        }

        var linkedExpenses = await _dbContext.Expenses
            .Include(expense => expense.Stock)
            .Where(expense => expense.ClientIssueId == clientIssueId)
            .ToListAsync(cancellationToken);

        if (linkedExpenses.Count == 0)
        {
            throw new InvalidOperationException(
                $"Для выдачи WarehouseScan {clientIssueId} не найдены строки расхода. Удаление остановлено.");
        }

        var anchor = linkedExpenses[0];
        if (linkedExpenses.Any(expense => !MatchesTransferLine(expense, incoming, anchor)))
        {
            throw new InvalidOperationException(
                $"Строки расхода выдачи WarehouseScan {clientIssueId} не соответствуют парному приходу. Удаление остановлено.");
        }

        // Older WarehouseScan uploads stored ClientIssueId only on the first
        // expense row. Recover the remaining split rows when the transfer
        // identity is unambiguous and associate them before deleting.
        var legacySplitExpenses = string.IsNullOrWhiteSpace(incoming.Code)
            ? new List<Expense>()
            : await _dbContext.Expenses
            .Include(expense => expense.Stock)
            .Where(expense =>
                expense.ClientIssueId == null &&
                expense.Code == incoming.Code &&
                expense.Date == incoming.Date &&
                expense.EquipmentId == anchor.EquipmentId &&
                expense.DriverId == anchor.DriverId &&
                expense.Stock.WarehouseId == sourceWarehouseId &&
                expense.Stock.NomenclatureId == incoming.Stock.NomenclatureId)
            .ToListAsync(cancellationToken);

        var allExpenses = linkedExpenses
            .Concat(legacySplitExpenses)
            .DistinctBy(expense => expense.Id)
            .ToList();

        if (allExpenses.Any(expense => !MatchesTransferLine(expense, incoming, anchor)) ||
            allExpenses.Sum(expense => expense.Quantity) != incoming.Quantity)
        {
            throw new InvalidOperationException(
                $"Невозможно однозначно сопоставить все строки расхода с приходом выдачи WarehouseScan {clientIssueId}. Остатки не изменены.");
        }

        foreach (var expense in legacySplitExpenses)
        {
            expense.ClientIssueId = clientIssueId;
        }

        return allExpenses;
    }

    private async Task<Guid?> ResolveLegacyClientIssueIdAsync(
        Expense expense,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(expense.Code))
        {
            return null;
        }

        var candidateIncomings = await _dbContext.Incomings
            .Include(incoming => incoming.Stock)
            .Where(incoming =>
                incoming.DocType == WarehouseScanDocumentType &&
                incoming.ClientIssueId.HasValue &&
                incoming.Code == expense.Code &&
                incoming.Date == expense.Date &&
                incoming.InWarehouseId == expense.Stock.WarehouseId &&
                incoming.Stock.NomenclatureId == expense.Stock.NomenclatureId)
            .ToListAsync(cancellationToken);

        if (candidateIncomings.Count == 0)
        {
            return null;
        }

        var candidateIds = candidateIncomings
            .Select(incoming => incoming.ClientIssueId!.Value)
            .ToArray();

        var anchors = await _dbContext.Expenses
            .Include(candidate => candidate.Stock)
            .Where(candidate =>
                candidate.ClientIssueId.HasValue &&
                candidateIds.Contains(candidate.ClientIssueId.Value))
            .ToListAsync(cancellationToken);

        var matches = candidateIncomings
            .Where(incoming => anchors.Any(anchor =>
                anchor.ClientIssueId == incoming.ClientIssueId &&
                MatchesTransferLine(expense, incoming, anchor)))
            .ToList();

        if (matches.Count == 1)
        {
            return matches[0].ClientIssueId;
        }

        throw new InvalidOperationException(
            matches.Count == 0
                ? $"Расход #{expense.Id} похож на строку WarehouseScan, но его парную выдачу нельзя подтвердить. Удаление остановлено."
                : $"Расход #{expense.Id} подходит к нескольким выдачам WarehouseScan. Удаление остановлено из-за неоднозначной связи.");
    }

    private static bool IsWarehouseScanIncoming(Incoming incoming) =>
        string.Equals(
            incoming.DocType,
            WarehouseScanDocumentType,
            StringComparison.Ordinal);

    private static bool MatchesTransferLine(
        Expense expense,
        Incoming incoming,
        Expense anchor) =>
        incoming.InWarehouseId.HasValue &&
        expense.Code == incoming.Code &&
        expense.Date == incoming.Date &&
        expense.EquipmentId == anchor.EquipmentId &&
        expense.DriverId == anchor.DriverId &&
        expense.Stock.WarehouseId == incoming.InWarehouseId.Value &&
        expense.Stock.NomenclatureId == incoming.Stock.NomenclatureId;
}
