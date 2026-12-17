using GasStation.Api.Infrastructure;
using GasStation.Application.Common;
using GasStation.Application.Purchasing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/suppliers")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class SuppliersController(ISupplierService suppliers, ISupplierPaymentService payments) : ControllerBase
{
    /// <summary>What is owed to the supplier per branch, its open bills and its latest payments.</summary>
    [HttpGet("{id:guid}/statement")]
    public Task<SupplierStatementDto> Statement(Guid id, CancellationToken ct) => payments.StatementAsync(id, ct);

    [HttpGet]
    public Task<PagedResult<SupplierDto>> List([FromQuery] SupplierQuery query, CancellationToken ct) => suppliers.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<SupplierDto> Get(Guid id, CancellationToken ct) => suppliers.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<SupplierDto>> Create(SaveSupplierRequest request, CancellationToken ct)
    {
        var s = await suppliers.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = s.Id }, s);
    }

    [HttpPut("{id:guid}")]
    public Task<SupplierDto> Update(Guid id, SaveSupplierRequest request, CancellationToken ct) => suppliers.UpdateAsync(id, request, ct);
}

[ApiController]
[Route("api/purchase-orders")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class PurchaseOrdersController(IPurchaseOrderService orders) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<PurchaseOrderListItemDto>> List([FromQuery] PurchaseOrderQuery query, CancellationToken ct) => orders.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<PurchaseOrderDto> Get(Guid id, CancellationToken ct) => orders.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<PurchaseOrderDto>> Create(CreatePurchaseOrderRequest request, CancellationToken ct)
    {
        var po = await orders.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = po.Id }, po);
    }

    [HttpPost("{id:guid}/cancel")]
    public Task<PurchaseOrderDto> Cancel(Guid id, ReasonRequest request, CancellationToken ct) => orders.CancelAsync(id, request, ct);

    /// <summary>Close a partly received order short: no more deliveries are expected.</summary>
    [HttpPost("{id:guid}/complete")]
    public Task<PurchaseOrderDto> Complete(Guid id, CancellationToken ct) => orders.CompleteAsync(id, ct);
}

[ApiController]
[Route("api/supplier-invoices")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class SupplierInvoicesController(ISupplierInvoiceService invoices) : ControllerBase
{
    [HttpGet]
    public Task<PayablesDto> List([FromQuery] SupplierInvoiceQuery query, CancellationToken ct) => invoices.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<SupplierInvoiceDto> Get(Guid id, CancellationToken ct) => invoices.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<SupplierInvoiceDto>> Create(CreateSupplierInvoiceRequest request, CancellationToken ct)
    {
        var i = await invoices.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = i.Id }, i);
    }

    [HttpPost("{id:guid}/payments")]
    public Task<SupplierInvoiceDto> Pay(Guid id, PaySupplierInvoiceRequest request, CancellationToken ct) => invoices.PayAsync(id, request, ct);

    [HttpPost("{id:guid}/cancel")]
    public Task<SupplierInvoiceDto> Cancel(Guid id, ReasonRequest request, CancellationToken ct) => invoices.CancelAsync(id, request, ct);
}

[ApiController]
[Route("api/supplier-payments")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class SupplierPaymentsController(ISupplierPaymentService payments) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public Task<SupplierPaymentDetailDto> Get(Guid id, CancellationToken ct) => payments.GetAsync(id, ct);

    /// <summary>One payment settling one or more bills of the supplier, in any branch the user can see.</summary>
    [HttpPost]
    public async Task<ActionResult<SupplierPaymentDetailDto>> Pay(PaySupplierRequest request, CancellationToken ct)
    {
        var p = await payments.PayAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = p.Id }, p);
    }
}

[ApiController]
[Route("api/expenses")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class ExpensesController(IExpenseService expenses) : ControllerBase
{
    [HttpGet]
    public Task<ExpensesDto> List([FromQuery] ExpenseQuery query, CancellationToken ct) => expenses.ListAsync(query, ct);

    [HttpPost]
    public Task<ExpenseDto> Create(CreateExpenseRequest request, CancellationToken ct) => expenses.CreateAsync(request, ct);

    [HttpPost("{id:guid}/void")]
    public Task<ExpenseDto> Void(Guid id, ReasonRequest request, CancellationToken ct) => expenses.VoidAsync(id, request, ct);
}
