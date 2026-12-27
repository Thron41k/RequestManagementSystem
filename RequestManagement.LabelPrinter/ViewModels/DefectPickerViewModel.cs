using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class DefectPickerViewModel : ObservableObject
{
    private readonly GrpcDefectService _defectService;
    private readonly GrpcDefectGroupService _defectGroupService;
    private readonly Window _owner;
    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

    [ObservableProperty] private ObservableCollection<DefectGroup> _defectGroupList = [];
    [ObservableProperty] private ObservableCollection<DefectListItem> _defectViewItemList = [];
    [ObservableProperty] private CollectionViewSource _defectViewSource = new();
    [ObservableProperty] private DefectListItem? _selectedDefectItem;
    [ObservableProperty] private string _newDefectName = string.Empty;
    [ObservableProperty] private int _selectedDefectGroupIndex = -1;
    [ObservableProperty] private string _filterText = string.Empty;

    public event EventHandler? CloseWindowRequested;

    public Defect? SelectedDefect => SelectedDefectItem is null ? null : new Defect
    {
        Id = SelectedDefectItem.Id,
        Name = SelectedDefectItem.Name,
        DefectGroupId = SelectedDefectItem.DefectGroupId,
        DefectGroup = DefectGroupList.FirstOrDefault(x => x.Id == SelectedDefectItem.DefectGroupId)
            ?? new DefectGroup()
    };

    public DefectPickerViewModel(
        GrpcDefectService defectService,
        GrpcDefectGroupService defectGroupService,
        Window owner)
    {
        _defectService = defectService;
        _defectGroupService = defectGroupService;
        _owner = owner;
        DefectViewSource = new CollectionViewSource { Source = DefectViewItemList };
        _filterTimer.Tick += FilterTimer_Tick;
    }

    partial void OnFilterTextChanged(string value)
    {
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    partial void OnSelectedDefectItemChanged(DefectListItem? value)
    {
        if (value is null)
        {
            NewDefectName = string.Empty;
            SelectedDefectGroupIndex = -1;
            return;
        }

        NewDefectName = value.Name;
        SelectedDefectGroupIndex = DefectGroupList
            .Select((group, index) => new { group, index })
            .Where(item => item.group.Id == value.DefectGroupId)
            .Select(item => item.index)
            .DefaultIfEmpty(-1)
            .First();
    }

    public async Task LoadAsync(Defect? selectedDefect)
    {
        try
        {
            DefectGroupList = new ObservableCollection<DefectGroup>(await _defectGroupService.GetAllAsync());
            await ReloadDefectsAsync(selectedDefect?.Id > 0 ? selectedDefect.Id : null);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось загрузить справочники дефектов.", exception);
        }
    }

    private async void FilterTimer_Tick(object? sender, EventArgs e)
    {
        _filterTimer.Stop();
        try { await ReloadDefectsAsync(SelectedDefectItem?.Id); }
        catch (Exception exception) { ShowError("Не удалось выполнить поиск дефектов.", exception); }
    }

    private async Task ReloadDefectsAsync(int? selectedId)
    {
        var defects = await _defectService.GetAllAsync(FilterText.Trim().ToLowerInvariant());
        var groupNames = DefectGroupList.ToDictionary(group => group.Id, group => group.Name);

        DefectViewItemList = new ObservableCollection<DefectListItem>(
            defects.Select(defect => new DefectListItem(
                defect.Id, defect.Name, defect.DefectGroupId,
                groupNames.GetValueOrDefault(defect.DefectGroupId, string.Empty))));

        DefectViewSource = new CollectionViewSource { Source = DefectViewItemList };
        SelectedDefectItem = selectedId.HasValue
            ? DefectViewItemList.FirstOrDefault(item => item.Id == selectedId.Value)
            : null;
    }

    [RelayCommand]
    private async Task AddDefect()
    {
        if (!ValidateInput()) return;
        try
        {
            var id = await _defectService.CreateAsync(CreateDefect());
            await ReloadDefectsAsync(id);
        }
        catch (Exception exception) { ShowError("Не удалось добавить дефект.", exception); }
    }

    [RelayCommand]
    private async Task UpdateDefect()
    {
        if (SelectedDefectItem is null || !ValidateInput()) return;
        try
        {
            var id = SelectedDefectItem.Id;
            if (!await _defectService.UpdateAsync(CreateDefect(id)))
            {
                MessageBox.Show(_owner, "Сервер не подтвердил сохранение дефекта.",
                    "Дефекты", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            await ReloadDefectsAsync(id);
        }
        catch (Exception exception) { ShowError("Не удалось сохранить дефект.", exception); }
    }

    [RelayCommand]
    private async Task DeleteDefect()
    {
        if (SelectedDefectItem is null) return;
        try
        {
            if (!await _defectService.DeleteAsync(SelectedDefectItem.Id))
            {
                MessageBox.Show(_owner, "Сервер не подтвердил удаление дефекта.",
                    "Дефекты", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            await ReloadDefectsAsync(null);
        }
        catch (Exception exception) { ShowError("Не удалось удалить дефект.", exception); }
    }

    [RelayCommand]
    private void SelectAndClose()
    {
        if (SelectedDefectItem is not null) CloseWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand] private void ClearDefectName() => NewDefectName = string.Empty;
    [RelayCommand] private void ClearFilterText() => FilterText = string.Empty;

    private Defect CreateDefect(int id = 0)
    {
        var group = DefectGroupList[SelectedDefectGroupIndex];
        return new Defect
        {
            Id = id,
            Name = NewDefectName.Trim(),
            DefectGroupId = group.Id,
            DefectGroup = group
        };
    }

    private bool ValidateInput()
    {
        if (!string.IsNullOrWhiteSpace(NewDefectName) &&
            SelectedDefectGroupIndex >= 0 &&
            SelectedDefectGroupIndex < DefectGroupList.Count) return true;

        MessageBox.Show(_owner, "Укажите название дефекта и выберите его группу.",
            "Дефекты", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private void ShowError(string message, Exception exception) =>
        MessageBox.Show(_owner, $"{message}{Environment.NewLine}{exception.Message}",
            "Дефекты", MessageBoxButton.OK, MessageBoxImage.Error);

    public sealed record DefectListItem(int Id, string Name, int DefectGroupId, string DefectGroupName);
}