using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class LabelSelectionWindow : Window
{
    public LabelSelectionWindow(
        IEnumerable<LabelQueueItem> items,
        IEnumerable<Equipment> equipment)
    {
        InitializeComponent();
        DataContext = new LabelSelectionViewModel(items, equipment);
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}