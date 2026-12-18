using System.Collections.ObjectModel;
using System.Windows;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class LabelQueueWindow : Window
{
    public LabelQueueWindow(
        ObservableCollection<LabelQueueItem> items,
        ILabelPrintService printService)
    {
        InitializeComponent();
        DataContext = new LabelQueueViewModel(items, printService);
    }
}