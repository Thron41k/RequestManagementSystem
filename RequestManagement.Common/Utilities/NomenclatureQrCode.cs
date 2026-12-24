using System.Globalization;

namespace RequestManagement.Common.Utilities;

/// <summary>
/// Defines the versioned QR payload shared by all label printers and scanners.
/// </summary>
public static class NomenclatureQrCode
{
    public const string Prefix = "N1:";

    public static string CreatePayload(int nomenclatureId)
    {
        if (nomenclatureId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nomenclatureId));
        }

        return string.Concat(Prefix, nomenclatureId.ToString(CultureInfo.InvariantCulture));
    }

    public static bool TryParsePayload(string? payload, out int nomenclatureId)
    {
        nomenclatureId = 0;

        if (string.IsNullOrWhiteSpace(payload))
        {
            return false;
        }

        var value = payload.Trim();
        if (!value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(
                   value.AsSpan(Prefix.Length),
                   NumberStyles.None,
                   CultureInfo.InvariantCulture,
                   out nomenclatureId)
               && nomenclatureId > 0;
    }
}
