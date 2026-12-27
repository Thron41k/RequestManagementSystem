using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using RequestManagement.Common.Models;

namespace RequestManagement.LabelPrinter.Views;

public partial class CommissionsPickerWindow : Window, INotifyPropertyChanged
{
    private string _filterText = string.Empty;
    private Commissions? _selectedCommissions;

    public CommissionsPickerWindow(IEnumerable<Commissions> commissions, Commissions? selected)
    {
        InitializeComponent();
        Commissions = new ObservableCollection<Commissions>(commissions);
        _selectedCommissions = Commissions.FirstOrDefault(x => x.Id == selected?.Id);
        CommissionsView = CollectionViewSource.GetDefaultView(Commissions);
        CommissionsView.Filter = Filter;
        DataContext = this;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<Commissions> Commissions { get; }
    public ICollectionView CommissionsView { get; }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            _filterText = value;
            CommissionsView.Refresh();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilterText)));
        }
    }

    public Commissions? SelectedCommissions
    {
        get => _selectedCommissions;
        set
        {
            if (ReferenceEquals(_selectedCommissions, value)) return;
            _selectedCommissions = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedCommissions)));
        }
    }

    private bool Filter(object value) =>
        value is Commissions item &&
        (string.IsNullOrWhiteSpace(FilterText) ||
         item.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ||
         item.BranchName.Contains(FilterText, StringComparison.OrdinalIgnoreCase));

    private void CommissionsGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedCommissions is not null) DialogResult = true;
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedCommissions is not null) DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}