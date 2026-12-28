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
    public int StockId { get; init; }
    public int WarehouseId { get; init; }
    public string WarehouseName { get; init; } = string.Empty;
    public int DestinationWarehouseId { get; init; }
    public string DestinationWarehouseName { get; init; } = string.Empty;
    public int NomenclatureId { get; init; }
    public int EquipmentId { get; init; }
    public int DriverId { get; init; }
    public int DefectId { get; init; }
    public int DefectGroupId { get; init; }
    public string DefectGroupName { get; init; } = string.Empty;
    public int Term { get; init; }

    public string NomenclatureName { get; init; } = string.Empty;
    public string NomenclatureCode { get; init; } = string.Empty;
    public string NomenclatureArticle { get; init; } = string.Empty;
    public string UnitOfMeasure { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public decimal AvailableQuantity { get; init; }
    public string EquipmentName { get; init; } = string.Empty;
    public string EquipmentStateNumber { get; init; } = string.Empty;
    public string DriverName { get; init; } = string.Empty;
    public string DriverFullName { get; init; } = string.Empty;
    public string DefectName { get; init; } = string.Empty;
}
