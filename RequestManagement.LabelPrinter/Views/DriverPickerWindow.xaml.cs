using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class DriverPickerWindow : Window
{
    private readonly DriverPickerViewModel _viewModel;
    private readonly Driver? _initialSelection;

    public DriverPickerWindow(GrpcDriverService driverService, Driver? selectedDriver)
    {
        InitializeComponent();

        _initialSelection = selectedDriver;
        _viewModel = new DriverPickerViewModel(driverService, this);
        DataContext = _viewModel;

        _viewModel.CloseWindowRequested += ViewModel_CloseWindowRequested;
        Loaded += Window_Loaded;
        Closed += Window_Closed;
    }

    public Driver? SelectedDriver => _viewModel.SelectedDriver;

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= Window_Loaded;
        await _viewModel.LoadAsync(_initialSelection);
    }

    private void ViewModel_CloseWindowRequested(object? sender, EventArgs e)
    {
        if (_viewModel.SelectedDriver is not null)
        {
            DialogResult = true;
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _viewModel.CloseWindowRequested -= ViewModel_CloseWindowRequested;
        Closed -= Window_Closed;
    }
}