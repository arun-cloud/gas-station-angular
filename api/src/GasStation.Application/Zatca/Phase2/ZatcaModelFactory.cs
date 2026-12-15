using GasStation.Application.Common;
using GasStation.Domain.Entities;

namespace GasStation.Application.Zatca.Phase2;

/// <summary>Turns a stored sale into the document model, and lists what a branch is missing for phase 2.</summary>
public static class ZatcaModelFactory
{
    public const string CreditNoteSuffix = "-CN";

    public static ZatcaParty Seller(Company company, Branch branch) => new(
        (company.NameAr ?? company.Name).Trim(),
        company.VatNumber.Trim(),
        new ZatcaAddress(
            (branch.Address ?? company.Address ?? "").Trim(),
            (branch.BuildingNumber ?? "").Trim(),
            (branch.District ?? "").Trim(),
            (branch.City ?? company.City ?? "").Trim(),
            (branch.PostalCode ?? "").Trim()),
        company.CommercialRegistration?.Trim());

    /// <summary>What blocks onboarding or signing for this branch (codes shown on the setup screen).</summary>
    public static List<string> Missing(Company company, Branch branch)
    {
        var missing = new List<string>();
        var vat = company.VatNumber?.Trim() ?? "";
        if (vat.Length != 15 || !vat.All(char.IsAsciiDigit) || vat[0] != '3' || vat[^1] != '3') missing.Add("sellerVat");
        if (string.IsNullOrWhiteSpace(company.CommercialRegistration)) missing.Add("sellerCr");
        if (string.IsNullOrWhiteSpace(company.NameAr)) missing.Add("sellerArabicName");
        if (string.IsNullOrWhiteSpace(branch.Address ?? company.Address)) missing.Add("street");
        if (string.IsNullOrWhiteSpace(branch.City ?? company.City)) missing.Add("city");
        if (!IsDigits(branch.BuildingNumber, 4)) missing.Add("buildingNumber");
        if (string.IsNullOrWhiteSpace(branch.District)) missing.Add("district");
        if (!IsDigits(branch.PostalCode, 5)) missing.Add("postalCode");
        return missing;
    }

    public static bool IsDigits(string? value, int length) =>
        value is not null && value.Trim().Length == length && value.Trim().All(char.IsAsciiDigit);

    public static ZatcaParty? Buyer(SaleInvoice sale) => sale.Kind != InvoiceKind.Standard ? null : new ZatcaParty(
        (sale.CustomerName ?? "").Trim(), (sale.CustomerVatNumber ?? "").Trim(),
        new ZatcaAddress(sale.CustomerStreet ?? "", sale.CustomerBuildingNumber ?? "", sale.CustomerDistrict ?? "",
            sale.CustomerCity ?? "", sale.CustomerPostalCode ?? ""), null);

    public static ZatcaInvoiceModel FromSale(
        SaleInvoice sale, ZatcaDocumentType type, ZatcaParty seller, string timeZone, Guid uuid, long icv, string previousHash, string currency) =>
        new()
        {
            Type = type,
            Kind = sale.Kind,
            Number = type == ZatcaDocumentType.CreditNote ? sale.Number + CreditNoteSuffix : sale.Number,
            Uuid = uuid,
            IssuedLocal = ToLocal(type == ZatcaDocumentType.CreditNote ? sale.VoidedAt ?? sale.IssuedAt : sale.IssuedAt, timeZone),
            Icv = icv,
            PreviousHash = previousHash,
            Seller = seller,
            Buyer = Buyer(sale),
            Lines = sale.Lines.OrderBy(l => l.LineNo)
                .Select(l => new ZatcaLine(l.LineNo, l.Description, l.Quantity, "LTR", l.NetAmount, l.VatAmount, sale.VatRate)).ToList(),
            NetTotal = sale.NetTotal,
            VatTotal = sale.VatTotal,
            GrandTotal = sale.GrandTotal,
            PaymentMeansCodes = sale.Payments.OrderByDescending(p => p.Amount).Select(p => PaymentMeansCode(p.Method)).Distinct().ToList(),
            BillingReference = type == ZatcaDocumentType.CreditNote ? sale.Number : null,
            Reason = type == ZatcaDocumentType.CreditNote ? Truncate(sale.VoidReason ?? "Sale voided", 1000) : null,
            Currency = currency,
        };

