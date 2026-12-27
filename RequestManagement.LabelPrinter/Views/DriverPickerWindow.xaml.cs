using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using RequestManagement.Common.Models;

namespace RequestManagement.LabelPrinter.Views;

public partial class DriverPickerWindow : Window, INotifyPropertyChanged
{
    private string _filterText = string.Empty;
    private Driver? _selectedDriver;

    public DriverPickerWindow(IEnumerable<Driver> drivers, Driver? selectedDriver)
    {
        InitializeComponent();
        Drivers = new ObservableCollection<Driver>(drivers);
        _selectedDriver = Drivers.FirstOrDefault(item => item.Id == selectedDriver?.Id);
        DriversView = CollectionViewSource.GetDefaultView(Drivers);
        DriversView.Filter = FilterDriver;
        DataContext = this;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<Driver> Drivers { get; }
    public ICollectionView DriversView { get; }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            _filterText = value;
            DriversView.Refresh();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilterText)));
        }
    }

    public Driver? SelectedDriver
    {
        get => _selectedDriver;
        set
        {
            if (ReferenceEquals(_selectedDriver, value)) return;
            _selectedDriver = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedDriver)));
        }
    }

    private bool FilterDriver(object item) =>
        item is Driver driver &&
        (string.IsNullOrWhiteSpace(FilterText) ||
         driver.FullName.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ||
         (driver.ShortName?.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ?? false) ||
         (driver.Code?.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ?? false));

    private void DriverGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedDriver is not null) DialogResult = true;
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedDriver is not null) DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}