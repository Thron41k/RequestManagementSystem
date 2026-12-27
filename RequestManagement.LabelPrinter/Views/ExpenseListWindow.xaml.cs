using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class ExpenseListWindow : Window
{
    private readonly ExpenseListViewModel _viewModel;

    public ExpenseListWindow(ExpenseListViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await _viewModel.InitializeAsync();
    }

    private async void SelectWarehouse_Click(object sender, RoutedEventArgs e)
    {
        var picker = new WarehousePickerWindow(
            _viewModel.Warehouses,
            _viewModel.SelectedWarehouse)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true)
        {
            _viewModel.SelectedWarehouse = picker.SelectedWarehouse;
            await _viewModel.ReloadAsync();
        }
    }

    private async void SelectEquipment_Click(object sender, RoutedEventArgs e)
    {
        var picker = new EquipmentPickerWindow(
            _viewModel.Equipment,
            _viewModel.SelectedEquipment)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true)
        {
            _viewModel.SelectedEquipment = picker.SelectedEquipment;
            await _viewModel.ReloadAsync();
        }
    }

    private async void SearchText_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        await _viewModel.ReloadAsync();
    }
}