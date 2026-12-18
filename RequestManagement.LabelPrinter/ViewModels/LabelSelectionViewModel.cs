using System.Collections.ObjectModel;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.Common.Models;

namespace RequestManagement.LabelPrinter.ViewModels;

public sealed class LabelSelectionViewModel
{
    public LabelSelectionViewModel(
        IEnumerable<LabelQueueItem> items,
        IEnumerable<Equipment> equipment)
    {
        Items = new ObservableCollection<LabelQueueItem>(items);
        Equipment = new ObservableCollection<Equipment>(equipment);
    }

    public ObservableCollection<LabelQueueItem> Items { get; }
    public ObservableCollection<Equipment> Equipment { get; }
}