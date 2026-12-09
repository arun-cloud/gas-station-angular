using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GasStation.Domain.Entities;

namespace GasStation.Application.Zatca;

/// <summary>
/// Tamper-evident chain over sale invoices, per branch and year, in the shape ZATCA phase 2 uses:
/// each invoice stores its own hash and the previous invoice's hash (PIH). Changing any stored invoice afterwards,
/// or removing one, breaks the chain, and the compliance monitor reports it.
/// The hash covers a canonical text of the invoice's fixed content, not the signed UBL XML that ZATCA clearance
/// needs; when phase 2 integration is switched on, the XML hash replaces it under the same two columns.
/// </summary>
public static class InvoiceHashChain
{
    /// <summary>ZATCA's previous-invoice hash for the first invoice: Base64 of the hex SHA-256 of "0".</summary>
    public static readonly string Genesis =
        Convert.ToBase64String(Encoding.UTF8.GetBytes(Convert.ToHexStringLower(SHA256.HashData("0"u8))));

    public static string Compute(SaleInvoice inv, string previousHash)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("v1|")
            .Append(inv.Number).Append('|')
            .Append(inv.Sequence.ToString(c)).Append('|')
            .Append(DateTime.SpecifyKind(inv.IssuedAt, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", c)).Append('|')
            .Append(inv.Kind).Append('|')
            .Append(inv.CustomerVatNumber ?? "").Append('|')
            .Append(inv.VatRate.ToString("0.00", c)).Append('|')
            .Append(inv.NetTotal.ToString("0.00", c)).Append('|')
            .Append(inv.VatTotal.ToString("0.00", c)).Append('|')
            .Append(inv.GrandTotal.ToString("0.00", c)).Append('|');
        foreach (var l in inv.Lines.OrderBy(l => l.LineNo))
            sb.Append(l.LineNo.ToString(c)).Append(';')
              .Append(l.FuelProductId.ToString("D")).Append(';')
              .Append(l.Quantity.ToString("0.000", c)).Append(';')
              .Append(l.UnitPrice.ToString("0.000", c)).Append(';')
              .Append(l.NetAmount.ToString("0.00", c)).Append(';')
              .Append(l.VatAmount.ToString("0.00", c)).Append(';')
              .Append(l.LineTotal.ToString("0.00", c)).Append('/');
        sb.Append('|').Append(previousHash);
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}
