using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using GasStation.Application.Zatca.Phase2;
using GasStation.Domain.Entities;
using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.OpenSsl;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;

namespace GasStation.Infrastructure.Zatca;

/// <summary>
/// ZATCA phase 2 cryptography, per the E-Invoicing Security Features Implementation Standard and the Fatoora
/// developer portal: secp256k1 keys, the onboarding CSR, the invoice hash, the XAdES-B-B enveloped signature and the
/// phase 2 QR (TLV tags 1 to 9). BouncyCastle is used for the curve so the code behaves the same on Windows and Linux.
/// </summary>
public sealed class ZatcaCrypto : IZatcaCrypto
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private static readonly DerObjectIdentifier TemplateNameOid = new("1.3.6.1.4.1.311.20.2");
    private static readonly DerObjectIdentifier OrganizationIdentifierOid = new("2.5.4.97");
    private static readonly DerObjectIdentifier SurnameOid = new("2.5.4.4");
    private static readonly DerObjectIdentifier UidOid = new("0.9.2342.19200300.100.1.1");
    private static readonly DerObjectIdentifier TitleOid = new("2.5.4.12");
    private static readonly DerObjectIdentifier RegisteredAddressOid = new("2.5.4.26");
    private static readonly DerObjectIdentifier BusinessCategoryOid = new("2.5.4.15");

    // ---------------------------------------------------------------- keys and CSR

    public ZatcaKeyAndCsr CreateKeyAndCsr(ZatcaCsrSubject s)
    {
        var gen = new ECKeyPairGenerator("EC");
        gen.Init(new ECKeyGenerationParameters(SecObjectIdentifiers.SecP256k1, new SecureRandom()));
        var pair = gen.GenerateKeyPair();

        var subject = Name(
            (X509Name.C, "SA"),
            (X509Name.OU, s.OrganizationUnit),
            (X509Name.O, s.OrganizationName),
            (X509Name.CN, s.CommonName),
            (OrganizationIdentifierOid, s.VatNumber));
        var alt = Name(
            (SurnameOid, s.SerialNumber),
            (UidOid, s.VatNumber),
            (TitleOid, s.InvoiceTypes),
            (RegisteredAddressOid, s.Address),
            (BusinessCategoryOid, s.BusinessCategory));

        // Certificate template name: ZATCA-Code-Signing in production, PREZATCA-Code-Signing in simulation and
        // the developer portal sandbox (which accepts it, as ZATCA's own SDK configuration does).
        Asn1Encodable template = s.Environment.Equals("Production", StringComparison.OrdinalIgnoreCase)
            ? new DerUtf8String("ZATCA-Code-Signing")
            : new DerPrintableString("PREZATCA-Code-Signing");
        var extensions = new X509ExtensionsGenerator();
        extensions.AddExtension(TemplateNameOid, false, template);
        extensions.AddExtension(X509Extensions.SubjectAlternativeName, false,
            new GeneralNames(new GeneralName(GeneralName.DirectoryName, alt)));
        var attributes = new DerSet(new AttributePkcs(PkcsObjectIdentifiers.Pkcs9AtExtensionRequest,
            new DerSet(extensions.Generate())));

        var csr = new Pkcs10CertificationRequest("SHA256WITHECDSA", subject, pair.Public, attributes, pair.Private);
        var pkcs8 = PrivateKeyInfoFactory.CreatePrivateKeyInfo(pair.Private).GetDerEncoded();
        return new ZatcaKeyAndCsr(pkcs8, ToPem(csr));
    }

    private static X509Name Name(params (DerObjectIdentifier Oid, string Value)[] parts) =>
        new(parts.Select(p => p.Oid).ToList(), parts.Select(p => p.Value).ToList());

    private static string ToPem(object o)
    {
        using var sw = new StringWriter();
        var pem = new PemWriter(sw);
        pem.WriteObject(o);
        pem.Writer.Flush();
        return sw.ToString().Replace("\r\n", "\n");
    }

    public DateTime CertificateNotAfter(string binarySecurityToken) =>
        DateTime.SpecifyKind(ParseCertificate(binarySecurityToken).Certificate.NotAfter.ToUniversalTime(), DateTimeKind.Utc);

    /// <summary>ZATCA's binarySecurityToken is Base64 of the certificate's Base64 DER text.</summary>
    private static (X509Certificate Certificate, string Base64) ParseCertificate(string binarySecurityToken)
    {
        var certBase64 = Encoding.ASCII.GetString(Convert.FromBase64String(binarySecurityToken)).Trim();
        return (new X509CertificateParser().ReadCertificate(Convert.FromBase64String(certBase64)), certBase64);
    }

    // ---------------------------------------------------------------- signing

    public ZatcaSignedDocument Sign(ZatcaInvoiceModel model, byte[] privateKeyPkcs8, string binarySecurityToken, DateTime signingTimeUtc)
    {
        var doc = ZatcaUbl.Build(model);
        var invoiceHash = Convert.ToBase64String(SHA256.HashData(CanonicalForHash(doc)));

        var key = (ECPrivateKeyParameters)PrivateKeyFactory.CreateKey(privateKeyPkcs8);
        var signature = Convert.ToBase64String(SignHash(key, Convert.FromBase64String(invoiceHash)));

        var (cert, certBase64) = ParseCertificate(binarySecurityToken);
        // Certificate digest: Base64 of the hex SHA-256 of the certificate's Base64 text, as ZATCA's samples have it.
        var certDigest = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(certBase64)))));
        var signedProperties = SignedProperties(
            signingTimeUtc.ToString("yyyy-MM-ddTHH:mm:ss", C) + "Z", certDigest, IssuerName(cert), cert.SerialNumber.ToString(10));
        // Signed-properties digest: Base64 of the hex SHA-256 of that text.
        var signedPropertiesDigest = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(signedProperties)))));

        doc.Root!.Element(ZatcaUbl.Ext + "UBLExtensions")!.Add(
            UblExtension(invoiceHash, signedPropertiesDigest, signature, certBase64));

        string? qr = null;
        if (model.Kind == InvoiceKind.Simplified)
        {
            qr = Qr(model, invoiceHash, signature, cert);
            QrNode(doc)!.Value = qr;
        }

        var xml = Serialize(doc);
        // The block goes into the document with the same layout, minus the namespace declarations its ancestors
        // already make. Fatoora serializes the element out of the document (adding them back) and hashes that text.
        xml = xml.Replace(SignedPropertiesPlaceholder, InDocument(signedProperties), StringComparison.Ordinal);
        return new ZatcaSignedDocument(xml, invoiceHash, qr);
    }

    /// <summary>ECDSA with SHA-256 over the invoice hash bytes, DER-encoded.</summary>
    private static byte[] SignHash(ECPrivateKeyParameters key, byte[] hash)
    {
        var signer = SignerUtilities.GetSigner("SHA-256withECDSA");
        signer.Init(true, key);
        signer.BlockUpdate(hash, 0, hash.Length);
        return signer.GenerateSignature();
    }

    /// <summary>
    /// The invoice hash input: the document without ext:UBLExtensions, cac:Signature and the QR reference,
    /// without the XML declaration, canonicalized (C14N; the document has no xml:id or xml:base, where C14N 1.1 differs).
    /// </summary>
    public static byte[] CanonicalForHash(XDocument signedOrUnsigned)
    {
        var copy = new XDocument(signedOrUnsigned);
        var root = copy.Root!;
        root.Elements(ZatcaUbl.Ext + "UBLExtensions").Remove();
        root.Elements(ZatcaUbl.Cac + "Signature").Remove();
        root.Elements(ZatcaUbl.Cac + "AdditionalDocumentReference")
            .Where(e => (string?)e.Element(ZatcaUbl.Cbc + "ID") == "QR").Remove();
        return Canonicalize(Serialize(copy));
    }

    private static byte[] Canonicalize(string xml)
    {
        var xd = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            xd.Load(reader);
        var t = new XmlDsigC14NTransform(false);
        t.LoadInput(xd);
        using var output = (Stream)t.GetOutput(typeof(Stream));
        using var ms = new MemoryStream();
        output.CopyTo(ms);
        return ms.ToArray();
    }

    private static string Serialize(XDocument doc)
    {
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(new StringWriterUtf8(sb), new XmlWriterSettings
               { Indent = false, OmitXmlDeclaration = false, Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None }))
            doc.Save(w);
        return sb.ToString();
    }

    private sealed class StringWriterUtf8(StringBuilder sb) : StringWriter(sb, CultureInfo.InvariantCulture)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }

    /// <summary>Issuer as ZATCA writes it: RDNs most specific first, e.g. "CN=PRZEINVOICESCA4-CA, DC=extgazt, DC=gov, DC=local".</summary>
    private static string IssuerName(X509Certificate cert)
    {
        var name = cert.IssuerDN;
        var oids = name.GetOidList();
        var values = name.GetValueList();
        var parts = new List<string>();
        for (var i = oids.Count - 1; i >= 0; i--)
        {
            var symbol = X509Name.DefaultSymbols.TryGetValue(oids[i], out var sym) ? sym : oids[i].Id;
            parts.Add($"{symbol}={values[i]}");
        }
        return string.Join(", ", parts);
    }

    private const string SignedPropertiesPlaceholder = "<!--signed-properties-->";

    /// <summary>
    /// The xades:SignedProperties block as the exact text that is hashed: the layout of ZATCA's SDK samples (36-space
    /// indent) with the xades and ds namespaces declared where they are used, which is how Fatoora serializes the
    /// element when it recomputes this digest (checked against the SDK's signed sample). It must not be reformatted.
    /// </summary>
    private static string SignedProperties(string signingTime, string certDigest, string issuer, string serial)
    {
        static string Esc(string v) => System.Security.SecurityElement.Escape(v)!;
        const string ds = "xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\"";
        static string I(int n) => new(' ', n);
        return string.Join("\n",
            $"<xades:SignedProperties{XadesNsDeclaration} Id=\"xadesSignedProperties\">",
            I(36) + "<xades:SignedSignatureProperties>",
            I(40) + $"<xades:SigningTime>{signingTime}</xades:SigningTime>",
            I(40) + "<xades:SigningCertificate>",
            I(44) + "<xades:Cert>",
            I(48) + "<xades:CertDigest>",
            I(52) + $"<ds:DigestMethod {ds} Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/>",
            I(52) + $"<ds:DigestValue {ds}>{certDigest}</ds:DigestValue>",
            I(48) + "</xades:CertDigest>",
            I(48) + "<xades:IssuerSerial>",
            I(52) + $"<ds:X509IssuerName {ds}>{Esc(issuer)}</ds:X509IssuerName>",
            I(52) + $"<ds:X509SerialNumber {ds}>{serial}</ds:X509SerialNumber>",
            I(48) + "</xades:IssuerSerial>",
            I(44) + "</xades:Cert>",
            I(40) + "</xades:SigningCertificate>",
            I(36) + "</xades:SignedSignatureProperties>",
            I(32) + "</xades:SignedProperties>");
    }

    private const string XadesNsDeclaration = " xmlns:xades=\"http://uri.etsi.org/01903/v1.3.2#\"";
    private const string DsNsDeclaration = " xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\"";

    private static string InDocument(string signedProperties) =>
        signedProperties.Replace(XadesNsDeclaration, "", StringComparison.Ordinal).Replace(DsNsDeclaration, "", StringComparison.Ordinal);

    private static XElement UblExtension(string invoiceHash, string signedPropsDigest, string signature, string certBase64)
    {
        XNamespace ds = ZatcaUbl.Ds, xades = ZatcaUbl.Xades, ext = ZatcaUbl.Ext, cbc = ZatcaUbl.Cbc;
        static XElement Transform(XNamespace ds, string xpath) =>
            new(ds + "Transform", new XAttribute("Algorithm", "http://www.w3.org/TR/1999/REC-xpath-19991116"), new XElement(ds + "XPath", xpath));
        return new XElement(ext + "UBLExtension",
            new XElement(ext + "ExtensionURI", "urn:oasis:names:specification:ubl:dsig:enveloped:xades"),
            new XElement(ext + "ExtensionContent",
                new XElement(ZatcaUbl.Sig + "UBLDocumentSignatures",
                    new XAttribute(XNamespace.Xmlns + "sig", ZatcaUbl.Sig.NamespaceName),
                    new XAttribute(XNamespace.Xmlns + "sac", ZatcaUbl.Sac.NamespaceName),
                    new XAttribute(XNamespace.Xmlns + "sbc", ZatcaUbl.Sbc.NamespaceName),
                    new XElement(ZatcaUbl.Sac + "SignatureInformation",
                        new XElement(cbc + "ID", "urn:oasis:names:specification:ubl:signature:1"),
                        new XElement(ZatcaUbl.Sbc + "ReferencedSignatureID", "urn:oasis:names:specification:ubl:signature:Invoice"),
                        new XElement(ds + "Signature", new XAttribute(XNamespace.Xmlns + "ds", ds.NamespaceName), new XAttribute("Id", "signature"),
                            new XElement(ds + "SignedInfo",
                                new XElement(ds + "CanonicalizationMethod", new XAttribute("Algorithm", "http://www.w3.org/2006/12/xml-c14n11")),
                                new XElement(ds + "SignatureMethod", new XAttribute("Algorithm", "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256")),
                                new XElement(ds + "Reference", new XAttribute("Id", "invoiceSignedData"), new XAttribute("URI", ""),
                                    new XElement(ds + "Transforms",
                                        Transform(ds, "not(//ancestor-or-self::ext:UBLExtensions)"),
                                        Transform(ds, "not(//ancestor-or-self::cac:Signature)"),
                                        Transform(ds, "not(//ancestor-or-self::cac:AdditionalDocumentReference[cbc:ID='QR'])"),
                                        new XElement(ds + "Transform", new XAttribute("Algorithm", "http://www.w3.org/2006/12/xml-c14n11"))),
                                    new XElement(ds + "DigestMethod", new XAttribute("Algorithm", "http://www.w3.org/2001/04/xmlenc#sha256")),
                                    new XElement(ds + "DigestValue", invoiceHash)),
                                new XElement(ds + "Reference", new XAttribute("Type", "http://www.w3.org/2000/09/xmldsig#SignatureProperties"),
                                    new XAttribute("URI", "#xadesSignedProperties"),
                                    new XElement(ds + "DigestMethod", new XAttribute("Algorithm", "http://www.w3.org/2001/04/xmlenc#sha256")),
                                    new XElement(ds + "DigestValue", signedPropsDigest))),
                            new XElement(ds + "SignatureValue", signature),
                            new XElement(ds + "KeyInfo", new XElement(ds + "X509Data", new XElement(ds + "X509Certificate", certBase64))),
                            new XElement(ds + "Object",
                                new XElement(xades + "QualifyingProperties",
                                    new XAttribute(XNamespace.Xmlns + "xades", xades.NamespaceName), new XAttribute("Target", "signature"),
                                    new XComment("signed-properties"))))))));
    }

    // ---------------------------------------------------------------- QR

    /// <summary>
    /// Phase 2 QR (Base64 TLV): 1 seller name, 2 VAT number, 3 issue date and time, 4 total with VAT, 5 VAT total,
    /// 6 invoice hash, 7 ECDSA signature, 8 public key (DER), 9 the certificate's signature (simplified documents).
    /// </summary>
    private static string Qr(ZatcaInvoiceModel m, string invoiceHash, string signature, X509Certificate cert)
    {
        using var ms = new MemoryStream();
        Tlv(ms, 1, Encoding.UTF8.GetBytes(m.Seller.Name));
        Tlv(ms, 2, Encoding.UTF8.GetBytes(m.Seller.VatNumber));
        Tlv(ms, 3, Encoding.UTF8.GetBytes(m.IssuedLocal.ToString("yyyy-MM-ddTHH:mm:ss", C)));
        Tlv(ms, 4, Encoding.UTF8.GetBytes(m.GrandTotal.ToString("0.00", C)));
        Tlv(ms, 5, Encoding.UTF8.GetBytes(m.VatTotal.ToString("0.00", C)));
        Tlv(ms, 6, Encoding.UTF8.GetBytes(invoiceHash));
        Tlv(ms, 7, Encoding.UTF8.GetBytes(signature));
        Tlv(ms, 8, cert.CertificateStructure.SubjectPublicKeyInfo.GetDerEncoded());
        Tlv(ms, 9, cert.GetSignature());
        return Convert.ToBase64String(ms.ToArray());
    }

    private static void Tlv(Stream s, byte tag, byte[] value)
    {
        if (value.Length > 255) throw new InvalidOperationException($"QR field {tag} is longer than 255 bytes.");
        s.WriteByte(tag);
        s.WriteByte((byte)value.Length);
        s.Write(value);
    }

    private static XElement? QrNode(XDocument doc) =>
        doc.Root!.Elements(ZatcaUbl.Cac + "AdditionalDocumentReference")
            .FirstOrDefault(e => (string?)e.Element(ZatcaUbl.Cbc + "ID") == "QR")
            ?.Element(ZatcaUbl.Cac + "Attachment")?.Element(ZatcaUbl.Cbc + "EmbeddedDocumentBinaryObject");

    public string? ReadQr(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var value = QrNode(XDocument.Load(reader))?.Value;
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
