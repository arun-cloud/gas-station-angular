using GasStation.Api.Infrastructure;
using GasStation.Application.Cash;
using GasStation.Application.Common;
using GasStation.Application.Maintenance;
using GasStation.Application.Shifts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/shifts")]
[Authorize]
public sealed class ShiftsController(IShiftService shifts) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<ShiftListItemDto>> List([FromQuery] ShiftQuery query, CancellationToken ct) => shifts.ListAsync(query, ct);

    /// <summary>The open shift, or 204 when none is open.</summary>
    [HttpGet("current")]
    public async Task<IActionResult> Current([FromQuery] Guid branchId, CancellationToken ct) =>
        await shifts.GetCurrentAsync(branchId, ct) is { } s ? Ok(s) : NoContent();

    [HttpGet("{id:guid}")]
    public Task<ShiftDto> Get(Guid id, CancellationToken ct) => shifts.GetAsync(id, ct);

    [HttpPost]
    public Task<ShiftDto> Open(OpenShiftRequest request, CancellationToken ct) => shifts.OpenAsync(request, ct);

    [HttpPut("{id:guid}/readings")]
    public Task<ShiftDto> SaveReadings(Guid id, SaveReadingsRequest request, CancellationToken ct) => shifts.SaveReadingsAsync(id, request, ct);

    [HttpPost("{id:guid}/drops")]
    public Task<ShiftDto> Drop(Guid id, CashDropRequest request, CancellationToken ct) => shifts.DropAsync(id, request, ct);

    [HttpPost("{id:guid}/close")]
    public Task<ShiftDto> Close(Guid id, CloseShiftRequest request, CancellationToken ct) => shifts.CloseAsync(id, request, ct);
}

[ApiController]
[Route("api/cash")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class CashController(ICashService cash) : ControllerBase
{
    [HttpGet("safe")]
    public Task<SafeDto> Safe([FromQuery] SafeQuery query, CancellationToken ct) => cash.GetSafeAsync(query, ct);

    [HttpPost("deposits")]
    public Task<CashMovementDto> Deposit(BankDepositRequest request, CancellationToken ct) => cash.DepositAsync(request, ct);

    [HttpPost("adjustments")]
    public Task<CashMovementDto> Adjust(SafeAdjustmentRequest request, CancellationToken ct) => cash.AdjustAsync(request, ct);
}

[ApiController]
[Route("api/maintenance")]
[Authorize]
public sealed class MaintenanceController(IMaintenanceService maintenance) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<MaintenanceLogDto>> List([FromQuery] MaintenanceQuery query, CancellationToken ct) => maintenance.ListAsync(query, ct);

    /// <summary>Any branch user can report a fault.</summary>
    [HttpPost]
    public Task<MaintenanceLogDto> Report(ReportFaultRequest request, CancellationToken ct) => maintenance.ReportAsync(request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<MaintenanceLogDto> Update(Guid id, UpdateFaultRequest request, CancellationToken ct) => maintenance.UpdateAsync(id, request, ct);
}
