using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class CommissionsPickerWindow : Window
{
    private readonly CommissionsPickerViewModel _viewModel;
    private readonly Commissions? _initialSelection;

    public CommissionsPickerWindow(
        GrpcCommissionsService commissionsService,
        GrpcDriverService driverService,
        Commissions? selectedCommissions)
    {
        InitializeComponent();

        _initialSelection = selectedCommissions;
        _viewModel = new CommissionsPickerViewModel(commissionsService, driverService, this);
        DataContext = _viewModel;

        _viewModel.CloseRequested += ViewModel_CloseRequested;
        Loaded += Window_Loaded;
        Closed += Window_Closed;
    }

    public Commissions? SelectedCommissions => _viewModel.SelectedCommissions;

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= Window_Loaded;
        await _viewModel.LoadAsync(_initialSelection);
    }

    private void ViewModel_CloseRequested(object? sender, EventArgs e)
    {
        if (_viewModel.SelectedCommissions is not null)
        {
            DialogResult = true;
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _viewModel.CloseRequested -= ViewModel_CloseRequested;
        Closed -= Window_Closed;
    }
}