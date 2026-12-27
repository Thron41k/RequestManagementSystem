using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class EquipmentPickerWindow : Window
{
    private readonly EquipmentPickerViewModel _viewModel;
    private readonly Equipment? _initialSelection;

    public EquipmentPickerWindow(
        GrpcEquipmentService equipmentService,
        GrpcEquipmentGroupService equipmentGroupService,
        Equipment? selectedEquipment)
    {
        InitializeComponent();
        _initialSelection = selectedEquipment;
        _viewModel = new EquipmentPickerViewModel(equipmentService, equipmentGroupService, this);
        DataContext = _viewModel;
        _viewModel.CloseWindowRequested += ViewModel_CloseWindowRequested;
        Loaded += Window_Loaded;
        Closed += Window_Closed;
    }

    public Equipment? SelectedEquipment => _viewModel.SelectedEquipment;

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= Window_Loaded;
        await _viewModel.LoadAsync(_initialSelection);
    }

    private void ViewModel_CloseWindowRequested(object? sender, EventArgs e)
    {
        if (_viewModel.SelectedEquipment is not null) DialogResult = true;
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _viewModel.CloseWindowRequested -= ViewModel_CloseWindowRequested;
        Closed -= Window_Closed;
    }
}