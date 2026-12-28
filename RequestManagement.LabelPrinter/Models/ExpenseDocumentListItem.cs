using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

namespace RequestManagement.LabelPrinter.Models;

public sealed class ExpenseDocumentListItem : INotifyPropertyChanged
{
    private bool _isUpdatingSelection;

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
        EquipmentName = first.EquipmentName;
        EquipmentStateNumber = first.EquipmentStateNumber;
        DriverName = first.DriverName;
        ItemsCount = expenseItems.Length;
        HasUnlinkedRows = expenseItems.Any(item => !item.ClientIssueId.HasValue);
        Items = new ObservableCollection<ExpenseListItem>(expenseItems);

        var transferRows = expenseItems
            .Where(item => string.Equals(
                item.DefectName,
                "Перемещение",
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        IsWarehouseTransfer = transferRows.Length == expenseItems.Length;
        HasMixedExpenseTypes = transferRows.Length > 0 && transferRows.Length != expenseItems.Length;

        var destinationIds = expenseItems
            .Select(item => item.DestinationWarehouseId)
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

        var hasDestinationForEveryRow = expenseItems.All(item => item.DestinationWarehouseId > 0);
        DestinationWarehouseId = IsWarehouseTransfer && hasDestinationForEveryRow && destinationIds.Length == 1
            ? destinationIds[0]
            : null;

        DestinationWarehouseName = DestinationWarehouseId.HasValue
            ? expenseItems[0].DestinationWarehouseName
            : string.Empty;

        var sourceWarehouseIds = expenseItems
            .Select(item => item.WarehouseId)
            .Distinct()
            .ToArray();

        SourceWarehouseId = sourceWarehouseIds.Length == 1
            ? sourceWarehouseIds[0]
            : null;

        foreach (var item in Items)
        {
            item.PropertyChanged += OnExpenseItemPropertyChanged;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? SelectionChanged;

    public string Key { get; }
    public DateTime Date { get; }
    public string Code { get; }
    public string DestinationWarehouseName { get; }
    public int? DestinationWarehouseId { get; }
    public int? SourceWarehouseId { get; }
    public string EquipmentName { get; }
    public string EquipmentStateNumber { get; }
    public string DriverName { get; }
    public int ItemsCount { get; }
    public bool IsWarehouseTransfer { get; }
    public bool HasMixedExpenseTypes { get; }
    public bool HasUnlinkedRows { get; }
    public ObservableCollection<ExpenseListItem> Items { get; }

    /// <summary>
    /// True when all rows are selected, false when none are selected,
    /// and null when the document contains a partial selection.
    /// </summary>
    public bool? AreAllItemsSelected
    {
        get
        {
            var selectedCount = Items.Count(item => item.IsSelected);
            return selectedCount == 0
                ? false
                : selectedCount == Items.Count
                    ? true
                    : null;
        }
        set
        {
            if (value is not bool selected)
            {
                return;
            }

            _isUpdatingSelection = true;
            try
            {
                foreach (var item in Items)
                {
                    item.IsSelected = selected;
                }
            }
            finally
            {
                _isUpdatingSelection = false;
                OnPropertyChanged(nameof(AreAllItemsSelected));
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public static string CreateGroupingKey(ExpenseListItem expense)
    {
        ArgumentNullException.ThrowIfNull(expense);

        var isTransfer = string.Equals(
            expense.DefectName,
            "Перемещение",
            StringComparison.OrdinalIgnoreCase);

        var commonKey = string.Join(
            "|",
            expense.WarehouseId.ToString(CultureInfo.InvariantCulture),
            expense.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            expense.EquipmentId.ToString(CultureInfo.InvariantCulture),
            expense.DriverId.ToString(CultureInfo.InvariantCulture),
            isTransfer ? "TRANSFER" : "EXPENSE",
            expense.DestinationWarehouseId > 0
                ? expense.DestinationWarehouseId.ToString(CultureInfo.InvariantCulture)
                : Normalize(expense.DestinationWarehouseName));

        if (!string.IsNullOrWhiteSpace(expense.Code))
        {
            return $"DOCUMENT:{commonKey}:{Normalize(expense.Code)}";
        }

        return expense.ClientIssueId is Guid issueId
            ? $"ISSUE:{issueId:N}:{commonKey}"
            : $"UNNUMBERED:{commonKey}";
    }

    private void OnExpenseItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ExpenseListItem.IsSelected) || _isUpdatingSelection)
        {
            return;
        }

        OnPropertyChanged(nameof(AreAllItemsSelected));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private static string Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() ?? string.Empty;
}
