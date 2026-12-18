using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using RequestManagement.Common.Models;

namespace RequestManagement.LabelPrinter.Views;

public partial class EquipmentPickerWindow : Window, INotifyPropertyChanged
{
    private string _filterText = string.Empty;
    private Equipment? _selectedEquipment;

    public EquipmentPickerWindow(
        IEnumerable<Equipment> equipment,
        Equipment? selectedEquipment)
    {
        InitializeComponent();

        Equipment = new ObservableCollection<Equipment>(equipment);
        _selectedEquipment = Equipment.FirstOrDefault(item => item.Id == selectedEquipment?.Id);
        EquipmentView = CollectionViewSource.GetDefaultView(Equipment);
        EquipmentView.Filter = FilterEquipment;
        DataContext = this;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<Equipment> Equipment { get; }
    public ICollectionView EquipmentView { get; }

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
            EquipmentView.Refresh();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilterText)));
        }
    }

    public Equipment? SelectedEquipment
    {
        get => _selectedEquipment;
        set
        {
            if (ReferenceEquals(_selectedEquipment, value))
            {
                return;
            }

            _selectedEquipment = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedEquipment)));
        }
    }

    private bool FilterEquipment(object item) =>
        item is Equipment equipment &&
        (string.IsNullOrWhiteSpace(FilterText) ||
         equipment.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ||
         (equipment.ShortName?.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ?? false) ||
         (equipment.StateNumber?.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ?? false) ||
         equipment.Code.Contains(FilterText, StringComparison.OrdinalIgnoreCase));

    private void EquipmentGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedEquipment is not null)
        {
            DialogResult = true;
        }
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedEquipment is not null)
        {
            DialogResult = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}