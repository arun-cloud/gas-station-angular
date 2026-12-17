using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Cash;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Purchasing;
using GasStation.Application.Stock;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;

namespace GasStation.Tests;

public sealed class Phase6Tests : ApiTestBase
{
    private HttpClient _admin = null!;
    private Guid _branch;
    private Guid _tank;
    private Guid _g91;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        _g91 = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91").Id;
        _tank = (await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 1, _g91, 40000, 5000, 10000), Json.Options))).Id;
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private static SaveSupplierRequest Supplier(string code, string? vat = "300000000000003") =>
        new(code, $"Supplier {code}", null, vat, "Fahad", "0500000000", "ap@supplier.test", null, 30, true);

    private async Task<SupplierDto> CreateSupplierAsync(string code) =>
        await Read<SupplierDto>(await _admin.PostAsJsonAsync("/api/suppliers", Supplier(code), Json.Options));

    private async Task<decimal> SafeAsync() =>
        (await _admin.GetFromJsonAsync<SafeDto>($"/api/cash/safe?branchId={_branch}", Json.Options))!.Balance;

    [Fact]
    public async Task Suppliers_are_validated_unique_and_for_managers_only()
    {
        var s = await CreateSupplierAsync("aramco");
        Assert.Equal("ARAMCO", s.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsJsonAsync("/api/suppliers", Supplier("ARAMCO"), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/suppliers", Supplier("X1", "123"), Json.Options)).StatusCode);

        var updated = await Read<SupplierDto>(await _admin.PutAsJsonAsync($"/api/suppliers/{s.Id}", Supplier("ARAMCO") with { PaymentTermsDays = 45, IsActive = false }, Json.Options));
        Assert.Equal(45, updated.PaymentTermsDays);
        Assert.False(updated.IsActive);

        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("C", "c6@test.local", "Cashier123", null, UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        var cashier = await Factory.CreateClientAsAsync("c6@test.local", "Cashier123");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/suppliers")).StatusCode);
    }

    [Fact]
    public async Task Deliveries_fill_purchase_orders()
    {
        var s = await CreateSupplierAsync("NAFT");
        var po = await Read<PurchaseOrderDto>(await _admin.PostAsJsonAsync("/api/purchase-orders",
            new CreatePurchaseOrderRequest(_branch, s.Id, null, null, [new PurchaseOrderLineRequest(_g91, 10000, 2.0m)]), Json.Options));
        Assert.StartsWith("PO-MAIN-", po.Number);
        Assert.EndsWith("-0001", po.Number);
        Assert.Equal(23000m, po.Total);
        Assert.Equal(PurchaseOrderStatus.Open, po.Status);

        var d = await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries",
            new ReceiveDeliveryRequest(_tank, null, "DN-61", 5000, 5000, null, null, null, null, null, po.Id), Json.Options));
        Assert.Equal(s.Id, d.SupplierId);
        Assert.Equal(s.Name, d.SupplierName);
        Assert.Equal(2.0m, d.UnitCost);

        po = await _admin.GetFromJsonAsync<PurchaseOrderDto>($"/api/purchase-orders/{po.Id}", Json.Options);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, po!.Status);
        Assert.Equal(5000m, po.Lines.Single().ReceivedLitres);
        Assert.Single(po.Deliveries);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync($"/api/purchase-orders/{po.Id}/cancel", new ReasonRequest("x"), Json.Options)).StatusCode);

        // Close short, after which the order takes no more fuel.
        po = await Read<PurchaseOrderDto>(await _admin.PostAsync($"/api/purchase-orders/{po.Id}/complete", null));
        Assert.Equal(PurchaseOrderStatus.Received, po.Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/stock/deliveries",
            new ReceiveDeliveryRequest(_tank, null, "DN-62", 1000, 1000, null, null, null, null, null, po.Id), Json.Options)).StatusCode);

        var second = await Read<PurchaseOrderDto>(await _admin.PostAsJsonAsync("/api/purchase-orders",
            new CreatePurchaseOrderRequest(_branch, s.Id, null, null, [new PurchaseOrderLineRequest(_g91, 3000, 2.1m)]), Json.Options));
        Assert.EndsWith("-0002", second.Number);
        // Receiving 98% or more of the line counts as received.
        await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries",
            new ReceiveDeliveryRequest(_tank, null, "DN-63", 3000, 2950, null, null, null, null, null, second.Id), Json.Options));
        Assert.Equal(PurchaseOrderStatus.Received, (await _admin.GetFromJsonAsync<PurchaseOrderDto>($"/api/purchase-orders/{second.Id}", Json.Options))!.Status);

        var third = await Read<PurchaseOrderDto>(await _admin.PostAsJsonAsync("/api/purchase-orders",
            new CreatePurchaseOrderRequest(_branch, s.Id, null, null, [new PurchaseOrderLineRequest(_g91, 1000, 2.1m)]), Json.Options));
        Assert.Equal(PurchaseOrderStatus.Cancelled, (await Read<PurchaseOrderDto>(await _admin.PostAsJsonAsync($"/api/purchase-orders/{third.Id}/cancel", new ReasonRequest("Price changed"), Json.Options))).Status);
        var receivable = await _admin.GetFromJsonAsync<PagedResult<PurchaseOrderListItemDto>>($"/api/purchase-orders?branchId={_branch}&receivable=true", Json.Options);
        Assert.Empty(receivable!.Items);
    }

    [Fact]
    public async Task Supplier_invoices_are_paid_by_bank_or_from_the_safe()
    {
        var s = await CreateSupplierAsync("LUBE");
        var today = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
        var inv = await Read<SupplierInvoiceDto>(await _admin.PostAsJsonAsync("/api/supplier-invoices",
            new CreateSupplierInvoiceRequest(_branch, s.Id, null, "INV-100", today, null, 1000m, 150m, null), Json.Options));
        Assert.Equal(1150m, inv.Total);
        Assert.Equal(today.AddDays(30), inv.DueDate);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsJsonAsync("/api/supplier-invoices",
            new CreateSupplierInvoiceRequest(_branch, s.Id, null, "INV-100", today, null, 10m, 0m, null), Json.Options)).StatusCode);

        // A bank payment needs the account it left.
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync($"/api/supplier-invoices/{inv.Id}/payments",
            new PaySupplierInvoiceRequest(500m, "BANK_TRANSFER", null, "TRX-1", null), Json.Options)).StatusCode);
        var bank = await CreateBankAccountAsync(_admin, _branch);
        inv = await Read<SupplierInvoiceDto>(await _admin.PostAsJsonAsync($"/api/supplier-invoices/{inv.Id}/payments",
            new PaySupplierInvoiceRequest(500m, "BANK_TRANSFER", null, "TRX-1", null, bank), Json.Options));
        Assert.Equal(SupplierInvoiceStatus.PartiallyPaid, inv.Status);
        Assert.Equal(650m, inv.Balance);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync($"/api/supplier-invoices/{inv.Id}/payments",
            new PaySupplierInvoiceRequest(700m, "BANK_TRANSFER", null, null, null, bank), Json.Options)).StatusCode);
        // The safe is empty, so cash cannot be paid out yet.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync($"/api/supplier-invoices/{inv.Id}/payments",
            new PaySupplierInvoiceRequest(650m, "CASH", null, null, null), Json.Options)).StatusCode);

        (await _admin.PostAsJsonAsync("/api/cash/adjustments", new SafeAdjustmentRequest(_branch, 1000m, "Opening"), Json.Options)).EnsureSuccessStatusCode();
        inv = await Read<SupplierInvoiceDto>(await _admin.PostAsJsonAsync($"/api/supplier-invoices/{inv.Id}/payments",
            new PaySupplierInvoiceRequest(650m, "CASH", null, null, null), Json.Options));
        Assert.Equal(SupplierInvoiceStatus.Paid, inv.Status);
        Assert.Equal(2, inv.Payments.Count);
        Assert.Equal(350m, await SafeAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync($"/api/supplier-invoices/{inv.Id}/cancel", new ReasonRequest("x"), Json.Options)).StatusCode);

        // An old invoice is overdue and shows in the supplier's balance.
        await Read<SupplierInvoiceDto>(await _admin.PostAsJsonAsync("/api/supplier-invoices",
            new CreateSupplierInvoiceRequest(_branch, s.Id, null, "INV-090", today.AddDays(-60), null, 200m, 30m, null), Json.Options));
        var payables = await _admin.GetFromJsonAsync<PayablesDto>($"/api/supplier-invoices?branchId={_branch}&overdue=true", Json.Options);
        Assert.Single(payables!.Invoices.Items);
        Assert.Equal(230m, payables.Overdue);
        Assert.Equal(230m, payables.Outstanding);
        var supplier = await _admin.GetFromJsonAsync<SupplierDto>($"/api/suppliers/{s.Id}", Json.Options);
        Assert.Equal(230m, supplier!.Outstanding);
        Assert.Equal(230m, supplier.Overdue);
    }

    [Fact]
    public async Task Expenses_from_the_safe_move_cash_and_voids_put_it_back()
    {
        (await _admin.PostAsJsonAsync("/api/cash/adjustments", new SafeAdjustmentRequest(_branch, 500m, "Opening"), Json.Options)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "PARTY", null, "Cake", null, 50m, 0m, ExpensePaidFrom.Safe, null), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "UTILITIES", null, "Water bill", null, 900m, 0m, ExpensePaidFrom.Safe, null), Json.Options)).StatusCode);

        var e = await Read<ExpenseDto>(await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "maintenance", null, "Hose replaced", "Al Majdouie", 115m, 15m, ExpensePaidFrom.Safe, "R-9"), Json.Options));
        Assert.Equal(100m, e.NetAmount);
        Assert.Equal(385m, await SafeAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "UTILITIES", null, "Electricity", "SEC", 2300m, 300m, ExpensePaidFrom.Bank, null), Json.Options)).StatusCode);
        var bank = await CreateBankAccountAsync(_admin, _branch);
        await Read<ExpenseDto>(await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "UTILITIES", null, "Electricity", "SEC", 2300m, 300m, ExpensePaidFrom.Bank, null, bank), Json.Options));
        Assert.Equal(385m, await SafeAsync());

        var list = await _admin.GetFromJsonAsync<ExpensesDto>($"/api/expenses?branchId={_branch}", Json.Options);
        Assert.Equal(2415m, list!.Total);
        Assert.Equal("UTILITIES", list.ByCategory.First().CategoryCode);

        var voided = await Read<ExpenseDto>(await _admin.PostAsJsonAsync($"/api/expenses/{e.Id}/void", new ReasonRequest("Duplicate"), Json.Options));
        Assert.True(voided.IsVoided);
        Assert.Equal(500m, await SafeAsync());
        Assert.Equal(2300m, (await _admin.GetFromJsonAsync<ExpensesDto>($"/api/expenses?branchId={_branch}", Json.Options))!.Total);
    }
}
