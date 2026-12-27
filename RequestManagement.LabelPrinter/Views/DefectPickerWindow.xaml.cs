using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class DefectPickerWindow : Window
{
    private readonly DefectPickerViewModel _viewModel;
    private readonly Defect? _initialSelection;

    public DefectPickerWindow(
        GrpcDefectService defectService,
        GrpcDefectGroupService defectGroupService,
        Defect? selectedDefect)
    {
        InitializeComponent();
        _initialSelection = selectedDefect;
        _viewModel = new DefectPickerViewModel(defectService, defectGroupService, this);
        DataContext = _viewModel;
        _viewModel.CloseWindowRequested += ViewModel_CloseWindowRequested;
        Loaded += Window_Loaded;
        Closed += Window_Closed;
    }

    public Defect? SelectedDefect => _viewModel.SelectedDefect;

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= Window_Loaded;
        await _viewModel.LoadAsync(_initialSelection);
    }

    private void ViewModel_CloseWindowRequested(object? sender, EventArgs e)
    {
        if (_viewModel.SelectedDefect is not null) DialogResult = true;
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _viewModel.CloseWindowRequested -= ViewModel_CloseWindowRequested;
        Closed -= Window_Closed;
    }
}