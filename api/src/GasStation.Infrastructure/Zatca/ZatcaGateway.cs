using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GasStation.Application.Zatca;
using GasStation.Application.Zatca.Phase2;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GasStation.Infrastructure.Zatca;

/// <summary>
/// Client for the Fatoora e-invoicing API (gw-fatoora.zatca.gov.sa), version V2:
/// POST /compliance (OTP), POST /compliance/invoices, POST and PATCH /production/csids,
/// POST /invoices/reporting/single and POST /invoices/clearance/single. Credentials never reach the logs.
/// </summary>
public sealed class ZatcaGateway(HttpClient http, IOptions<ZatcaOptions> options, ILogger<ZatcaGateway> log) : IZatcaGateway
{
    public const string HttpClientName = "zatca";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Fatoora base URLs by environment (ZATCA developer community, "E-Invoicing API endpoints").</summary>
    public static string BaseUrlFor(string environment) => environment.ToLowerInvariant() switch
    {
        "sandbox" => "https://gw-fatoora.zatca.gov.sa/e-invoicing/developer-portal/",
        "simulation" => "https://gw-fatoora.zatca.gov.sa/e-invoicing/simulation/",
        "production" => "https://gw-fatoora.zatca.gov.sa/e-invoicing/core/",
        _ => throw new InvalidOperationException($"Zatca:Environment must be Sandbox, Simulation or Production (it is '{environment}')."),
    };

    private Uri Url(string environment, string path)
    {
        var baseUrl = string.IsNullOrWhiteSpace(options.Value.BaseUrl) ? BaseUrlFor(environment) : options.Value.BaseUrl!.TrimEnd('/') + "/";
        return new Uri(new Uri(baseUrl), path);
    }

