using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;

namespace RequestManagement.LabelPrinter.Services;

public sealed class QrCodeService
{
    /// <summary>
    /// The QR payload is the incoming record ID. The warehouse scanner resolves
    /// this identifier through the FindIncomingById endpoint.
    /// </summary>
    public ImageSource CreateForIncoming(int incomingId)
    {
        if (incomingId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(incomingId));
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(incomingId.ToString(), QRCodeGenerator.ECCLevel.H);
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
