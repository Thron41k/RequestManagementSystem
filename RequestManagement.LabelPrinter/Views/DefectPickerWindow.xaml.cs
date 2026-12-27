using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using RequestManagement.Common.Models;

namespace RequestManagement.LabelPrinter.Views;

public partial class DefectPickerWindow : Window, INotifyPropertyChanged
{
    private string _filterText = string.Empty;
    private Defect? _selectedDefect;

    public DefectPickerWindow(IEnumerable<Defect> defects, Defect? selectedDefect)
    {
        InitializeComponent();
        Defects = new ObservableCollection<Defect>(defects);
        _selectedDefect = Defects.FirstOrDefault(item => item.Id == selectedDefect?.Id);
        DefectsView = CollectionViewSource.GetDefaultView(Defects);
        DefectsView.Filter = FilterDefect;
        DataContext = this;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<Defect> Defects { get; }
    public ICollectionView DefectsView { get; }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            _filterText = value;
            DefectsView.Refresh();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilterText)));
        }
    }

    public Defect? SelectedDefect
    {
        get => _selectedDefect;
        set
        {
            if (ReferenceEquals(_selectedDefect, value)) return;
            _selectedDefect = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedDefect)));
        }
    }

    private bool FilterDefect(object item) =>
        item is Defect defect &&
        (string.IsNullOrWhiteSpace(FilterText) ||
         defect.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase));

    private void DefectGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedDefect is not null) DialogResult = true;
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedDefect is not null) DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}