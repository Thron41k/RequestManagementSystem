using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.Views;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class CommissionsPickerViewModel : ObservableObject
{
    private readonly GrpcCommissionsService _commissionsService;
    private readonly GrpcDriverService _driverService;
    private readonly Window _owner;
    private IReadOnlyList<Driver>? _drivers;

    [ObservableProperty]
    private ObservableCollection<Commissions> _commissionsList = [];

    [ObservableProperty]
    private Commissions? _selectedCommissions;

    [ObservableProperty]
    private string _commissionsName = string.Empty;

    [ObservableProperty]
    private string _branchName = string.Empty;

    [ObservableProperty]
    private Driver? _selectedApproveForAct;

    [ObservableProperty]
    private Driver? _selectedApproveForDefectAndLimit;

    [ObservableProperty]
    private Driver? _selectedChairman;

    [ObservableProperty]
    private Driver? _selectedMember1;

    [ObservableProperty]
    private Driver? _selectedMember2;

    [ObservableProperty]
    private Driver? _selectedMember3;

    [ObservableProperty]
    private Driver? _selectedMember4;

    public CollectionViewSource CommissionsViewSource { get; } = new();

    public event EventHandler? CloseRequested;

    public CommissionsPickerViewModel(
        GrpcCommissionsService commissionsService,
        GrpcDriverService driverService,
        Window owner)
    {
        _commissionsService = commissionsService;
        _driverService = driverService;
        _owner = owner;
    }

    public async Task LoadAsync(Commissions? selectedCommissions)
    {
        try
        {
            await ReloadAsync(selectedCommissions?.Id);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось загрузить список комиссий.", exception);
        }
    }

    partial void OnSelectedCommissionsChanged(Commissions? value)
    {
        CommissionsName = value?.Name ?? string.Empty;
        BranchName = value?.BranchName ?? string.Empty;
        SelectedApproveForAct = value?.ApproveForAct;
        SelectedApproveForDefectAndLimit = value?.ApproveForDefectAndLimit;
        SelectedChairman = value?.Chairman;
        SelectedMember1 = value?.Member1;
        SelectedMember2 = value?.Member2;
        SelectedMember3 = value?.Member3;
        SelectedMember4 = value?.Member4;
    }

    [RelayCommand]
    private void DoubleClick()
    {
        if (SelectedCommissions is not null)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void ClearNameText() => CommissionsName = string.Empty;

    [RelayCommand]
    private void ClearBranchNameText() => BranchName = string.Empty;

    [RelayCommand]
    private void ClearSelectedApproveForAct() => SelectedApproveForAct = null;

    [RelayCommand]
    private void ClearSelectedApproveForDefectAndLimit() => SelectedApproveForDefectAndLimit = null;

    [RelayCommand]
    private void ClearSelectedChairman() => SelectedChairman = null;

    [RelayCommand]
    private void ClearSelectedMember1() => SelectedMember1 = null;

    [RelayCommand]
    private void ClearSelectedMember2() => SelectedMember2 = null;

    [RelayCommand]
    private void ClearSelectedMember3() => SelectedMember3 = null;

    [RelayCommand]
    private void ClearSelectedMember4() => SelectedMember4 = null;

    [RelayCommand]
    private async Task SelectApproveForAct()
    {
        SelectedApproveForAct = await SelectDriverAsync(SelectedApproveForAct);
    }

    [RelayCommand]
    private async Task SelectApproveForDefectAndLimit()
    {
        SelectedApproveForDefectAndLimit = await SelectDriverAsync(SelectedApproveForDefectAndLimit);
    }

    [RelayCommand]
    private async Task SelectChairman()
    {
        SelectedChairman = await SelectDriverAsync(SelectedChairman);
    }

    [RelayCommand]
    private async Task SelectMember1()
    {
        SelectedMember1 = await SelectDriverAsync(SelectedMember1);
    }

    [RelayCommand]
    private async Task SelectMember2()
    {
        SelectedMember2 = await SelectDriverAsync(SelectedMember2);
    }

    [RelayCommand]
    private async Task SelectMember3()
    {
        SelectedMember3 = await SelectDriverAsync(SelectedMember3);
    }

    [RelayCommand]
    private async Task SelectMember4()
    {
        SelectedMember4 = await SelectDriverAsync(SelectedMember4);
    }

    [RelayCommand]
    private async Task AddCommissions()
    {
        if (!ValidateCommission())
        {
            return;
        }

        try
        {
            var id = await _commissionsService.CreateCommissionsAsync(CreateCommission());
            await ReloadAsync(id);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось добавить комиссию.", exception);
        }
    }

    [RelayCommand]
    private async Task SaveCommissions()
    {
        if (SelectedCommissions is null || !ValidateCommission())
        {
            return;
        }

        try
        {
            var updated = await _commissionsService.UpdateCommissionsAsync(
                CreateCommission(SelectedCommissions.Id));

            if (!updated)
            {
                MessageBox.Show(_owner, "Сервер не подтвердил сохранение комиссии.",
                    "Комиссия", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await ReloadAsync(SelectedCommissions.Id);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось сохранить комиссию.", exception);
        }
    }

    [RelayCommand]
    private async Task RemoveCommissions()
    {
        if (SelectedCommissions is null)
        {
            return;
        }

        try
        {
            var deleted = await _commissionsService.DeleteCommissionsAsync(SelectedCommissions.Id);
            if (!deleted)
            {
                MessageBox.Show(_owner, "Сервер не подтвердил удаление комиссии.",
                    "Комиссия", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await ReloadAsync(null);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось удалить комиссию.", exception);
        }
    }

    private async Task<Driver?> SelectDriverAsync(Driver? selectedDriver)
    {
        try
        {
            _drivers ??= await _driverService.GetAllAsync();
            var picker = new DriverPickerWindow(_drivers, selectedDriver) { Owner = _owner };
            return picker.ShowDialog() == true ? picker.SelectedDriver : selectedDriver;
        }
        catch (Exception exception)
        {
            ShowError("Не удалось загрузить список сотрудников.", exception);
            return selectedDriver;
        }
    }

    private async Task ReloadAsync(int? selectedId)
    {
        var commissions = await _commissionsService.GetAllAsync();
        CommissionsList = new ObservableCollection<Commissions>(commissions);
        CommissionsViewSource.Source = CommissionsList;
        SelectedCommissions = selectedId.HasValue
            ? CommissionsList.FirstOrDefault(item => item.Id == selectedId.Value)
            : null;
    }

    private Commissions CreateCommission(int id = 0) => new()
    {
        Id = id,
        Name = CommissionsName.Trim(),
        BranchName = BranchName.Trim(),
        ApproveForAct = SelectedApproveForAct,
        ApproveForDefectAndLimit = SelectedApproveForDefectAndLimit,
        Chairman = SelectedChairman,
        Member1 = SelectedMember1,
        Member2 = SelectedMember2,
        Member3 = SelectedMember3,
        Member4 = SelectedMember4
    };

    private bool ValidateCommission()
    {
        if (!string.IsNullOrWhiteSpace(CommissionsName) &&
            !string.IsNullOrWhiteSpace(BranchName))
        {
            return true;
        }

        MessageBox.Show(_owner, "Заполните название комиссии и филиал.",
            "Комиссия", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private void ShowError(string message, Exception exception) =>
        MessageBox.Show(_owner, $"{message}{Environment.NewLine}{exception.Message}",
            "Комиссия", MessageBoxButton.OK, MessageBoxImage.Error);
}