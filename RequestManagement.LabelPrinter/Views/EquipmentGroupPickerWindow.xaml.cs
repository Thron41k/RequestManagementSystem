using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class EquipmentGroupPickerWindow : Window
{
    private readonly EquipmentGroupPickerViewModel _viewModel;
    private readonly EquipmentGroup? _initialSelection;

    public EquipmentGroupPickerWindow(
        GrpcEquipmentGroupService equipmentGroupService,
        EquipmentGroup? selectedEquipmentGroup)
    {
        InitializeComponent();
        _initialSelection = selectedEquipmentGroup;
        _viewModel = new EquipmentGroupPickerViewModel(equipmentGroupService, this);
        DataContext = _viewModel;
        _viewModel.CloseWindowRequested += ViewModel_CloseWindowRequested;
        Loaded += Window_Loaded;
        Closed += Window_Closed;
    }

    public EquipmentGroup? SelectedEquipmentGroup => _viewModel.SelectedEquipmentGroup;

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= Window_Loaded;
        await _viewModel.LoadAsync(_initialSelection);
    }

    private void ViewModel_CloseWindowRequested(object? sender, EventArgs e)
    {
        if (_viewModel.SelectedEquipmentGroup is not null) DialogResult = true;
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _viewModel.CloseWindowRequested -= ViewModel_CloseWindowRequested;
        Closed -= Window_Closed;
    }
}