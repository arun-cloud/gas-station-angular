using GasStation.Api.Infrastructure;
using GasStation.Application.Common;
using GasStation.Application.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/sales")]
[Authorize]
public sealed class SalesController(ISalesService sales) : ControllerBase
{
    /// <summary>Records a sale. Safe to retry with the same clientReference: the first sale is returned.</summary>
    [HttpPost]
    public Task<SaleDto> Create(CreateSaleRequest request, CancellationToken ct) => sales.CreateAsync(request, ct);

    [HttpGet]
    public Task<PagedResult<SaleListItemDto>> List([FromQuery] SaleQuery query, CancellationToken ct) => sales.ListAsync(query, ct);

    [HttpGet("summary")]
    public Task<SalesSummaryDto> Summary([FromQuery] Guid branchId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        sales.SummaryAsync(branchId, from, to, ct);

    [HttpGet("{id:guid}")]
    public Task<SaleDto> Get(Guid id, CancellationToken ct) => sales.GetAsync(id, ct);

    [HttpPost("{id:guid}/void"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<SaleDto> Void(Guid id, VoidSaleRequest request, CancellationToken ct) => sales.VoidAsync(id, request, ct);
}
