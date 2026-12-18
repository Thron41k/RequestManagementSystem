using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.Common.Models;

namespace RequestManagement.LabelPrinter.Models;

public sealed partial class LabelQueueItem : ObservableObject
{
    private int _copies;

    public LabelQueueItem(Incoming incoming, ImageSource qrCodeImage, Equipment? selectedEquipment)
    {
        Incoming = incoming ?? throw new ArgumentNullException(nameof(incoming));
        QrCodeImage = qrCodeImage ?? throw new ArgumentNullException(nameof(qrCodeImage));
        _selectedEquipment = selectedEquipment;

        var defaultCopies = incoming.Quantity < 1
            ? Math.Round(incoming.Quantity, MidpointRounding.AwayFromZero)
            : Math.Ceiling(incoming.Quantity);

        _copies = (int)Math.Clamp(defaultCopies, 0m, 9999m);
    }

    public Incoming Incoming { get; }
    public ImageSource QrCodeImage { get; }
    public string NomenclatureName => Incoming.Stock.Nomenclature.Name;
    public string Article => Incoming.Stock.Nomenclature.Article ?? string.Empty;
    public decimal IncomingQuantity => Incoming.Quantity;

    public DateTime IncomingDate
    {
        get => Incoming.Date;
        set
        {
            if (Incoming.Date == value)
            {
                return;
            }

            Incoming.Date = value;
            OnPropertyChanged();
        }
    }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private Equipment? _selectedEquipment;

    public int Copies
    {
        get => _copies;
        set => SetProperty(ref _copies, Math.Clamp(value, 0, 9999));
    }
}