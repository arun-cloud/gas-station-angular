using GasStation.Api.Infrastructure;
using GasStation.Application.Automation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

/// <summary>Morning report email and fuel order rules of a branch.</summary>
[ApiController]
[Route("api/automation")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class AutomationController(IMorningReportService reports) : ControllerBase
{
    [HttpGet]
    public Task<BranchAutomationDto> Get([FromQuery] Guid branchId, CancellationToken ct) => reports.GetAsync(branchId, ct);

    /// <summary>Owner only: the addresses receive the branch's money figures.</summary>
    [HttpPut, Authorize(Policy = Policies.AdminOnly)]
    public Task<BranchAutomationDto> Save(SaveBranchAutomationRequest request, CancellationToken ct) => reports.SaveAsync(request, ct);

    /// <summary>Send the last finished day's report to the saved addresses now.</summary>
    [HttpPost("test-email"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Test([FromQuery] Guid branchId, CancellationToken ct)
    {
        await reports.SendTestAsync(branchId, ct);
        return NoContent();
    }
}
