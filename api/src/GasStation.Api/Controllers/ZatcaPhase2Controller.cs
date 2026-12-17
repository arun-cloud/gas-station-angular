using System.Text;
using GasStation.Api.Infrastructure;
using GasStation.Application.Common;
using GasStation.Application.Zatca.Phase2;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

/// <summary>ZATCA phase 2 onboarding (admins). Keys and CSID secrets never leave the server.</summary>
[ApiController]
[Route("api/zatca/units")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class ZatcaUnitsController(IZatcaOnboardingService onboarding) : ControllerBase
{
    /// <summary>Phase 2 settings and every active branch with its unit and what still blocks onboarding.</summary>
    [HttpGet]
    public Task<ZatcaSetupDto> Setup(CancellationToken ct) => onboarding.GetSetupAsync(ct);

    /// <summary>Step 1: create the unit's key pair and CSR for a branch.</summary>
    [HttpPost]
    public Task<ZatcaDeviceDto> Start(StartOnboardingRequest request, CancellationToken ct) => onboarding.StartAsync(request, ct);

    /// <summary>Step 2: with the OTP from the Fatoora portal, get the compliance CSID, pass the compliance checks and get the production CSID.</summary>
    [HttpPost("{id:guid}/onboard")]
    public Task<ZatcaDeviceDto> Onboard(Guid id, OtpRequest request, CancellationToken ct) => onboarding.OnboardAsync(id, request, ct);

    /// <summary>Renew the production CSID (new key) with a fresh OTP, before the certificate expires.</summary>
    [HttpPost("{id:guid}/renew")]
    public Task<ZatcaDeviceDto> Renew(Guid id, OtpRequest request, CancellationToken ct) => onboarding.RenewAsync(id, request, ct);

    [HttpPost("{id:guid}/retire")]
    public Task<ZatcaDeviceDto> Retire(Guid id, CancellationToken ct) => onboarding.RetireAsync(id, ct);
}

/// <summary>Signed e-invoices and their reporting or clearance status (managers and admins).</summary>
[ApiController]
[Route("api/zatca/documents")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class ZatcaDocumentsController(IZatcaDocumentService documents) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<ZatcaDocumentDto>> List([FromQuery] ZatcaDocumentQuery query, CancellationToken ct) => documents.ListAsync(query, ct);

    /// <summary>The signed XML (for a cleared standard invoice, the one ZATCA returned).</summary>
    [HttpGet("{id:guid}/xml")]
    public async Task<IActionResult> Xml(Guid id, CancellationToken ct)
    {
        var x = await documents.GetXmlAsync(id, ct);
        return File(Encoding.UTF8.GetBytes(x.Xml), "application/xml", x.FileName);
    }

    /// <summary>Send a pending document now instead of waiting for the next retry.</summary>
    [HttpPost("{id:guid}/retry")]
    public Task<ZatcaDocumentDto> Retry(Guid id, CancellationToken ct) => documents.RetryAsync(id, ct);
}
