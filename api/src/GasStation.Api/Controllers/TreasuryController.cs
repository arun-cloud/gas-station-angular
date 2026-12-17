using GasStation.Api.Infrastructure;
using GasStation.Application.Common;
using GasStation.Application.Purchasing;
using GasStation.Application.Treasury;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/bank-accounts")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class BankAccountsController(IBankService bank) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<BankAccountDto>> List([FromQuery] Guid branchId, CancellationToken ct) => bank.ListAsync(branchId, ct);

    /// <summary>Only the owner opens or edits bank accounts.</summary>
    [HttpPost, Authorize(Policy = Policies.AdminOnly)]
    public Task<BankAccountDto> Create(CreateBankAccountRequest request, CancellationToken ct) => bank.CreateAsync(request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.AdminOnly)]
    public Task<BankAccountDto> Update(Guid id, UpdateBankAccountRequest request, CancellationToken ct) => bank.UpdateAsync(id, request, ct);

    [HttpGet("{id:guid}/entries")]
    public Task<BankBookDto> Book(Guid id, [FromQuery] BankEntryQuery query, CancellationToken ct) => bank.GetBookAsync(id, query, ct);

    /// <summary>Card settlements, cash withdrawals, bank charges and other money, entered from the statement.</summary>
    [HttpPost("{id:guid}/entries")]
    public Task<BankEntryDto> Record(Guid id, RecordBankEntryRequest request, CancellationToken ct) => bank.RecordAsync(id, request, ct);
}

[ApiController]
[Route("api/branch-transfers")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class BranchTransfersController(IBranchTransferService transfers) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<BranchTransferDto>> List([FromQuery] BranchTransferQuery query, CancellationToken ct) => transfers.ListAsync(query, ct);

    /// <summary>Cash and bank per branch, and what the branches owe one another.</summary>
    [HttpGet("position")]
    public Task<MoneyPositionDto> Position(CancellationToken ct) => transfers.PositionAsync(ct);

    /// <summary>Branches a transfer can go to, with their bank accounts.</summary>
    [HttpGet("destinations")]
    public Task<IReadOnlyList<TransferDestinationDto>> Destinations(CancellationToken ct) => transfers.DestinationsAsync(ct);

    [HttpGet("{id:guid}")]
    public Task<BranchTransferDto> Get(Guid id, CancellationToken ct) => transfers.GetAsync(id, ct);

    /// <summary>The owner's transfers are booked at once; a manager's wait for approval.</summary>
    [HttpPost]
    public async Task<ActionResult<BranchTransferDto>> Create(CreateBranchTransferRequest request, CancellationToken ct)
    {
        var t = await transfers.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = t.Id }, t);
    }

    [HttpPost("{id:guid}/approve"), Authorize(Policy = Policies.AdminOnly)]
    public Task<BranchTransferDto> Approve(Guid id, CancellationToken ct) => transfers.ApproveAsync(id, ct);

    [HttpPost("{id:guid}/reject"), Authorize(Policy = Policies.AdminOnly)]
    public Task<BranchTransferDto> Reject(Guid id, ReasonRequest request, CancellationToken ct) => transfers.RejectAsync(id, request.Reason, ct);

    /// <summary>The person who entered a pending transfer withdraws it.</summary>
    [HttpPost("{id:guid}/cancel")]
    public Task<BranchTransferDto> Cancel(Guid id, CancellationToken ct) => transfers.CancelAsync(id, ct);
}
