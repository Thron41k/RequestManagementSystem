using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using RequestManagement.Common.Models;

namespace RequestManagement.LabelPrinter.Views;

public partial class WarehousePickerWindow : Window, INotifyPropertyChanged
{
    private string _filterText = string.Empty;
    private Warehouse? _selectedWarehouse;

    public WarehousePickerWindow(
        IEnumerable<Warehouse> warehouses,
        Warehouse? selectedWarehouse)
    {
        InitializeComponent();

        Warehouses = new ObservableCollection<Warehouse>(warehouses);
        _selectedWarehouse = Warehouses.FirstOrDefault(item => item.Id == selectedWarehouse?.Id);
        WarehousesView = CollectionViewSource.GetDefaultView(Warehouses);
        WarehousesView.Filter = FilterWarehouse;
        DataContext = this;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<Warehouse> Warehouses { get; }
    public ICollectionView WarehousesView { get; }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value)
            {
                return;
            }

            _filterText = value;
            WarehousesView.Refresh();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilterText)));
        }
    }

    public Warehouse? SelectedWarehouse
    {
        get => _selectedWarehouse;
        set
        {
            if (ReferenceEquals(_selectedWarehouse, value))
            {
                return;
            }

            _selectedWarehouse = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedWarehouse)));
        }
    }

    private bool FilterWarehouse(object item) =>
        item is Warehouse warehouse &&
        (string.IsNullOrWhiteSpace(FilterText) ||
         warehouse.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ||
         (warehouse.Code?.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ?? false));

    private void WarehouseGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedWarehouse is not null)
        {
            DialogResult = true;
        }
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedWarehouse is not null)
        {
            DialogResult = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}