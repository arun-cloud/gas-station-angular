using GasStation.Api.Infrastructure;
using GasStation.Application.Common;
using GasStation.Application.Users;
using GasStation.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

public sealed record SetUserStatusRequest(UserStatus Status);

[ApiController]
[Route("api/users")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class UsersController(IUserAdminService users) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<UserListItemDto>> List([FromQuery] UserQuery query, CancellationToken ct) => users.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<UserListItemDto> Get(Guid id, CancellationToken ct) => users.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<UserListItemDto>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var user = await users.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = user.Id }, user);
    }

    [HttpPut("{id:guid}")]
    public Task<UserListItemDto> Update(Guid id, UpdateUserRequest request, CancellationToken ct) => users.UpdateAsync(id, request, ct);

    [HttpPost("{id:guid}/approve")]
    public Task<UserListItemDto> Approve(Guid id, ApproveUserRequest request, CancellationToken ct) => users.ApproveAsync(id, request, ct);

    [HttpPut("{id:guid}/status")]
    public Task<UserListItemDto> SetStatus(Guid id, SetUserStatusRequest request, CancellationToken ct) =>
        users.SetStatusAsync(id, request.Status, ct);
}