    public async Task<ZatcaCsidResponse> RequestComplianceCsidAsync(string environment, string csrPem, string otp, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, Url(environment, "compliance"), new { csr = B64(csrPem) });
        req.Headers.Add("OTP", otp);
        return await CsidAsync(req, "compliance CSID", ct);
    }

    public async Task<ZatcaCsidResponse> RequestProductionCsidAsync(string environment, string complianceToken, string complianceSecret, string complianceRequestId, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, Url(environment, "production/csids"), new { compliance_request_id = complianceRequestId });
        req.Headers.Authorization = Basic(complianceToken, complianceSecret);
        return await CsidAsync(req, "production CSID", ct);
    }

    public async Task<ZatcaCsidResponse> RenewProductionCsidAsync(string environment, string token, string secret, string csrPem, string otp, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Patch, Url(environment, "production/csids"), new { csr = B64(csrPem) });
        req.Headers.Add("OTP", otp);
        req.Headers.Authorization = Basic(token, secret);
        return await CsidAsync(req, "production CSID renewal", ct);
    }

    public Task<ZatcaApiResult> ComplianceCheckAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct) =>
        SubmitAsync(Url(environment, "compliance/invoices"), token, secret, doc, uuid, clearance: null, ct);

    public Task<ZatcaApiResult> ReportAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct) =>
        SubmitAsync(Url(environment, "invoices/reporting/single"), token, secret, doc, uuid, clearance: false, ct);

    public Task<ZatcaApiResult> ClearAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct) =>
        SubmitAsync(Url(environment, "invoices/clearance/single"), token, secret, doc, uuid, clearance: true, ct);

    private async Task<ZatcaApiResult> SubmitAsync(Uri url, string token, string secret, ZatcaSignedDocument doc, Guid uuid, bool? clearance, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, url, new { invoiceHash = doc.InvoiceHash, uuid = uuid.ToString("D"), invoice = B64(doc.Xml) });
        req.Headers.Authorization = Basic(token, secret);
        // Clearance-Status 1 asks for clearance; reporting sends 0. Compliance checks take the invoice kind from the XML.
        if (clearance is not null) req.Headers.Add("Clearance-Status", clearance.Value ? "1" : "0");

        HttpResponseMessage res;
        try
        {
            res = await http.SendAsync(req, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("ZATCA could not be reached at {Path}: {Error}", url.AbsolutePath, ex.Message);
            return new ZatcaApiResult(0, null, [], null, ex.Message);
        }
        using (res)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            var parsed = TryParse<SubmitBody>(body);
            var messages = new List<ZatcaMessage>();
            if (parsed?.ValidationResults is { } v)
            {
                messages.AddRange((v.ErrorMessages ?? []).Select(m => new ZatcaMessage("ERROR", m.Code ?? "", m.Message ?? "")));
                messages.AddRange((v.WarningMessages ?? []).Select(m => new ZatcaMessage("WARNING", m.Code ?? "", m.Message ?? "")));
            }
            var status = parsed?.ClearanceStatus ?? parsed?.ReportingStatus ?? parsed?.ValidationResults?.Status;
            var code = (int)res.StatusCode;
            if (code >= 400 && messages.Count == 0)
                log.LogWarning("ZATCA answered {Status} at {Path}", code, url.AbsolutePath);
            return new ZatcaApiResult(code, status, messages, parsed?.ClearedInvoice,
                code >= 400 && messages.Count == 0 ? Truncate(body, 500) : null);
        }
    }

    private async Task<ZatcaCsidResponse> CsidAsync(HttpRequestMessage req, string what, CancellationToken ct)
    {
        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new ZatcaApiException($"ZATCA could not be reached for the {what}: {ex.Message}", 0);
        }
        using (res)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            var parsed = TryParse<CsidBody>(body);
            if (res.IsSuccessStatusCode && parsed?.BinarySecurityToken is { Length: > 0 } token && parsed.Secret is { Length: > 0 } secret)
                return new ZatcaCsidResponse(parsed.RequestId?.ToString() ?? "", token, secret, parsed.DispositionMessage);

            var reason = parsed?.Errors is { Count: > 0 } errs
                ? string.Join("; ", errs.Select(e => string.IsNullOrWhiteSpace(e.Code) ? e.Message : $"{e.Code}: {e.Message}"))
                : string.IsNullOrWhiteSpace(body) ? res.ReasonPhrase : Truncate(body, 300);
            log.LogWarning("ZATCA refused the {What} with {Status}: {Reason}", what, (int)res.StatusCode, reason);
            throw new ZatcaApiException($"ZATCA refused the {what} ({(int)res.StatusCode}): {reason}", (int)res.StatusCode);
        }
    }

    private static HttpRequestMessage Request(HttpMethod method, Uri url, object body)
    {
        var req = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) };
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.Add("Accept-Language", "en");
        req.Headers.Add("Accept-Version", "V2");
        return req;
    }

    private static AuthenticationHeaderValue Basic(string token, string secret) =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{token}:{secret}")));

    private static string B64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];

    private static T? TryParse<T>(string body) where T : class
    {
        if (string.IsNullOrWhiteSpace(body) || body.TrimStart()[0] != '{') return null;
        try { return JsonSerializer.Deserialize<T>(body, Json); }
        catch (JsonException) { return null; }
    }

    private sealed class CsidBody
    {
        [JsonPropertyName("requestID")] public JsonElement? RequestIdRaw { get; set; }
        [JsonIgnore] public string? RequestId => RequestIdRaw is { } e ? e.ToString() : null;
        public string? DispositionMessage { get; set; }
        public string? BinarySecurityToken { get; set; }
        public string? Secret { get; set; }
        [JsonConverter(typeof(ErrorsConverter))] public List<ApiMessage>? Errors { get; set; }
    }

    private sealed class SubmitBody
    {
        public ValidationBody? ValidationResults { get; set; }
        public string? ReportingStatus { get; set; }
        public string? ClearanceStatus { get; set; }
        public string? ClearedInvoice { get; set; }
    }

    private sealed class ValidationBody
    {
        public List<ApiMessage>? WarningMessages { get; set; }
        public List<ApiMessage>? ErrorMessages { get; set; }
        public string? Status { get; set; }
    }

    private sealed class ApiMessage
    {
        public string? Code { get; set; }
        public string? Message { get; set; }
    }

    /// <summary>"errors" comes back as a list of objects, a list of strings or null depending on the endpoint.</summary>
    private sealed class ErrorsConverter : JsonConverter<List<ApiMessage>?>
    {
        public override List<ApiMessage>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions o)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            return doc.RootElement.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Object
                ? new ApiMessage
                {
                    Code = e.TryGetProperty("code", out var c) ? c.ToString() : null,
                    Message = e.TryGetProperty("message", out var m) ? m.ToString() : null,
                }
                : new ApiMessage { Message = e.ToString() }).ToList();
        }
        public override void Write(Utf8JsonWriter writer, List<ApiMessage>? value, JsonSerializerOptions o) => throw new NotSupportedException();
    }
}
