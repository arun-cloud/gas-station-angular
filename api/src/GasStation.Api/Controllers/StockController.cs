using GasStation.Api.Infrastructure;
using GasStation.Application.Automation;
using GasStation.Application.Common;
using GasStation.Application.Reconciliation;
using GasStation.Application.Stock;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/stock")]
[Authorize]
public sealed class StockController(IStockService stock, IFuelOrderService orders) : ControllerBase
{
    /// <summary>What to order today for each fuel, by the owner's rules. Every branch user sees it.</summary>
    [HttpGet("orders")]
    public Task<FuelOrderPlanDto> Orders([FromQuery] Guid branchId, CancellationToken ct) => orders.PlanAsync(branchId, ct);

    /// <summary>Days until each tank reaches its reorder level, from the last four weeks of sales.</summary>
    [HttpGet("outlook")]
    public Task<IReadOnlyList<TankOutlookDto>> Outlook([FromQuery] Guid branchId, CancellationToken ct) => stock.OutlookAsync(branchId, ct);

    [HttpGet("dips")]
    public Task<PagedResult<TankDipDto>> Dips([FromQuery] StockQuery query, CancellationToken ct) => stock.ListDipsAsync(query, ct);

    /// <summary>Any branch user records a dip; only managers may reset book stock with it (checked in the service).</summary>
    [HttpPost("dips")]
    public Task<TankDipDto> RecordDip(RecordDipRequest request, CancellationToken ct) => stock.RecordDipAsync(request, ct);

    [HttpGet("deliveries")]
    public Task<PagedResult<FuelDeliveryDto>> Deliveries([FromQuery] StockQuery query, CancellationToken ct) => stock.ListDeliveriesAsync(query, ct);

    [HttpPost("deliveries"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<FuelDeliveryDto> Receive(ReceiveDeliveryRequest request, CancellationToken ct) => stock.ReceiveDeliveryAsync(request, ct);
}

[ApiController]
[Route("api/reconciliation")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class ReconciliationController(IReconciliationService recon) : ControllerBase
{
    [HttpGet("wet-stock")]
    public Task<IReadOnlyList<WetStockPeriodDto>> WetStock([FromQuery] Guid branchId, [FromQuery] Guid? tankId,
        [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) => recon.WetStockAsync(branchId, tankId, from, to, ct);

    [HttpGet("day")]
    public Task<DayReconciliationDto> Day([FromQuery] Guid branchId, [FromQuery] DateOnly? day, CancellationToken ct) => recon.DayAsync(branchId, day, ct);

    [HttpPost("day/close")]
    public Task<DayReconciliationDto> Close(CloseDayRequest request, CancellationToken ct) => recon.CloseDayAsync(request, ct);

    [HttpGet("closed-days")]
    public Task<PagedResult<DayCloseListItemDto>> ClosedDays([FromQuery] Guid branchId, [FromQuery] PageQuery page, CancellationToken ct) =>
        recon.ClosedDaysAsync(branchId, page, ct);
}
