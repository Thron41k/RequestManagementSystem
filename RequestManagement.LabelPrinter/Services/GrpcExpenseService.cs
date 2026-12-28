using System.Globalization;
using RequestManagement.LabelPrinter.Models;
using CommonWarehouse = RequestManagement.Common.Models.Warehouse;
using RequestManagement.Server.Controllers;
using GrpcExpense = RequestManagement.Server.Controllers.Expense;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcExpenseService(ExpenseService.ExpenseServiceClient client)
{
    public async Task<IReadOnlyList<ExpenseListItem>> GetAllAsync(
        string filter,
        int warehouseId,
        int equipmentId,
        int driverId,
        int defectId,
        DateTime fromDate,
        DateTime toDate,
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllExpensesAsync(
            new GetAllExpensesRequest
            {
                Filter = filter?.Trim() ?? string.Empty,
                WarehouseId = warehouseId,
                EquipmentId = equipmentId,
                DriverId = driverId,
                DefectId = defectId,
                FromDate = fromDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                ToDate = toDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            },
            cancellationToken: cancellationToken);

        if (response.Expenses.Count == 0)
        {
            return [];
        }

        // Load transfer destinations in one batch instead of making a request per expense row.
        var transfers = await client.GetWarehouseTransfersAsync(
            new GetWarehouseTransfersRequest
            {
                WarehouseId = warehouseId,
                DateFrom = fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DateTo = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            },
            cancellationToken: cancellationToken);

        var destinationWarehouses = transfers.Expenses
            .Where(expense => expense.DestinationWarehouse is { Id: > 0 })
            .ToDictionary(
                expense => expense.Id,
                expense => (
                    Id: expense.DestinationWarehouse!.Id,
                    Name: expense.DestinationWarehouse.Name));

        return response.Expenses
            .Select(expense =>
            {
                var destination = destinationWarehouses.GetValueOrDefault(expense.Id);
                return Map(
                    expense,
                    destination.Id,
                    destination.Name ?? string.Empty);
            })
            .ToList();
    }

    public async Task<bool> UpdateDocumentHeaderAsync(
        IEnumerable<int> expenseIds,
        string documentNumber,
        DateTime date,
        int equipmentId,
        int driverId,
        int destinationWarehouseId = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expenseIds);

        var ids = expenseIds
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

        if (ids.Length == 0)
        {
            throw new ArgumentException("Не выбраны строки документа.", nameof(expenseIds));
        }

        var response = await client.UpdateExpenseDocumentHeaderAsync(
            new UpdateExpenseDocumentHeaderRequest
            {
                ExpenseIds = { ids },
                DocumentNumber = documentNumber?.Trim() ?? string.Empty,
                Date = date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                EquipmentId = equipmentId,
                DriverId = driverId,
                DestinationWarehouseId = destinationWarehouseId
            },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<bool> UpdateAsync(
        int id,
        int stockId,
        decimal quantity,
        int equipmentId,
        int driverId,
        int defectId,
        DateTime date,
        int term,
        CancellationToken cancellationToken = default,
        int destinationWarehouseId = 0)
    {
        var response = await client.UpdateExpenseAsync(
            new UpdateExpenseRequest
            {
                Id = id,
                StockId = stockId,
                Quantity = (double)quantity,
                EquipmentId = equipmentId,
                DriverId = driverId,
                DefectId = defectId,
                Date = date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                Term = term,
                DestinationWarehouseId = destinationWarehouseId
            },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<CommonWarehouse?> GetTransferDestinationWarehouseAsync(
        int sourceWarehouseId,
        DateTime date,
        int expenseId,
        CancellationToken cancellationToken = default)
    {
        if (sourceWarehouseId <= 0 || expenseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceWarehouseId));
        }

        var dateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var response = await client.GetWarehouseTransfersAsync(
            new GetWarehouseTransfersRequest
            {
                WarehouseId = sourceWarehouseId,
                DateFrom = dateText,
                DateTo = dateText
            },
            cancellationToken: cancellationToken);

        var destination = response.Expenses
            .FirstOrDefault(expense => expense.Id == expenseId)?.DestinationWarehouse;

        return destination is { Id: > 0 }
            ? new CommonWarehouse
            {
                Id = destination.Id,
                Name = destination.Name,
                Code = destination.Code
            }
            : null;
    }

    public async Task<bool> DeleteAsync(
        IEnumerable<int> expenseIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expenseIds);

        var ids = expenseIds.Distinct().Where(id => id > 0).ToArray();
        if (ids.Length == 0)
        {
            return false;
        }

        var response = await client.DeleteExpensesAsync(
            new DeleteExpensesRequest { Id = { ids } },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    private static ExpenseListItem Map(
        GrpcExpense source,
        int destinationWarehouseId,
        string destinationWarehouseName)
    {
        var stock = source.Stock;
        var nomenclature = stock.Nomenclature;

        return new ExpenseListItem
        {
            Id = source.Id,
            Code = source.Code ?? string.Empty,
            ClientIssueId = Guid.TryParse(source.ClientIssueId, out var issueId) ? issueId : null,
            Date = DateTime.TryParseExact(
                source.Date,
                "dd.MM.yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date)
                    ? date
                    : DateTime.MinValue,
            StockId = stock.Id,
            WarehouseId = stock.Warehouse?.Id ?? 0,
            WarehouseName = stock.Warehouse?.Name ?? string.Empty,
            DestinationWarehouseId = destinationWarehouseId,
            DestinationWarehouseName = destinationWarehouseName,
            NomenclatureId = nomenclature?.Id ?? 0,
            EquipmentId = source.Equipment.Id,
            DriverId = source.Driver.Id,
            DefectId = source.Defect.Id,
            DefectGroupId = source.Defect.DefectGroup?.Id ?? 0,
            DefectGroupName = source.Defect.DefectGroup?.Name ?? string.Empty,
            Term = source.Term,
            NomenclatureName = nomenclature?.Name ?? string.Empty,
            NomenclatureCode = nomenclature?.Code ?? string.Empty,
            NomenclatureArticle = nomenclature?.Article ?? string.Empty,
            UnitOfMeasure = nomenclature?.UnitOfMeasure ?? string.Empty,
            Quantity = (decimal)source.Quantity,
            AvailableQuantity = (decimal)(stock.InitialQuantity + stock.ReceivedQuantity - stock.ConsumedQuantity),
            EquipmentName = source.Equipment?.Name ?? string.Empty,
            EquipmentStateNumber = source.Equipment?.LicensePlate ?? string.Empty,
            DriverName = source.Driver?.ShortName ?? source.Driver?.FullName ?? string.Empty,
            DriverFullName = source.Driver?.FullName ?? string.Empty,
            DefectName = source.Defect?.Name ?? string.Empty
        };
    }
}
