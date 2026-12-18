using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class LabelQueueViewModel : ObservableObject
{
    private readonly ILabelPrintService _printService;

    [ObservableProperty] private ObservableCollection<LabelQueueItem> _items;
    [ObservableProperty] private ObservableCollection<LabelQueueItem> _visibleItems = [];
    [ObservableProperty] private string _fastSearchText = string.Empty;
    [ObservableProperty] private int _printScale = 84;
    [ObservableProperty] private string _statusText = string.Empty;

    public int SelectedCopiesCount => VisibleItems.Sum(item => item.Copies);

    public LabelQueueViewModel(
        ObservableCollection<LabelQueueItem> items,
        ILabelPrintService printService)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _printService = printService ?? throw new ArgumentNullException(nameof(printService));
        Items.CollectionChanged += (_, _) =>
        {
            SubscribeToItems();
            Refresh();
        };
        SubscribeToItems();
        Refresh();
    }

    partial void OnFastSearchTextChanged(string value) => Refresh();

    [RelayCommand]
    private void ClearFastSearchText() => FastSearchText = string.Empty;

    private void SubscribeToItems()
    {
        foreach (var item in Items)
        {
            item.PropertyChanged -= OnItemPropertyChanged;
            item.PropertyChanged += OnItemPropertyChanged;
        }
    }

    private void OnItemPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LabelQueueItem.Copies))
        {
            OnPropertyChanged(nameof(SelectedCopiesCount));
        }
    }

    private void Refresh()
    {
        var search = FastSearchText.Trim();
        var filtered = Items.Where(item =>
            search.Length == 0 ||
            item.NomenclatureName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            item.Article.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();

        VisibleItems = new ObservableCollection<LabelQueueItem>(filtered);
        OnPropertyChanged(nameof(SelectedCopiesCount));
    }

    [RelayCommand]
    private void DeleteItem(LabelQueueItem item)
    {
        Items.Remove(item);
        Refresh();
    }

    [RelayCommand]
    private void Print()
    {
        if (!VisibleItems.Any(item => item.Copies > 0))
        {
            StatusText = "Нет этикеток для печати.";
            return;
        }

        try
        {
            _printService.Print(VisibleItems, PrintScale);
            StatusText = $"Подготовлено этикеток: {SelectedCopiesCount}.";
        }
        catch (Exception exception)
        {
            StatusText = $"Ошибка печати: {exception.Message}";
        }
    }
}