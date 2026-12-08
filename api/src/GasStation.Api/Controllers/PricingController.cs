using GasStation.Api.Infrastructure;
using GasStation.Application.Calibration;
using GasStation.Application.Common;
using GasStation.Application.Pricing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/fuel-prices")]
[Authorize]
public sealed class FuelPricesController(IFuelPriceService prices) : ControllerBase
{
    [HttpGet("board")]
    public Task<IReadOnlyList<CurrentPriceDto>> Board([FromQuery] Guid branchId, CancellationToken ct) => prices.GetBoardAsync(branchId, ct);

    [HttpGet]
    public Task<PagedResult<FuelPriceDto>> History([FromQuery] FuelPriceQuery query, CancellationToken ct) => prices.HistoryAsync(query, ct);

    [HttpPost, Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<IReadOnlyList<FuelPriceDto>> Set(SetFuelPriceRequest request, CancellationToken ct) => prices.SetAsync(request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public async Task<IActionResult> DeleteScheduled(Guid id, CancellationToken ct)
    {
        await prices.DeleteScheduledAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/calibrations")]
[Authorize]
public sealed class CalibrationsController(ICalibrationService calibrations) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<CalibrationDto>> List([FromQuery] CalibrationQuery query, CancellationToken ct) => calibrations.ListAsync(query, ct);

    [HttpGet("due")]
    public Task<IReadOnlyList<CalibrationDueDto>> Due([FromQuery] Guid branchId, CancellationToken ct) => calibrations.DueAsync(branchId, ct);

    [HttpPost, Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<CalibrationDto> Record(RecordCalibrationRequest request, CancellationToken ct) => calibrations.RecordAsync(request, ct);
}
