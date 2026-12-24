using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;
using RequestManagement.Common.Utilities;

namespace RequestManagement.LabelPrinter.Services;

public sealed class QrCodeService
{
    /// <summary>
    /// Creates a QR code that identifies the nomenclature, independently of
    /// the incoming document used to print the label.
    /// </summary>
    public ImageSource CreateForNomenclature(int nomenclatureId)
    {
        var payload = NomenclatureQrCode.CreatePayload(nomenclatureId);

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.H);
        var qr = new PngByteQRCode(data);
        var pngBytes = qr.GetGraphic(6, drawQuietZones: false);

        using var stream = new MemoryStream(pngBytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();

        return image;
    }
}
