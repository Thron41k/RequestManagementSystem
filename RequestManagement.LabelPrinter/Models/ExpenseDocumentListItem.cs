using System.Collections.ObjectModel;
using System.Globalization;

namespace RequestManagement.LabelPrinter.Models;

public sealed class ExpenseDocumentListItem
{
    public ExpenseDocumentListItem(string key, IEnumerable<ExpenseListItem> items)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(items);

        var expenseItems = items.ToArray();
        if (expenseItems.Length == 0)
        {
            throw new ArgumentException("Документ должен содержать хотя бы одну строку.", nameof(items));
        }

        var first = expenseItems[0];

        Key = key;
        Date = first.Date;
        Code = first.Code;
        DestinationWarehouseName = first.DestinationWarehouseName;
        EquipmentName = first.EquipmentName;
        EquipmentStateNumber = first.EquipmentStateNumber;
        DriverName = first.DriverName;
        ItemsCount = expenseItems.Length;
        TotalQuantity = expenseItems.Sum(item => item.Quantity);
        Items = new ObservableCollection<ExpenseListItem>(expenseItems);
    }

    public string Key { get; }
    public DateTime Date { get; }
    public string Code { get; }
    public string DestinationWarehouseName { get; }
    public string EquipmentName { get; }
    public string EquipmentStateNumber { get; }
    public string DriverName { get; }
    public int ItemsCount { get; }
    public decimal TotalQuantity { get; }
    public ObservableCollection<ExpenseListItem> Items { get; }

    public static string CreateGroupingKey(ExpenseListItem expense)
    {
        ArgumentNullException.ThrowIfNull(expense);

        if (expense.ClientIssueId is Guid issueId)
        {
            return $"ISSUE:{issueId:N}";
        }

        var commonKey = string.Join(
            "|",
            expense.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            expense.EquipmentId.ToString(CultureInfo.InvariantCulture),
            expense.DriverId.ToString(CultureInfo.InvariantCulture),
            Normalize(expense.DestinationWarehouseName));

        return string.IsNullOrWhiteSpace(expense.Code)
            ? $"UNNUMBERED:{commonKey}"
            : $"DOCUMENT:{commonKey}:{Normalize(expense.Code)}";
    }

    private static string Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() ?? string.Empty;
}
