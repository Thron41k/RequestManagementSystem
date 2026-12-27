using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.Common.Utilities;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.Views;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class DriverPickerViewModel : ObservableObject
{
    private const int FilterDelayMilliseconds = 350;

    private readonly GrpcDriverService _driverService;
    private readonly Window _owner;
    private CancellationTokenSource? _filterCancellation;

    [ObservableProperty]
    private Driver? _selectedDriver;

    [ObservableProperty]
    private string _newDriverFullName = string.Empty;

    [ObservableProperty]
    private string _newDriverPosition = string.Empty;

    [ObservableProperty]
    private string _newDriverCode = string.Empty;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<Driver> _driverList = [];

    public event EventHandler? CloseWindowRequested;

    public DriverPickerViewModel(GrpcDriverService driverService, Window owner)
    {
        _driverService = driverService;
        _owner = owner;
    }

    public async Task LoadAsync(Driver? selectedDriver)
    {
        try
        {
            await LoadDriversAsync(string.Empty, selectedDriver?.Id > 0 ? selectedDriver.Id : null);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось загрузить список сотрудников.", exception);
        }
    }

    partial void OnSelectedDriverChanged(Driver? value)
    {
        NewDriverFullName = value?.FullName ?? string.Empty;
        NewDriverPosition = value?.Position ?? string.Empty;
        NewDriverCode = value?.Code ?? string.Empty;
    }

    partial void OnFilterTextChanged(string value)
    {
        _ = ApplyFilterAsync(value);
    }

    [RelayCommand]
    private void SelectAndClose()
    {
        if (SelectedDriver is null)
        {
            return;
        }

        CloseWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ClearFilterText() => FilterText = string.Empty;

    [RelayCommand]
    private void ClearDriverFullName() => NewDriverFullName = string.Empty;

    [RelayCommand]
    private void ClearDriverPosition() => NewDriverPosition = string.Empty;

    [RelayCommand]
    private void ClearDriverCode() => NewDriverCode = string.Empty;

    [RelayCommand]
    private async Task AddDriver()
    {
        if (!ValidateDriver())
        {
            return;
        }

        try
        {
            var driver = CreateDriver();
            var id = await _driverService.CreateAsync(driver);
            await ReloadAsync(id);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось добавить сотрудника.", exception);
        }
    }

    [RelayCommand]
    private async Task UpdateDriver()
    {
        if (SelectedDriver is null || !ValidateDriver())
        {
            return;
        }

        try
        {
            var driver = CreateDriver(SelectedDriver.Id);
            var updated = await _driverService.UpdateAsync(driver);
            if (!updated)
            {
                MessageBox.Show(_owner, "Сервер не подтвердил сохранение сотрудника.",
                    "Сотрудники", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await ReloadAsync(driver.Id);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось сохранить сотрудника.", exception);
        }
    }

    [RelayCommand]
    private async Task DeleteDriver()
    {
        if (SelectedDriver is null)
        {
            return;
        }

        try
        {
            var deleted = await _driverService.DeleteAsync(SelectedDriver.Id);
            if (!deleted)
            {
                MessageBox.Show(_owner, "Сервер не подтвердил удаление сотрудника.",
                    "Сотрудники", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await ReloadAsync(null);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось удалить сотрудника.", exception);
        }
    }

    private async Task ApplyFilterAsync(string filter)
    {
        var cancellation = new CancellationTokenSource();
        var previous = _filterCancellation;
        _filterCancellation = cancellation;
        previous?.Cancel();

        try
        {
            await Task.Delay(FilterDelayMilliseconds, cancellation.Token);
            var selectedId = SelectedDriver?.Id;
            await LoadDriversAsync(filter, selectedId, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // A newer filter value superseded this request.
        }
        catch (Exception exception)
        {
            if (!cancellation.IsCancellationRequested)
            {
                ShowError("Не удалось выполнить поиск сотрудников.", exception);
            }
        }
        finally
        {
            if (ReferenceEquals(_filterCancellation, cancellation))
            {
                _filterCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private async Task ReloadAsync(int? selectedId)
    {
        _filterCancellation?.Cancel();
        await LoadDriversAsync(FilterText, selectedId);
    }

    private async Task LoadDriversAsync(
        string? filter,
        int? selectedId,
        CancellationToken cancellationToken = default)
    {
        var normalizedFilter = filter?.Trim().ToLowerInvariant() ?? string.Empty;
        var drivers = await _driverService.GetAllAsync(normalizedFilter, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        DriverList = new ObservableCollection<Driver>(drivers);
        SelectedDriver = selectedId.HasValue
            ? DriverList.FirstOrDefault(driver => driver.Id == selectedId.Value)
            : null;
    }

    private Driver CreateDriver(int id = 0)
    {
        var fullName = NewDriverFullName.Trim();

        return new Driver
        {
            Id = id,
            FullName = fullName,
            ShortName = NameFormatter.FormatToShortName(fullName),
            Position = NewDriverPosition.Trim(),
            Code = NewDriverCode.Trim()
        };
    }

    private bool ValidateDriver()
    {
        if (!string.IsNullOrWhiteSpace(NewDriverFullName) &&
            !string.IsNullOrWhiteSpace(NewDriverCode))
        {
            return true;
        }

        MessageBox.Show(_owner, "Заполните Ф.И.О. и код сотрудника.",
            "Сотрудники", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private void ShowError(string message, Exception exception) =>
        MessageBox.Show(_owner, $"{message}{Environment.NewLine}{exception.Message}",
            "Сотрудники", MessageBoxButton.OK, MessageBoxImage.Error);
}