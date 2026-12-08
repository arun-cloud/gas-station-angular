using GasStation.Api.Infrastructure;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

public sealed record SetActiveRequest(bool IsActive);

[ApiController]
[Route("api/branches")]
[Authorize]
public sealed class BranchesController(IBranchService branches) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<BranchDto>> List([FromQuery] BranchQuery query, CancellationToken ct) => branches.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<BranchDto> Get(Guid id, CancellationToken ct) => branches.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<BranchDto>> Create(SaveBranchRequest request, CancellationToken ct)
    {
        var branch = await branches.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = branch.Id }, branch);
    }

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.AdminOnly)]
    public Task<BranchDto> Update(Guid id, SaveBranchRequest request, CancellationToken ct) => branches.UpdateAsync(id, request, ct);

    [HttpPut("{id:guid}/active"), Authorize(Policy = Policies.AdminOnly)]
    public Task<BranchDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct) =>
        branches.SetActiveAsync(id, request.IsActive, ct);
}
