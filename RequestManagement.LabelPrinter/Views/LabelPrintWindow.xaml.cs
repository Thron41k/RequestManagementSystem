using System.Windows;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class LabelPrintWindow : Window
{
    private readonly IncomingPrintViewModel _viewModel;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcDriverService _driverService;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcEquipmentGroupService _equipmentGroupService;
    private bool _isInitialized;

    public LabelPrintWindow(
        IncomingPrintViewModel viewModel,
        GrpcWarehouseService warehouseService,
        GrpcDriverService driverService,
        GrpcEquipmentService equipmentService,
        GrpcEquipmentGroupService equipmentGroupService)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _warehouseService = warehouseService;
        _driverService = driverService;
        _equipmentService = equipmentService;
        _equipmentGroupService = equipmentGroupService;
        DataContext = viewModel;
        Loaded += Window_Loaded;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync();
        _isInitialized = true;
    }

    private void FilterDate_SelectedDateChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_isInitialized)
        {
            _viewModel.LoadCommand.Execute(null);
        }
    }

    private async void WarehouseTextBox_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        var picker = new WarehousePickerWindow(_warehouseService, _driverService) { Owner = this };
        picker.Initialize(_viewModel.SelectedWarehouse);

        if (picker.ShowDialog() == true && picker.SelectedWarehouse is not null)
        {
            _viewModel.SetSelectedWarehouse(picker.SelectedWarehouse);
        }

        e.Handled = true;
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase)
            {
                return true;
            }

            DependencyObject? parent = null;
            try
            {
                parent = VisualTreeHelper.GetParent(source);
            }
            catch (InvalidOperationException)
            {
                // Some template content is not part of the visual tree.
            }

            source = parent ?? LogicalTreeHelper.GetParent(source);
        }

        return false;
    }

    private void IncomingDocuments_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var items = _viewModel.CreateQueueItemsForDocument();
        ShowSelectionDialog(items);
    }

    private void IncomingItems_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var items = _viewModel.CreateQueueItemsForSelectedItem();
        ShowSelectionDialog(items);
    }

    private void ShowSelectionDialog(IReadOnlyList<LabelQueueItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        var dialog = new LabelSelectionWindow(
            items,
            _viewModel.Equipment,
            _equipmentService,
            _equipmentGroupService)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            _viewModel.AddToQueue(items);
        }
    }

    private void OpenQueueWindow_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.LabelQueue.Count == 0)
        {
            MessageBox.Show(this, "Сначала добавьте поступления в список этикеток двойным щелчком.",
                "Печать этикеток", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var printService = ((App)Application.Current).Services
            .GetRequiredService<RequestManagement.LabelPrinter.Services.ILabelPrintService>();
        var window = new LabelQueueWindow(_viewModel.LabelQueue, printService)
        {
            Owner = this
        };
        window.ShowDialog();
    }
}