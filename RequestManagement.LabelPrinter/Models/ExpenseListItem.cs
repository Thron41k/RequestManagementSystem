using CommunityToolkit.Mvvm.ComponentModel;

namespace RequestManagement.LabelPrinter.Models;

public sealed partial class ExpenseListItem : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public int Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public Guid? ClientIssueId { get; init; }
    public DateTime Date { get; init; }
    public string DocumentNumber =>
        !string.IsNullOrWhiteSpace(Code)
            ? Code
            : ClientIssueId.HasValue
                ? "Ожидает номер 1С"
                : "Без номера";

    public string WarehouseName { get; init; } = string.Empty;
    public string NomenclatureName { get; init; } = string.Empty;
    public string NomenclatureCode { get; init; } = string.Empty;
    public string NomenclatureArticle { get; init; } = string.Empty;
    public string UnitOfMeasure { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public string EquipmentName { get; init; } = string.Empty;
    public string EquipmentStateNumber { get; init; } = string.Empty;
    public string DriverName { get; init; } = string.Empty;
    public string DefectName { get; init; } = string.Empty;
}