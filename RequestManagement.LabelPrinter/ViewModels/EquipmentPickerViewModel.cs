using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.Views;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class EquipmentPickerViewModel : ObservableObject
{
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcEquipmentGroupService _equipmentGroupService;
    private readonly Window _owner;
    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

    [ObservableProperty] private Equipment? _selectedEquipment;
    [ObservableProperty] private EquipmentGroup? _selectedEquipmentGroup;
    [ObservableProperty] private string _newEquipmentLicensePlate = string.Empty;
    [ObservableProperty] private string _newEquipmentName = string.Empty;
    [ObservableProperty] private string _newEquipmentShortName = string.Empty;
    [ObservableProperty] private string _newEquipmentCode = string.Empty;
    [ObservableProperty] private string _filterText = string.Empty;
    [ObservableProperty] private ObservableCollection<Equipment> _equipmentList = [];
    [ObservableProperty] private CollectionViewSource _equipmentViewSource = new();

    public event EventHandler? CloseWindowRequested;

    public EquipmentPickerViewModel(
        GrpcEquipmentService equipmentService,
        GrpcEquipmentGroupService equipmentGroupService,
        Window owner)
    {
        _equipmentService = equipmentService;
        _equipmentGroupService = equipmentGroupService;
        _owner = owner;
        EquipmentViewSource = new CollectionViewSource { Source = EquipmentList };
        _filterTimer.Tick += FilterTimer_Tick;
    }

    partial void OnSelectedEquipmentChanged(Equipment? value)
    {
        NewEquipmentName = value?.Name ?? string.Empty;
        NewEquipmentShortName = value?.ShortName ?? string.Empty;
        NewEquipmentLicensePlate = value?.StateNumber ?? string.Empty;
        NewEquipmentCode = value?.Code ?? string.Empty;
        SelectedEquipmentGroup = value?.EquipmentGroup;
    }

    partial void OnFilterTextChanged(string value)
    {
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    public async Task LoadAsync(Equipment? selectedEquipment)
    {
        try
        {
            await ReloadAsync(selectedEquipment?.Id > 0 ? selectedEquipment.Id : null);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось загрузить список техники.", exception);
        }
    }

    private async void FilterTimer_Tick(object? sender, EventArgs e)
    {
        _filterTimer.Stop();
        try { await ReloadAsync(SelectedEquipment?.Id); }
        catch (Exception exception) { ShowError("Не удалось выполнить поиск техники.", exception); }
    }

    private async Task ReloadAsync(int? selectedId)
    {
        var items = await _equipmentService.GetAllAsync(FilterText.Trim().ToLowerInvariant());
        EquipmentList = new ObservableCollection<Equipment>(items);
        EquipmentViewSource = new CollectionViewSource { Source = EquipmentList };
        SelectedEquipment = selectedId.HasValue
            ? EquipmentList.FirstOrDefault(item => item.Id == selectedId.Value)
            : null;
    }

    [RelayCommand]
    private async Task AddEquipment()
    {
        if (!ValidateEquipment()) return;
        try
        {
            var id = await _equipmentService.CreateAsync(CreateEquipment());
            await ReloadAsync(id);
        }
        catch (Exception exception) { ShowError("Не удалось добавить технику.", exception); }
    }

    [RelayCommand]
    private async Task UpdateEquipment()
    {
        if (SelectedEquipment is null || !ValidateEquipment()) return;
        try
        {
            var id = SelectedEquipment.Id;
            if (!await _equipmentService.UpdateAsync(CreateEquipment(id)))
            {
                MessageBox.Show(_owner, "Сервер не подтвердил сохранение техники.",
                    "Транспорт и ДСТ", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            await ReloadAsync(id);
        }
        catch (Exception exception) { ShowError("Не удалось сохранить технику.", exception); }
    }

    [RelayCommand]
    private async Task DeleteEquipment()
    {
        if (SelectedEquipment is null) return;
        try
        {
            if (!await _equipmentService.DeleteAsync(SelectedEquipment.Id))
            {
                MessageBox.Show(_owner, "Сервер не подтвердил удаление техники.",
                    "Транспорт и ДСТ", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            await ReloadAsync(null);
        }
        catch (Exception exception) { ShowError("Не удалось удалить технику.", exception); }
    }

    [RelayCommand]
    private void SelectAndClose()
    {
        if (SelectedEquipment is not null) CloseWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void UpdateSelectedItem() => OnSelectedEquipmentChanged(SelectedEquipment);

    [RelayCommand] private void ClearEquipmentName() => NewEquipmentName = string.Empty;
    [RelayCommand] private void ClearEquipmentShortName() => NewEquipmentShortName = string.Empty;
    [RelayCommand] private void ClearEquipmentLicensePlate() => NewEquipmentLicensePlate = string.Empty;
    [RelayCommand] private void ClearEquipmentCode() => NewEquipmentCode = string.Empty;
    [RelayCommand] private void ClearFilterText() => FilterText = string.Empty;

    [RelayCommand]
    private void ClearSelectedEquipmentGroup() => SelectedEquipmentGroup = new EquipmentGroup { Id = 1 };

    [RelayCommand]
    private void SelectEquipmentGroup()
    {
        var picker = new EquipmentGroupPickerWindow(_equipmentGroupService, SelectedEquipmentGroup) { Owner = _owner };
        if (picker.ShowDialog() == true && picker.SelectedEquipmentGroup is not null)
            SelectedEquipmentGroup = picker.SelectedEquipmentGroup;
    }

    private Equipment CreateEquipment(int id = 0) => new()
    {
        Id = id,
        Name = NewEquipmentName.Trim(),
        StateNumber = NewEquipmentLicensePlate.Trim(),
        Code = NewEquipmentCode.Trim(),
        ShortName = NewEquipmentShortName.Trim(),
        EquipmentGroupId = SelectedEquipmentGroup?.Id ?? 1,
        EquipmentGroup = SelectedEquipmentGroup
    };

    private bool ValidateEquipment()
    {
        if (!string.IsNullOrWhiteSpace(NewEquipmentName) &&
            !string.IsNullOrWhiteSpace(NewEquipmentShortName) &&
            !string.IsNullOrWhiteSpace(NewEquipmentCode)) return true;

        MessageBox.Show(_owner, "Заполните наименование, короткое наименование и код техники.",
            "Транспорт и ДСТ", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private void ShowError(string message, Exception exception) =>
        MessageBox.Show(_owner, $"{message}{Environment.NewLine}{exception.Message}",
            "Транспорт и ДСТ", MessageBoxButton.OK, MessageBoxImage.Error);
}