    /// <summary>
    /// UNTDID 4461 code for a payment method from the PAYMENT_METHOD list: 10 cash, 48 bank card (mada, Visa and the
    /// like), 42 bank transfer, 30 credit transfer, 1 anything else ("instrument not defined").
    /// </summary>
    public static string PaymentMeansCode(string method)
    {
        var m = method.ToUpperInvariant();
        if (m.Contains("CASH")) return "10";
        string[] cards = ["CARD", "MADA", "VISA", "MASTER", "AMEX", "APPLE", "STC", "POS"];
        if (cards.Any(m.Contains)) return "48";
        if (m.Contains("TRANSFER") || m.Contains("BANK")) return "42";
        if (m.Contains("CREDIT") || m.Contains("ACCOUNT") || m.Contains("FLEET")) return "30";
        return "1";
    }

    public static DateTime ToLocal(DateTime utc, string timeZone)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timeZone) ? "Asia/Riyadh" : timeZone);
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz), DateTimeKind.Unspecified);
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];

    /// <summary>
    /// The documents ZATCA's compliance step expects for the unit's invoice types ("1100": standard and simplified
    /// invoice, credit note and debit note). Built with the real seller details and a sample fuel line.
    /// </summary>
    public static List<ZatcaInvoiceModel> ComplianceSamples(ZatcaParty seller, string invoiceTypes, DateTime issuedLocal, decimal vatRate)
    {
        var kinds = new List<InvoiceKind>();
        if (invoiceTypes.Length > 0 && invoiceTypes[0] == '1') kinds.Add(InvoiceKind.Standard);
        if (invoiceTypes.Length > 1 && invoiceTypes[1] == '1') kinds.Add(InvoiceKind.Simplified);
        var buyer = new ZatcaParty("Compliance Test Buyer", "300000000000003",
            new ZatcaAddress("King Abdulaziz Road", "1111", "Al Olaya", "Riyadh", "12211"), null);

        const decimal net = 100.00m;
        var vat = Vat.Money(net * vatRate / 100m);
        var line = new ZatcaLine(1, "Gasoline 91", 46.948m, "LTR", net, vat, vatRate);
        var docs = new List<ZatcaInvoiceModel>();
        var n = 0;
        foreach (var kind in kinds)
            foreach (var (type, debit) in new[] { (ZatcaDocumentType.Invoice, false), (ZatcaDocumentType.CreditNote, false), (ZatcaDocumentType.CreditNote, true) })
            {
                n++;
                var invoiceNo = $"COMPLIANCE-{kind}-1";
                docs.Add(new ZatcaInvoiceModel
                {
                    Type = type, Kind = kind, IsDebitNote = debit,
                    Number = type == ZatcaDocumentType.Invoice ? invoiceNo : $"COMPLIANCE-{kind}-{n}",
                    Uuid = Guid.NewGuid(), IssuedLocal = issuedLocal, Icv = n, PreviousHash = InvoiceHashChain.Genesis,
                    Seller = seller, Buyer = kind == InvoiceKind.Standard ? buyer : null, Lines = [line],
                    NetTotal = net, VatTotal = vat, GrandTotal = net + vat, PaymentMeansCodes = ["10"],
                    BillingReference = type == ZatcaDocumentType.Invoice ? null : invoiceNo,
                    Reason = type == ZatcaDocumentType.Invoice ? null : debit ? "Price correction" : "Sale voided",
                });
            }
        return docs;
    }
}
