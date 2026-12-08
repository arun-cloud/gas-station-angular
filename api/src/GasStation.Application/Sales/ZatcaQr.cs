using System.Globalization;
using System.Text;

namespace GasStation.Application.Sales;

/// <summary>
/// ZATCA phase 1 QR payload: Base64 of TLV fields 1 seller name, 2 VAT number, 3 timestamp (ISO 8601),
/// 4 invoice total with VAT, 5 VAT total. Phase 2 (signed XML, cryptographic stamp) is covered in Phase 8.
/// </summary>
public static class ZatcaQr
{
    public static string Build(string sellerName, string vatNumber, DateTime issuedAtUtc, decimal total, decimal vat)
    {
        using var ms = new MemoryStream();
        Write(ms, 1, sellerName);
        Write(ms, 2, vatNumber);
        Write(ms, 3, DateTime.SpecifyKind(issuedAtUtc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        Write(ms, 4, total.ToString("0.00", CultureInfo.InvariantCulture));
        Write(ms, 5, vat.ToString("0.00", CultureInfo.InvariantCulture));
        return Convert.ToBase64String(ms.ToArray());
    }

    private static void Write(Stream s, byte tag, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length > 255) throw new ArgumentException($"QR field {tag} is longer than 255 bytes.");
        s.WriteByte(tag);
        s.WriteByte((byte)bytes.Length);
        s.Write(bytes);
    }
}
