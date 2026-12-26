using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.Services;
using Microsoft.Maui.Storage;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class IssueEntryViewModel(LocalDatabaseService localDatabase) : ObservableObject
{
    private const string PreferredDestinationWarehouseKey = "warehouse-scan.preferred-destination-warehouse-id";

    private readonly LocalDatabaseService _localDatabase =
        localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));

    private int? _editingIssueId;

    public ObservableCollection<LocalWarehouse> DestinationWarehouses { get; } = [];
    public ObservableCollection<LocalEquipment> EquipmentOptions { get; } = [];
    public ObservableCollection<LocalDriver> DriverOptions { get; } = [];

    [ObservableProperty]
    private LocalNomenclature? _nomenclature;

    [ObservableProperty]
    private LocalWarehouse? _sourceWarehouse;

    [ObservableProperty]
    private LocalWarehouse? _selectedDestinationWarehouse;

    [ObservableProperty]
    private LocalEquipment? _selectedEquipment;

    [ObservableProperty]
    private LocalDriver? _selectedDriver;

    [ObservableProperty]
    private string _quantityText = "1";

    [ObservableProperty]
    private double _quantityStepperValue = 1;

    [ObservableProperty]
    private double _availableQuantity;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public bool IsEditing => _editingIssueId.HasValue;

    public string FormTitle => IsEditing ? "Изменение выдачи" : "Оформление выдачи";

    public string SaveButtonText => IsEditing ? "Сохранить" : "Добавить";

    public string SelectedEquipmentDisplay => SelectedEquipment?.DisplayName ?? "Не выбрана";

    public string SelectedDriverDisplay => SelectedDriver?.FullName ?? "Не выбран";

    public string SelectedDestinationWarehouseDisplay =>
        SelectedDestinationWarehouse?.Name ?? "Выберите склад";

    partial void OnSelectedEquipmentChanged(LocalEquipment? value) =>
        OnPropertyChanged(nameof(SelectedEquipmentDisplay));

    partial void OnSelectedDriverChanged(LocalDriver? value) =>
        OnPropertyChanged(nameof(SelectedDriverDisplay));

    partial void OnSelectedDestinationWarehouseChanged(LocalWarehouse? value) =>
        OnPropertyChanged(nameof(SelectedDestinationWarehouseDisplay));

    public string QuantityLabel =>
        string.IsNullOrWhiteSpace(Nomenclature?.UnitOfMeasure)
            ? "Количество"
            : $"Количество ({Nomenclature.UnitOfMeasure})";

    partial void OnNomenclatureChanged(LocalNomenclature? value) =>
        OnPropertyChanged(nameof(QuantityLabel));

    public string AvailableQuantityDisplay =>
        $"Доступно к выдаче: {AvailableQuantity.ToString("0.###", CultureInfo.CurrentCulture)}";

    public double QuantityStepperMaximum =>
        Math.Max(0.001, Math.Max(AvailableQuantity, QuantityStepperValue));

    partial void OnAvailableQuantityChanged(double value)
    {
        OnPropertyChanged(nameof(AvailableQuantityDisplay));
        OnPropertyChanged(nameof(QuantityStepperMaximum));
    }

    partial void OnQuantityTextChanged(string value)
    {
        var normalized = value.Trim().Replace(',', '.');
        if (double.TryParse(
                normalized,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var quantity) &&
            double.IsFinite(quantity) &&
            quantity >= 0)
        {
            QuantityStepperValue = quantity;
        }
    }

    partial void OnQuantityStepperValueChanged(double value)
    {
        if (!double.IsFinite(value))
        {
            return;
        }

        var normalized = Math.Max(0, value);
        var text = normalized.ToString("0.###", CultureInfo.CurrentCulture);
        if (!string.Equals(QuantityText, text, StringComparison.Ordinal))
        {
            QuantityText = text;
        }

        OnPropertyChanged(nameof(QuantityStepperMaximum));
    }

    public async Task InitializeForCreateAsync(int nomenclatureId, LocalWarehouse sourceWarehouse)
    {
        ArgumentNullException.ThrowIfNull(sourceWarehouse);
        if (nomenclatureId <= 0 || sourceWarehouse.Id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nomenclatureId));
        }

        _editingIssueId = null;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(SaveButtonText));

        Nomenclature = await _localDatabase.FindNomenclatureAsync(nomenclatureId)
            ?? throw new InvalidOperationException("Номенклатура не найдена в локальной базе.");

        await LoadReferenceOptionsAsync(sourceWarehouse.Id);
        SourceWarehouse = sourceWarehouse;

        var preferredDestinationId = Preferences.Default.Get(PreferredDestinationWarehouseKey, 0);
        SelectedDestinationWarehouse = preferredDestinationId > 0
            ? DestinationWarehouses.FirstOrDefault(item => item.Id == preferredDestinationId)
            : null;

        SelectedEquipment = null;
        SelectedDriver = null;
        QuantityText = "1";
        StatusMessage = string.Empty;

        await RefreshAvailableQuantityAsync();
        if (AvailableQuantity < 1)
        {
            QuantityText = AvailableQuantity.ToString("0.###", CultureInfo.CurrentCulture);
        }
    }

    public async Task InitializeForEditAsync(int issueId)
    {
        var issue = await _localDatabase.GetPendingIssueAsync(issueId)
            ?? throw new InvalidOperationException("Выдача не найдена в локальной базе.");

        _editingIssueId = issue.Id;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(SaveButtonText));

        Nomenclature = await _localDatabase.FindNomenclatureAsync(issue.NomenclatureId)
            ?? new LocalNomenclature
            {
                Id = issue.NomenclatureId,
                Name = issue.NomenclatureName,
                Code = issue.NomenclatureCode,
                Article = issue.NomenclatureArticle,
                UnitOfMeasure = issue.UnitOfMeasure
            };

        await LoadReferenceOptionsAsync(issue.SourceWarehouseId);

        SourceWarehouse = new LocalWarehouse
        {
            Id = issue.SourceWarehouseId,
            Name = issue.SourceWarehouseName
        };

        SelectedDestinationWarehouse =
            DestinationWarehouses.FirstOrDefault(item => item.Id == issue.DestinationWarehouseId);

        if (SelectedDestinationWarehouse is null)
        {
            var savedDestination = new LocalWarehouse
            {
                Id = issue.DestinationWarehouseId,
                Name = issue.DestinationWarehouseName
            };
            DestinationWarehouses.Add(savedDestination);
            SelectedDestinationWarehouse = savedDestination;
        }

        SelectedEquipment = issue.EquipmentId is int equipmentId
            ? EquipmentOptions.FirstOrDefault(item => item.Id == equipmentId)
            : null;

        if (issue.EquipmentId is int savedEquipmentId && SelectedEquipment is null)
        {
            var savedEquipment = new LocalEquipment
            {
                Id = savedEquipmentId,
                Name = issue.EquipmentName
            };
            EquipmentOptions.Add(savedEquipment);
            SelectedEquipment = savedEquipment;
        }

        SelectedDriver = issue.DriverId is int driverId
            ? DriverOptions.FirstOrDefault(item => item.Id == driverId)
            : null;

        if (issue.DriverId is int savedDriverId && SelectedDriver is null)
        {
            var savedDriver = new LocalDriver
            {
                Id = savedDriverId,
                FullName = issue.DriverName
            };
            DriverOptions.Add(savedDriver);
            SelectedDriver = savedDriver;
        }

        QuantityText = issue.Quantity.ToString("0.###", CultureInfo.CurrentCulture);
        StatusMessage = string.Empty;

        await RefreshAvailableQuantityAsync();
    }

    public async Task<bool> SaveAsync()
    {
        if (Nomenclature is null || SourceWarehouse is null)
        {
            StatusMessage = "Не удалось определить номенклатуру или склад списания.";
            return false;
        }

        if (SelectedDestinationWarehouse is null)
        {
            StatusMessage = "Выберите склад назначения.";
            return false;
        }

        var normalizedQuantity = QuantityText.Trim().Replace(',', '.');
        if (!decimal.TryParse(
                normalizedQuantity,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var quantity) ||
            quantity <= 0)
        {
            StatusMessage = "Укажите корректное количество больше нуля.";
            return false;
        }

        if (decimal.Round(quantity, 3) != quantity)
        {
            StatusMessage = "Количество можно указать максимум с тремя знаками после запятой.";
            return false;
        }

        var issue = new LocalIssue
        {
            Id = _editingIssueId ?? 0,
            NomenclatureId = Nomenclature.Id,
            NomenclatureName = Nomenclature.Name,
            NomenclatureCode = Nomenclature.Code,
            NomenclatureArticle = Nomenclature.Article,
            UnitOfMeasure = Nomenclature.UnitOfMeasure,
            Quantity = (double)quantity,
            SourceWarehouseId = SourceWarehouse.Id,
            SourceWarehouseName = SourceWarehouse.Name,
            DestinationWarehouseId = SelectedDestinationWarehouse.Id,
            DestinationWarehouseName = SelectedDestinationWarehouse.Name,
            EquipmentId = SelectedEquipment?.Id,
            EquipmentName = SelectedEquipment?.DisplayName ?? string.Empty,
            DriverId = SelectedDriver?.Id,
            DriverName = SelectedDriver?.FullName ?? string.Empty
        };

        try
        {
            await _localDatabase.SavePendingIssueAsync(issue);
            Preferences.Default.Set(PreferredDestinationWarehouseKey, SelectedDestinationWarehouse.Id);
            StatusMessage = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
            await RefreshAvailableQuantityAsync();
            return false;
        }
    }

    private async Task LoadReferenceOptionsAsync(int sourceWarehouseId)
    {
        var warehouses = await _localDatabase.GetWarehousesAsync();

        DestinationWarehouses.Clear();
        foreach (var warehouse in warehouses.Where(item => item.Id != sourceWarehouseId))
        {
            DestinationWarehouses.Add(warehouse);
        }

        EquipmentOptions.Clear();
        foreach (var equipment in await _localDatabase.GetEquipmentAsync())
        {
            EquipmentOptions.Add(equipment);
        }

        DriverOptions.Clear();
        foreach (var driver in await _localDatabase.GetDriversAsync())
        {
            DriverOptions.Add(driver);
        }
    }

    private async Task RefreshAvailableQuantityAsync()
    {
        if (Nomenclature is null || SourceWarehouse is null)
        {
            AvailableQuantity = 0;
            return;
        }

        AvailableQuantity = await _localDatabase.GetAvailableQuantityForIssueAsync(
            SourceWarehouse.Id,
            Nomenclature.Id,
            _editingIssueId);
    }
}
