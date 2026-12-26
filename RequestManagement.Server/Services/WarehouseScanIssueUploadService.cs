using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RequestManagement.Common.Models;
using RequestManagement.Server.Controllers;
using RequestManagement.Server.Data;
using StockEntity = RequestManagement.Common.Models.Stock;
using ExpenseEntity = RequestManagement.Common.Models.Expense;
using IncomingEntity = RequestManagement.Common.Models.Incoming;

namespace RequestManagement.Server.Services;

/// <summary>
/// Adds an issue as expense and receipt lines to a document grouped by
/// equipment and destination warehouse. Both stock updates and document lines
/// are committed atomically for each issue.
/// </summary>
public sealed class WarehouseScanIssueUploadService(
    ApplicationDbContext dbContext,
    ILogger<WarehouseScanIssueUploadService> logger)
{
    private const string WarehouseScanDocumentType = "Перемещение WarehouseScan";
    private readonly ApplicationDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    private readonly ILogger<WarehouseScanIssueUploadService> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<WarehouseScanIssueUploadResult> UploadAsync(
        WarehouseScanIssueUploadItem item,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!Guid.TryParse(item.ClientIssueId, out var clientIssueId))
        {
            return Failure(item.ClientIssueId, "Некорректный идентификатор локальной выдачи.");
        }

        if (!double.IsFinite(item.Quantity) ||
            item.Quantity <= 0 ||
            !decimal.TryParse(
                item.Quantity.ToString("R", CultureInfo.InvariantCulture),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var quantity) ||
            decimal.Round(quantity, 3) != quantity)
        {
            return Failure(item.ClientIssueId, "Количество должно быть положительным и содержать не более трёх знаков после запятой.");
        }

        if (item.NomenclatureId <= 0 ||
            item.SourceWarehouseId <= 0 ||
            item.DestinationWarehouseId <= 0)
        {
            return Failure(item.ClientIssueId, "Не указана номенклатура или склад перемещения.");
        }

        if (item.SourceWarehouseId == item.DestinationWarehouseId)
        {
            return Failure(item.ClientIssueId, "Склад назначения должен отличаться от склада списания.");
        }

        if (!DateTimeOffset.TryParse(
                item.CreatedAtUtc,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var createdAt))
        {
            return Failure(item.ClientIssueId, "Не удалось определить дату выдачи.");
        }

        var equipmentId = item.EquipmentId > 0 ? item.EquipmentId : 1;
        var driverId = item.DriverId > 0 ? item.DriverId : 1;
        var legacyTransferCode = $"WS-{clientIssueId:N}";
        var transferDate = createdAt.UtcDateTime;

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            var existingExpenses = await _dbContext.Expenses
                .AsNoTracking()
                .Include(expense => expense.Stock)
                .Where(expense => expense.ClientIssueId == clientIssueId)
                .OrderBy(expense => expense.Id)
                .ToListAsync(cancellationToken);

            var existingIncoming = await _dbContext.Incomings
                .AsNoTracking()
                .Include(incoming => incoming.Stock)
                .FirstOrDefaultAsync(
                    incoming => incoming.ClientIssueId == clientIssueId,
                    cancellationToken);

            if (existingExpenses.Count > 0 && existingIncoming is not null)
            {
                var sameTransfer = await IsSameTransferAsync(
                    existingExpenses[0],
                    existingIncoming,
                    clientIssueId,
                    item.SourceWarehouseId,
                    item.DestinationWarehouseId,
                    item.NomenclatureId,
                    quantity,
                    equipmentId,
                    driverId,
                    transferDate,
                    cancellationToken);

                if (!sameTransfer)
                {
                    throw new InvalidOperationException(
                        "Эта выдача уже проведена на сервере, но локальные данные после отправки были изменены. Проверьте документы и остатки на сервере; повторное перемещение не создано.");
                }

                await transaction.CommitAsync(cancellationToken);
                return Success(item.ClientIssueId, existingExpenses[0].Id, existingIncoming.Id, alreadyProcessed: true);
            }

            if (existingExpenses.Count > 0 || existingIncoming is not null)
            {
                throw new InvalidOperationException(
                    "На сервере обнаружена неполная пара документов для этой выдачи. Повторная запись остановлена; требуется проверка данных.");
            }

            if (!await _dbContext.Warehouses.AnyAsync(
                    warehouse => warehouse.Id == item.SourceWarehouseId, cancellationToken))
            {
                throw new InvalidOperationException("Склад списания не найден на сервере. Синхронизируйте справочники.");
            }

            if (!await _dbContext.Warehouses.AnyAsync(
                    warehouse => warehouse.Id == item.DestinationWarehouseId, cancellationToken))
            {
                throw new InvalidOperationException("Склад назначения не найден на сервере. Синхронизируйте справочники.");
            }

            if (!await _dbContext.Nomenclatures.AnyAsync(
                    nomenclature => nomenclature.Id == item.NomenclatureId, cancellationToken))
            {
                throw new InvalidOperationException("Номенклатура не найдена на сервере. Синхронизируйте справочники.");
            }

            if (!await _dbContext.Equipments.AnyAsync(
                    equipment => equipment.Id == equipmentId, cancellationToken))
            {
                throw new InvalidOperationException("Выбранная техника не найдена на сервере. Синхронизируйте справочники.");
            }

            if (!await _dbContext.Drivers.AnyAsync(
                    driver => driver.Id == driverId, cancellationToken))
            {
                throw new InvalidOperationException("Выбранный водитель не найден на сервере. Синхронизируйте справочники.");
            }

            const int defaultDefectId = 1;
            const int defaultApplicationId = 1;

            if (!await _dbContext.Defects.AnyAsync(
                    defect => defect.Id == defaultDefectId, cancellationToken) ||
                !await _dbContext.Applications.AnyAsync(
                    application => application.Id == defaultApplicationId, cancellationToken))
            {
                throw new InvalidOperationException("Не найдены системные значения для оформления документов расхода и прихода.");
            }

            var sourceStocks = await _dbContext.Stocks
                .Where(stock =>
                    stock.WarehouseId == item.SourceWarehouseId &&
                    stock.NomenclatureId == item.NomenclatureId)
                .OrderBy(stock => stock.Id)
                .ToListAsync(cancellationToken);

            var available = sourceStocks.Sum(stock => stock.FinalQuantity);
            if (available < quantity)
            {
                throw new InvalidOperationException(
                    $"Недостаточно остатка на складе списания. Доступно: {available:0.###}.");
            }

            var destinationStock = await _dbContext.Stocks
                .Where(stock =>
                    stock.WarehouseId == item.DestinationWarehouseId &&
                    stock.NomenclatureId == item.NomenclatureId)
                .OrderBy(stock => stock.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (destinationStock is null)
            {
                destinationStock = new StockEntity
                {
                    WarehouseId = item.DestinationWarehouseId,
                    NomenclatureId = item.NomenclatureId,
                    InitialQuantity = 0,
                    ReceivedQuantity = 0,
                    ConsumedQuantity = 0
                };
                _dbContext.Stocks.Add(destinationStock);
            }

            // Reuse the latest WarehouseScan document for the equipment and
            // destination warehouse. A deterministic fallback keeps concurrent
            // uploads for the same pair on the same document code.
            var transferCode = await FindOrCreateTransferDocumentCodeAsync(
                equipmentId,
                item.DestinationWarehouseId,
                cancellationToken);

            // A warehouse may contain multiple Stock rows for the same
            // nomenclature. Split the expense across available rows so the
            // aggregate balance shown by WarehouseScan is respected.
            var expenses = new List<ExpenseEntity>();
            var remainingQuantity = quantity;

            foreach (var stock in sourceStocks)
            {
                var stockAvailable = Math.Max(0, stock.FinalQuantity);
                var allocatedQuantity = Math.Min(stockAvailable, remainingQuantity);
                if (allocatedQuantity <= 0)
                {
                    continue;
                }

                stock.ConsumedQuantity += allocatedQuantity;

                expenses.Add(new ExpenseEntity
                {
                    // The unique client id stays on one anchor row. Additional
                    // rows share the document code and commit in this transaction.
                    ClientIssueId = expenses.Count == 0 ? clientIssueId : null,
                    Code = transferCode,
                    StockId = stock.Id,
                    Quantity = allocatedQuantity,
                    EquipmentId = equipmentId,
                    DriverId = driverId,
                    DefectId = defaultDefectId,
                    Date = transferDate
                });

                remainingQuantity -= allocatedQuantity;
                if (remainingQuantity == 0)
                {
                    break;
                }
            }

            if (remainingQuantity > 0)
            {
                throw new InvalidOperationException(
                    "Не удалось распределить количество по остаткам склада. Синхронизируйте остатки и повторите отправку.");
            }

            var incoming = new IncomingEntity
            {
                ClientIssueId = clientIssueId,
                Code = transferCode,
                DocType = WarehouseScanDocumentType,
                Stock = destinationStock,
                Quantity = quantity,
                Date = transferDate,
                ApplicationId = defaultApplicationId,
                InWarehouseId = item.SourceWarehouseId
            };

            destinationStock.ReceivedQuantity += quantity;

            _dbContext.Expenses.AddRange(expenses);
            _dbContext.Incomings.Add(incoming);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Success(item.ClientIssueId, expenses[0].Id, incoming.Id, alreadyProcessed: false);
        }
        catch (OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();
            throw;
        }
        catch (Exception exception)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _dbContext.ChangeTracker.Clear();

            // A concurrent retry with the same client key may have committed
            // first. The unique indexes enforce this even when requests race.
            try
            {
                var persistedExpenses = await _dbContext.Expenses
                    .AsNoTracking()
                    .Include(expense => expense.Stock)
                    .Where(expense => expense.ClientIssueId == clientIssueId)
                    .OrderBy(expense => expense.Id)
                    .ToListAsync(cancellationToken);

                var persistedIncoming = await _dbContext.Incomings
                    .AsNoTracking()
                    .Include(incoming => incoming.Stock)
                    .FirstOrDefaultAsync(
                        incoming => incoming.ClientIssueId == clientIssueId, cancellationToken);

                if (persistedExpenses.Count > 0 &&
                    persistedIncoming is not null &&
                    await IsSameTransferAsync(
                        persistedExpenses[0],
                        persistedIncoming,
                        clientIssueId,
                        item.SourceWarehouseId,
                        item.DestinationWarehouseId,
                        item.NomenclatureId,
                        quantity,
                        equipmentId,
                        driverId,
                        transferDate,
                        cancellationToken))
                {
                    return Success(
                        item.ClientIssueId,
                        persistedExpenses[0].Id,
                        persistedIncoming.Id,
                        alreadyProcessed: true);
                }
            }
            catch (Exception lookupException)
            {
                _logger.LogError(lookupException,
                    "Unable to verify WarehouseScan issue {ClientIssueId} after upload failure.",
                    clientIssueId);
            }

            if (exception is InvalidOperationException)
            {
                return Failure(item.ClientIssueId, exception.Message);
            }

            _logger.LogError(exception,
                "Failed to upload WarehouseScan issue {ClientIssueId}.",
                clientIssueId);

            return Failure(
                item.ClientIssueId,
                "Не удалось провести перемещение на сервере. Запись сохранена на устройстве; повторите отправку.");
        }
    }

    private async Task<string> FindOrCreateTransferDocumentCodeAsync(
        int equipmentId,
        int destinationWarehouseId,
        CancellationToken cancellationToken)
    {
        var existingDocumentCode = await (
            from expense in _dbContext.Expenses.AsNoTracking()
            join incoming in _dbContext.Incomings.AsNoTracking()
                on expense.Code equals incoming.Code
            where expense.EquipmentId == equipmentId &&
                  expense.Code != null &&
                  incoming.DocType == WarehouseScanDocumentType &&
                  incoming.Stock.WarehouseId == destinationWarehouseId
            group incoming by expense.Code into document
            orderby document.Max(item => item.Date) descending
            select document.Key
        ).FirstOrDefaultAsync(cancellationToken);

        return existingDocumentCode ?? $"WS-G{equipmentId}-{destinationWarehouseId}";
    }

    private async Task<bool> IsSameTransferAsync(
        ExpenseEntity expenseAnchor,
        IncomingEntity incoming,
        Guid clientIssueId,
        int sourceWarehouseId,
        int destinationWarehouseId,
        int nomenclatureId,
        decimal quantity,
        int equipmentId,
        int driverId,
        DateTime transferDate,
        CancellationToken cancellationToken)
    {
        if (incoming.ClientIssueId != clientIssueId ||
            incoming.Quantity != quantity ||
            incoming.Date != transferDate ||
            incoming.DocType != WarehouseScanDocumentType ||
            incoming.Stock.WarehouseId != destinationWarehouseId ||
            incoming.Stock.NomenclatureId != nomenclatureId ||
            incoming.InWarehouseId != sourceWarehouseId ||
            expenseAnchor.Code != incoming.Code ||
            expenseAnchor.Stock.WarehouseId != sourceWarehouseId ||
            expenseAnchor.Stock.NomenclatureId != nomenclatureId ||
            expenseAnchor.EquipmentId != equipmentId ||
            expenseAnchor.DriverId != driverId ||
            expenseAnchor.Date != transferDate)
        {
            return false;
        }

        // Compatibility with records uploaded before document grouping: their
        // document code was unique per client issue, so every split expense row
        // can still be found and its total verified.
        var legacyTransferCode = $"WS-{clientIssueId:N}";
        if (!string.Equals(incoming.Code, legacyTransferCode, StringComparison.OrdinalIgnoreCase))
        {
            // New grouped documents contain many issues under the same code.
            // Incoming.ClientIssueId verifies the full line quantity; the
            // expense anchor verifies the matching equipment/driver/source.
            return true;
        }

        var legacyExpenses = await _dbContext.Expenses
            .AsNoTracking()
            .Include(expense => expense.Stock)
            .Where(expense => expense.Code == legacyTransferCode)
            .ToListAsync(cancellationToken);

        return legacyExpenses.Count > 0 &&
               legacyExpenses.Sum(expense => expense.Quantity) == quantity &&
               legacyExpenses.All(expense =>
                   expense.Stock.WarehouseId == sourceWarehouseId &&
                   expense.Stock.NomenclatureId == nomenclatureId &&
                   expense.EquipmentId == equipmentId &&
                   expense.DriverId == driverId &&
                   expense.Date == transferDate);
    }

    private static WarehouseScanIssueUploadResult Success(
        string clientIssueId,
        int expenseId,
        int incomingId,
        bool alreadyProcessed) =>
        new()
        {
            ClientIssueId = clientIssueId,
            Success = true,
            AlreadyProcessed = alreadyProcessed,
            ExpenseId = expenseId,
            IncomingId = incomingId
        };

    private static WarehouseScanIssueUploadResult Failure(string clientIssueId, string message) =>
        new()
        {
            ClientIssueId = clientIssueId ?? string.Empty,
            Success = false,
            Error = message
        };
}
