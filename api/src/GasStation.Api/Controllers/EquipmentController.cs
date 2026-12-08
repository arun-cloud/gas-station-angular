using GasStation.Api.Infrastructure;
using GasStation.Application.Equipment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/fuel-products")]
[Authorize]
public sealed class FuelProductsController(IFuelProductService fuels) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<FuelProductDto>> List([FromQuery] bool includeInactive, CancellationToken ct) => fuels.ListAsync(includeInactive, ct);

    [HttpPost, Authorize(Policy = Policies.AdminOnly)]
    public Task<FuelProductDto> Create(SaveFuelProductRequest request, CancellationToken ct) => fuels.CreateAsync(request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.AdminOnly)]
    public Task<FuelProductDto> Update(Guid id, SaveFuelProductRequest request, CancellationToken ct) => fuels.UpdateAsync(id, request, ct);

    [HttpPut("{id:guid}/active"), Authorize(Policy = Policies.AdminOnly)]
    public Task<FuelProductDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct) => fuels.SetActiveAsync(id, request.IsActive, ct);
}

[ApiController]
[Route("api/tanks")]
[Authorize]
public sealed class TanksController(ITankService tanks) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<TankDto>> List([FromQuery] Guid branchId, [FromQuery] bool includeInactive, CancellationToken ct) =>
        tanks.ListAsync(branchId, includeInactive, ct);

    [HttpPost, Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<TankDto> Create(CreateTankRequest request, CancellationToken ct) => tanks.CreateAsync(request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<TankDto> Update(Guid id, UpdateTankRequest request, CancellationToken ct) => tanks.UpdateAsync(id, request, ct);

    [HttpPut("{id:guid}/active"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<TankDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct) => tanks.SetActiveAsync(id, request.IsActive, ct);
}

[ApiController]
[Route("api/dispensers")]
[Authorize]
public sealed class DispensersController(IDispenserService dispensers) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<DispenserDto>> List([FromQuery] Guid branchId, [FromQuery] bool includeInactive, CancellationToken ct) =>
        dispensers.ListAsync(branchId, includeInactive, ct);

    [HttpPost, Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<DispenserDto> Create(SaveDispenserRequest request, CancellationToken ct) => dispensers.CreateAsync(request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<DispenserDto> Update(Guid id, SaveDispenserRequest request, CancellationToken ct) => dispensers.UpdateAsync(id, request, ct);

    /// <summary>Cashiers may flag a pump as out of order; only managers change its active flag.</summary>
    [HttpPut("{id:guid}/status")]
    public Task<DispenserDto> SetStatus(Guid id, SetDispenserStatusRequest request, CancellationToken ct) =>
        dispensers.SetStatusAsync(id, request.Status, ct);

    [HttpPut("{id:guid}/active"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<DispenserDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct) =>
        dispensers.SetActiveAsync(id, request.IsActive, ct);

    [HttpPost("{id:guid}/nozzles"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<DispenserDto> AddNozzle(Guid id, SaveNozzleRequest request, CancellationToken ct) => dispensers.AddNozzleAsync(id, request, ct);

    [HttpPut("nozzles/{nozzleId:guid}"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<DispenserDto> UpdateNozzle(Guid nozzleId, UpdateNozzleRequest request, CancellationToken ct) =>
        dispensers.UpdateNozzleAsync(nozzleId, request, ct);

    [HttpPut("nozzles/{nozzleId:guid}/active"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<DispenserDto> SetNozzleActive(Guid nozzleId, SetActiveRequest request, CancellationToken ct) =>
        dispensers.SetNozzleActiveAsync(nozzleId, request.IsActive, ct);
}
