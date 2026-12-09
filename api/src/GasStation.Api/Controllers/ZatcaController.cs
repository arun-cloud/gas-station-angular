using GasStation.Api.Infrastructure;
using GasStation.Application.Zatca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/zatca")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class ZatcaController(IZatcaMonitorService monitor) : ControllerBase
{
    /// <summary>E-invoicing compliance checks for a branch and date range.</summary>
    [HttpGet("compliance")]
    public Task<ZatcaComplianceDto> Compliance([FromQuery] ZatcaQuery query, CancellationToken ct) => monitor.CheckAsync(query, ct);
}
