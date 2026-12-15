using System.Collections.Concurrent;
using System.Text;
using GasStation.Application.Zatca.Phase2;
using GasStation.Infrastructure.Zatca;
using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Operators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.OpenSsl;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;

namespace GasStation.Tests;

/// <summary>Issues test certificates the way ZATCA does (binarySecurityToken = Base64 of the Base64 DER).</summary>
public static class TestCertificates
{
    private static readonly AsymmetricCipherKeyPair Ca = NewKey();

    public static AsymmetricCipherKeyPair NewKey()
    {
        var gen = new ECKeyPairGenerator("EC");
        gen.Init(new ECKeyGenerationParameters(SecObjectIdentifiers.SecP256k1, new SecureRandom()));
        return gen.GenerateKeyPair();
    }

    public static string Issue(AsymmetricKeyParameter publicKey, X509Name subject, int days = 365)
    {
        var g = new X509V3CertificateGenerator();
        g.SetSerialNumber(BigInteger.ValueOf(Random.Shared.NextInt64(1, long.MaxValue)));
        g.SetIssuerDN(new X509Name("DC=local, DC=gov, DC=extgazt, CN=TSTZEINVOICESCA1-CA"));
        g.SetSubjectDN(subject);
        g.SetNotBefore(DateTime.UtcNow.AddDays(-1));
        g.SetNotAfter(DateTime.UtcNow.AddDays(days));
        g.SetPublicKey(publicKey);
        var cert = g.Generate(new Asn1SignatureFactory("SHA256WITHECDSA", Ca.Private));
        return Convert.ToBase64String(Encoding.ASCII.GetBytes(Convert.ToBase64String(cert.GetEncoded())));
    }

    public static string FromCsr(string csrPem, int days = 365)
    {
        using var reader = new StringReader(csrPem);
        var csr = (Pkcs10CertificationRequest)new PemReader(reader).ReadObject();
        return Issue(csr.GetPublicKey(), csr.GetCertificationRequestInfo().Subject, days);
    }
}

/// <summary>Stands in for Fatoora: checks OTPs and invoice hashes, and answers reporting and clearance as told.</summary>
public sealed class FakeZatcaGateway : IZatcaGateway
{
    public const string ValidOtp = "123345";
    public ConcurrentQueue<ZatcaApiResult> NextSubmitResults { get; } = new();
    public List<string> ComplianceKinds { get; } = [];
    public List<(string Kind, Guid Uuid)> Submitted { get; } = [];
    public int CertificateDays { get; set; } = 365;

    public Task<ZatcaCsidResponse> RequestComplianceCsidAsync(string environment, string csrPem, string otp, CancellationToken ct)
    {
        if (otp != ValidOtp) throw new ZatcaApiException("ZATCA refused the compliance CSID (400): Invalid-OTP: The provided OTP is invalid", 400);
        return Task.FromResult(new ZatcaCsidResponse("1234567890123", TestCertificates.FromCsr(csrPem), "compliance-secret", "ISSUED"));
    }

    public Task<ZatcaApiResult> ComplianceCheckAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct)
    {
        lock (ComplianceKinds) ComplianceKinds.Add(doc.Xml.Contains("name=\"0200000\"") ? "simplified" : "standard");
        return Task.FromResult(HashMatches(doc)
            ? new ZatcaApiResult(200, "PASS", [], null, null)
            : new ZatcaApiResult(400, "ERROR", [new ZatcaMessage("ERROR", "invalid-invoice-hash", "hash mismatch")], null, null));
    }

    public Task<ZatcaCsidResponse> RequestProductionCsidAsync(string environment, string complianceToken, string complianceSecret, string complianceRequestId, CancellationToken ct)
    {
        // The production certificate is issued for the same key as the compliance one.
        var cert = new X509CertificateParser().ReadCertificate(Convert.FromBase64String(Encoding.ASCII.GetString(Convert.FromBase64String(complianceToken))));
        return Task.FromResult(new ZatcaCsidResponse("30368", TestCertificates.Issue(cert.GetPublicKey(), cert.SubjectDN, CertificateDays), "production-secret", "ISSUED"));
    }

    public Task<ZatcaCsidResponse> RenewProductionCsidAsync(string environment, string token, string secret, string csrPem, string otp, CancellationToken ct)
    {
        if (otp != ValidOtp) throw new ZatcaApiException("ZATCA refused the production CSID renewal (400): Invalid-OTP", 400);
        return Task.FromResult(new ZatcaCsidResponse("30369", TestCertificates.FromCsr(csrPem, 730), "renewed-secret", "ISSUED"));
    }

    public Task<ZatcaApiResult> ReportAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct) =>
        Submit("reporting", doc, uuid);

    public Task<ZatcaApiResult> ClearAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct) =>
        Submit("clearance", doc, uuid);

    private Task<ZatcaApiResult> Submit(string kind, ZatcaSignedDocument doc, Guid uuid)
    {
        lock (Submitted) Submitted.Add((kind, uuid));
        if (NextSubmitResults.TryDequeue(out var queued)) return Task.FromResult(queued);
        if (!HashMatches(doc)) return Task.FromResult(new ZatcaApiResult(400, "NOT_REPORTED", [new ZatcaMessage("ERROR", "invalid-invoice-hash", "hash mismatch")], null, null));
        if (kind == "reporting") return Task.FromResult(new ZatcaApiResult(200, "REPORTED", [], null, null));
        // Clearance returns the document with ZATCA's QR added.
        var cleared = doc.Xml.Replace("<cac:Signature>",
            "<cac:AdditionalDocumentReference><cbc:ID>QR</cbc:ID><cac:Attachment><cbc:EmbeddedDocumentBinaryObject mimeCode=\"text/plain\">Q0xFQVJFRA==</cbc:EmbeddedDocumentBinaryObject></cac:Attachment></cac:AdditionalDocumentReference><cac:Signature>");
        return Task.FromResult(new ZatcaApiResult(200, "CLEARED", [], Convert.ToBase64String(Encoding.UTF8.GetBytes(cleared)), null));
    }

    private static bool HashMatches(ZatcaSignedDocument doc) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            ZatcaCrypto.CanonicalForHash(System.Xml.Linq.XDocument.Parse(doc.Xml)))) == doc.InvoiceHash;
}
