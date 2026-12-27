using System.Globalization;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.Server.Controllers;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcExpenseService(ExpenseService.ExpenseServiceClient client)
{
    public async Task<IReadOnlyList<ExpenseListItem>> GetAllAsync(
        string filter,
        int warehouseId,
        int equipmentId,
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
                FromDate = fromDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                ToDate = toDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            },
            cancellationToken: cancellationToken);

        return response.Expenses.Select(Map).ToList();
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

    private static ExpenseListItem Map(Expense source)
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
            WarehouseName = stock.Warehouse?.Name ?? string.Empty,
            NomenclatureName = nomenclature?.Name ?? string.Empty,
            NomenclatureCode = nomenclature?.Code ?? string.Empty,
            NomenclatureArticle = nomenclature?.Article ?? string.Empty,
            UnitOfMeasure = nomenclature?.UnitOfMeasure ?? string.Empty,
            Quantity = (decimal)source.Quantity,
            EquipmentName = source.Equipment?.Name ?? string.Empty,
            EquipmentStateNumber = source.Equipment?.LicensePlate ?? string.Empty,
            DriverName = source.Driver?.ShortName ?? source.Driver?.FullName ?? string.Empty,
            DefectName = source.Defect?.Name ?? string.Empty
        };
    }
}