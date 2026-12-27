using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class LabelSelectionWindow : Window
{
    private readonly LabelSelectionViewModel _viewModel;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcEquipmentGroupService _equipmentGroupService;

    public LabelSelectionWindow(
        IEnumerable<LabelQueueItem> items,
        IEnumerable<Equipment> equipment,
        GrpcEquipmentService equipmentService,
        GrpcEquipmentGroupService equipmentGroupService)
    {
        InitializeComponent();
        _viewModel = new LabelSelectionViewModel(items, equipment);
        _equipmentService = equipmentService;
        _equipmentGroupService = equipmentGroupService;
        DataContext = _viewModel;
        _viewModel.EquipmentSelectionRequested += OnEquipmentSelectionRequested;
    }

    private void OnEquipmentSelectionRequested(LabelQueueItem item)
    {
        var picker = new EquipmentPickerWindow(
            _equipmentService,
            _equipmentGroupService,
            item.SelectedEquipment)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true && picker.SelectedEquipment is not null)
        {
            item.SelectedEquipment = picker.SelectedEquipment;
        }
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.EquipmentSelectionRequested -= OnEquipmentSelectionRequested;
        base.OnClosed(e);
    }
}