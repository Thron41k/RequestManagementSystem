using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class EquipmentGroupPickerViewModel : ObservableObject
{
    private readonly GrpcEquipmentGroupService _service;
    private readonly Window _owner;
    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

    [ObservableProperty] private EquipmentGroup? _selectedEquipmentGroup;
    [ObservableProperty] private string _newEquipmentGroupName = string.Empty;
    [ObservableProperty] private string _filterText = string.Empty;
    [ObservableProperty] private ObservableCollection<EquipmentGroup> _equipmentGroupList = [];
    [ObservableProperty] private CollectionViewSource _equipmentGroupViewSource = new();

    public event EventHandler? CloseWindowRequested;

    public EquipmentGroupPickerViewModel(GrpcEquipmentGroupService service, Window owner)
    {
        _service = service;
        _owner = owner;
        EquipmentGroupViewSource = new CollectionViewSource { Source = EquipmentGroupList };
        _filterTimer.Tick += FilterTimer_Tick;
    }

    partial void OnSelectedEquipmentGroupChanged(EquipmentGroup? value) =>
        NewEquipmentGroupName = value?.Name ?? string.Empty;

    partial void OnFilterTextChanged(string value)
    {
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    public async Task LoadAsync(EquipmentGroup? selected)
    {
        try { await ReloadAsync(selected?.Id > 0 ? selected.Id : null); }
        catch (Exception exception) { ShowError("Не удалось загрузить группы техники.", exception); }
    }

    private async void FilterTimer_Tick(object? sender, EventArgs e)
    {
        _filterTimer.Stop();
        try { await ReloadAsync(SelectedEquipmentGroup?.Id); }
        catch (Exception exception) { ShowError("Не удалось выполнить поиск групп техники.", exception); }
    }

    private async Task ReloadAsync(int? selectedId)
    {
        var items = await _service.GetAllAsync(FilterText.Trim().ToLowerInvariant());
        EquipmentGroupList = new ObservableCollection<EquipmentGroup>(items);
        EquipmentGroupViewSource = new CollectionViewSource { Source = EquipmentGroupList };
        SelectedEquipmentGroup = selectedId.HasValue
            ? EquipmentGroupList.FirstOrDefault(item => item.Id == selectedId.Value)
            : null;
    }

    [RelayCommand]
    private async Task AddEquipmentGroup()
    {
        if (string.IsNullOrWhiteSpace(NewEquipmentGroupName))
        {
            ShowValidationError();
            return;
        }

        try
        {
            var id = await _service.CreateAsync(new EquipmentGroup { Name = NewEquipmentGroupName.Trim() });
            await ReloadAsync(id);
        }
        catch (Exception exception) { ShowError("Не удалось добавить группу техники.", exception); }
    }

    [RelayCommand]
    private async Task UpdateEquipmentGroup()
    {
        if (SelectedEquipmentGroup is null || string.IsNullOrWhiteSpace(NewEquipmentGroupName))
        {
            ShowValidationError();
            return;
        }

        try
        {
            var id = SelectedEquipmentGroup.Id;
            if (!await _service.UpdateAsync(new EquipmentGroup { Id = id, Name = NewEquipmentGroupName.Trim() }))
            {
                MessageBox.Show(_owner, "Сервер не подтвердил сохранение группы техники.",
                    "Группы техники", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            await ReloadAsync(id);
        }
        catch (Exception exception) { ShowError("Не удалось сохранить группу техники.", exception); }
    }

    [RelayCommand]
    private async Task DeleteEquipmentGroup()
    {
        if (SelectedEquipmentGroup is null) return;

        try
        {
            if (!await _service.DeleteAsync(SelectedEquipmentGroup.Id))
            {
                MessageBox.Show(_owner, "Сервер не подтвердил удаление группы техники.",
                    "Группы техники", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            await ReloadAsync(null);
        }
        catch (Exception exception) { ShowError("Не удалось удалить группу техники.", exception); }
    }

    [RelayCommand]
    private void SelectAndClose()
    {
        if (SelectedEquipmentGroup is not null) CloseWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand] private void ClearEquipmentGroupName() => NewEquipmentGroupName = string.Empty;
    [RelayCommand] private void ClearFilterText() => FilterText = string.Empty;

    private void ShowValidationError() =>
        MessageBox.Show(_owner, "Укажите наименование группы техники.",
            "Группы техники", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void ShowError(string message, Exception exception) =>
        MessageBox.Show(_owner, $"{message}{Environment.NewLine}{exception.Message}",
            "Группы техники", MessageBoxButton.OK, MessageBoxImage.Error);
}