using System.Globalization;
using System.Xml.Linq;
using GasStation.Application.Zatca.Phase2;
using GasStation.Domain.Entities;

namespace GasStation.Infrastructure.Zatca;

/// <summary>
/// Writes ZATCA UBL 2.1 invoices and credit notes (E-Invoicing XML Implementation Standard). The document is written
/// without indentation, so removing the signature parts for hashing leaves no stray whitespace behind.
/// </summary>
public static class ZatcaUbl
{
    public static readonly XNamespace Inv = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    public static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    public static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    public static readonly XNamespace Ext = "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2";
    public static readonly XNamespace Sig = "urn:oasis:names:specification:ubl:schema:xsd:CommonSignatureComponents-2";
    public static readonly XNamespace Sac = "urn:oasis:names:specification:ubl:schema:xsd:SignatureAggregateComponents-2";
    public static readonly XNamespace Sbc = "urn:oasis:names:specification:ubl:schema:xsd:SignatureBasicComponents-2";
    public static readonly XNamespace Ds = "http://www.w3.org/2000/09/xmldsig#";
    public static readonly XNamespace Xades = "http://uri.etsi.org/01903/v1.3.2#";

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    /// <summary>
    /// The document with an empty UBLExtensions element, an empty QR reference (simplified only) and the cac:Signature
    /// marker. The signer fills the first two in.
    /// </summary>
    public static XDocument Build(ZatcaInvoiceModel m)
    {
        var simplified = m.Kind == InvoiceKind.Simplified;
        var root = new XElement(Inv + "Invoice",
            new XAttribute("xmlns", Inv.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "cac", Cac.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "ext", Ext.NamespaceName),
            new XElement(Ext + "UBLExtensions"),
            Cb("ProfileID", "reporting:1.0"),
            Cb("ID", m.Number),
            Cb("UUID", m.Uuid.ToString("D")),
            Cb("IssueDate", m.IssuedLocal.ToString("yyyy-MM-dd", C)),
            Cb("IssueTime", m.IssuedLocal.ToString("HH:mm:ss", C)),
            new XElement(Cbc + "InvoiceTypeCode", new XAttribute("name", simplified ? "0200000" : "0100000"),
                m.IsDebitNote ? "383" : m.Type == ZatcaDocumentType.CreditNote ? "381" : "388"),
            Cb("DocumentCurrencyCode", m.Currency),
            Cb("TaxCurrencyCode", m.Currency));

        if (m.BillingReference is not null)
            root.Add(new XElement(Cac + "BillingReference",
                new XElement(Cac + "InvoiceDocumentReference", Cb("ID", m.BillingReference))));

        root.Add(
            new XElement(Cac + "AdditionalDocumentReference", Cb("ID", "ICV"), Cb("UUID", m.Icv.ToString(C))),
            new XElement(Cac + "AdditionalDocumentReference", Cb("ID", "PIH"),
                new XElement(Cac + "Attachment",
                    new XElement(Cbc + "EmbeddedDocumentBinaryObject", new XAttribute("mimeCode", "text/plain"), m.PreviousHash))));
        if (simplified)
            root.Add(new XElement(Cac + "AdditionalDocumentReference", Cb("ID", "QR"),
                new XElement(Cac + "Attachment",
                    new XElement(Cbc + "EmbeddedDocumentBinaryObject", new XAttribute("mimeCode", "text/plain"), ""))));
        root.Add(new XElement(Cac + "Signature",
            Cb("ID", "urn:oasis:names:specification:ubl:signature:Invoice"),
            Cb("SignatureMethod", "urn:oasis:names:specification:ubl:dsig:enveloped:xades")));

        root.Add(new XElement(Cac + "AccountingSupplierParty", Party(m.Seller, seller: true)));
        root.Add(m.Buyer is null
            ? new XElement(Cac + "AccountingCustomerParty")
            : new XElement(Cac + "AccountingCustomerParty", Party(m.Buyer, seller: false)));

        root.Add(new XElement(Cac + "Delivery", Cb("ActualDeliveryDate", m.IssuedLocal.ToString("yyyy-MM-dd", C))));

        foreach (var code in m.PaymentMeansCodes.DefaultIfEmpty("10").Distinct())
        {
            var means = new XElement(Cac + "PaymentMeans", Cb("PaymentMeansCode", code));
            // Credit and debit notes carry the reason for issuing them (KSA-10) in the payment instructions.
            if (m.Reason is not null) means.Add(Cb("InstructionNote", m.Reason));
            root.Add(means);
        }

        // Two tax totals: one with the breakdown by VAT category, one with only the amount in the tax currency.
        var rate = m.Lines.Count > 0 ? m.Lines[0].VatRate : 15m;
        root.Add(new XElement(Cac + "TaxTotal",
            Money("TaxAmount", m.VatTotal, m.Currency),
            new XElement(Cac + "TaxSubtotal",
                Money("TaxableAmount", m.NetTotal, m.Currency),
                Money("TaxAmount", m.VatTotal, m.Currency),
                TaxCategory("TaxCategory", rate))));
        root.Add(new XElement(Cac + "TaxTotal", Money("TaxAmount", m.VatTotal, m.Currency)));

        root.Add(new XElement(Cac + "LegalMonetaryTotal",
            Money("LineExtensionAmount", m.NetTotal, m.Currency),
            Money("TaxExclusiveAmount", m.NetTotal, m.Currency),
            Money("TaxInclusiveAmount", m.GrandTotal, m.Currency),
            Money("AllowanceTotalAmount", 0m, m.Currency),
            Money("PrepaidAmount", 0m, m.Currency),
            Money("PayableAmount", m.GrandTotal, m.Currency)));

        foreach (var l in m.Lines)
            root.Add(new XElement(Cac + "InvoiceLine",
                Cb("ID", l.LineNo.ToString(C)),
                new XElement(Cbc + "InvoicedQuantity", new XAttribute("unitCode", l.UnitCode), l.Quantity.ToString("0.000", C)),
                Money("LineExtensionAmount", l.NetAmount, m.Currency),
                new XElement(Cac + "TaxTotal",
                    Money("TaxAmount", l.VatAmount, m.Currency),
                    Money("RoundingAmount", l.NetAmount + l.VatAmount, m.Currency)),
                new XElement(Cac + "Item", Cb("Name", l.Name), TaxCategory("ClassifiedTaxCategory", l.VatRate)),
                // Pump prices are per litre with VAT; the net price is given for the whole quantity (BaseQuantity),
                // so quantity × price ÷ base quantity equals the line net amount exactly, with no rounding gap.
                new XElement(Cac + "Price",
                    Money("PriceAmount", l.NetAmount, m.Currency),
                    new XElement(Cbc + "BaseQuantity", new XAttribute("unitCode", l.UnitCode), l.Quantity.ToString("0.000", C)))));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    private static XElement Party(ZatcaParty p, bool seller)
    {
        var party = new XElement(Cac + "Party");
        if (seller && !string.IsNullOrWhiteSpace(p.CommercialRegistration))
            party.Add(new XElement(Cac + "PartyIdentification", new XElement(Cbc + "ID", new XAttribute("schemeID", "CRN"), p.CommercialRegistration)));
        party.Add(new XElement(Cac + "PostalAddress",
            Cb("StreetName", p.Address.Street),
            Cb("BuildingNumber", p.Address.BuildingNumber),
            Cb("CitySubdivisionName", p.Address.District),
            Cb("CityName", p.Address.City),
            Cb("PostalZone", p.Address.PostalCode),
            new XElement(Cac + "Country", Cb("IdentificationCode", p.Address.CountryCode))));
        party.Add(new XElement(Cac + "PartyTaxScheme", Cb("CompanyID", p.VatNumber), new XElement(Cac + "TaxScheme", Cb("ID", "VAT"))));
        party.Add(new XElement(Cac + "PartyLegalEntity", Cb("RegistrationName", p.Name)));
        return party;
    }

    private static XElement TaxCategory(string name, decimal rate) =>
        new(Cac + name, Cb("ID", "S"), Cb("Percent", rate.ToString("0.00", C)), new XElement(Cac + "TaxScheme", Cb("ID", "VAT")));

    private static XElement Cb(string name, string value) => new(Cbc + name, value);

    private static XElement Money(string name, decimal value, string currency) =>
        new(Cbc + name, new XAttribute("currencyID", currency), value.ToString("0.00", C));
}
