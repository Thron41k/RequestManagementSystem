using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class LabelSelectionViewModel : ObservableObject
{
    [ObservableProperty] private LabelQueueItem? _selectedIncoming;

    public LabelSelectionViewModel(
        IEnumerable<LabelQueueItem> items,
        IEnumerable<Equipment> equipment)
    {
        Items = new ObservableCollection<LabelQueueItem>(items);
        Equipment = new ObservableCollection<Equipment>(equipment);
    }

    public ObservableCollection<LabelQueueItem> Items { get; }
    public ObservableCollection<Equipment> Equipment { get; }

    public event Action<LabelQueueItem>? EquipmentSelectionRequested;

    [RelayCommand]
    private void SelectEquipment(LabelQueueItem item)
    {
        EquipmentSelectionRequested?.Invoke(item);
    }
}