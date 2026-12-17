using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Cash;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Application.Purchasing;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Stock;
using GasStation.Application.Treasury;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;

namespace GasStation.Tests;

/// <summary>Bank book, supplier payments over several bills, branch transfers and the days-left forecast.</summary>
public sealed class Phase10TreasuryTests : ApiTestBase
{
    private HttpClient _admin = null!;
    private Guid _main;
    private Guid _north;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _main = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        _north = (await Read<BranchDto>(await _admin.PostAsJsonAsync("/api/branches",
            new SaveBranchRequest("NORTH", "North station", null, null, "Riyadh", null), Json.Options))).Id;
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private async Task<decimal> SafeAsync(Guid branch) =>
        (await _admin.GetFromJsonAsync<SafeDto>($"/api/cash/safe?branchId={branch}", Json.Options))!.Balance;

    private async Task FundSafeAsync(Guid branch, decimal amount) =>
        (await _admin.PostAsJsonAsync("/api/cash/adjustments", new SafeAdjustmentRequest(branch, amount, "Opening"), Json.Options)).EnsureSuccessStatusCode();

    private async Task<BankBookDto> BookAsync(Guid account) =>
        (await _admin.GetFromJsonAsync<BankBookDto>($"/api/bank-accounts/{account}/entries", Json.Options))!;

    private async Task<HttpClient> ManagerAsync(string email, params Guid[] branches)
    {
        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("M", email, "Manager123", null, UserRole.Manager, branches), Json.Options)).EnsureSuccessStatusCode();
        return await Factory.CreateClientAsAsync(email, "Manager123");
    }

    private async Task<SupplierInvoiceDto> BillAsync(Guid branch, Guid supplier, string number, decimal net) =>
        await Read<SupplierInvoiceDto>(await _admin.PostAsJsonAsync("/api/supplier-invoices",
            new CreateSupplierInvoiceRequest(branch, supplier, null, number, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), null, net, 0m, null), Json.Options));

    [Fact]
    public async Task Bank_accounts_track_deposits_entries_and_withdrawals()
    {
        var manager = await ManagerAsync("m10a@test.local", _main);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/bank-accounts",
            new CreateBankAccountRequest(_main, "SNB", "SNB", null, 0m, null), Json.Options)).StatusCode);

        var bank = await CreateBankAccountAsync(_admin, _main, opening: 10_000m);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsJsonAsync("/api/bank-accounts",
            new CreateBankAccountRequest(_main, "Al Rajhi", "Rajhi current", null, 0m, null), Json.Options)).StatusCode);

        await FundSafeAsync(_main, 2_000m);
        await Read<CashMovementDto>(await manager.PostAsJsonAsync("/api/cash/deposits", new BankDepositRequest(_main, bank, 1_500m, "DS-9", null, null), Json.Options));
        Assert.Equal(500m, await SafeAsync(_main));

        // Card settlement in, bank charge out, cash drawn back into the safe.
        await Read<BankEntryDto>(await manager.PostAsJsonAsync($"/api/bank-accounts/{bank}/entries",
            new RecordBankEntryRequest(BankEntryKind.CardSettlement, 3_000m, null, "MADA-1", null), Json.Options));
        await Read<BankEntryDto>(await manager.PostAsJsonAsync($"/api/bank-accounts/{bank}/entries",
            new RecordBankEntryRequest(BankEntryKind.BankCharge, 25m, null, null, null), Json.Options));
        var w = await Read<BankEntryDto>(await manager.PostAsJsonAsync($"/api/bank-accounts/{bank}/entries",
            new RecordBankEntryRequest(BankEntryKind.Withdrawal, 400m, null, "CHQ-1", null), Json.Options));
        Assert.Equal(-400m, w.Amount);
        Assert.Equal(900m, await SafeAsync(_main));
        // Deposits and payments are not entered by hand.
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/bank-accounts/{bank}/entries",
            new RecordBankEntryRequest(BankEntryKind.Deposit, 1m, null, null, null), Json.Options)).StatusCode);

        var book = await BookAsync(bank);
        Assert.Equal(10_000m + 1_500m + 3_000m - 25m - 400m, book.Account.Balance);
        Assert.Equal(4_500m, book.InThisMonth);
        Assert.Equal(425m, book.OutThisMonth);
        Assert.Equal(5, book.Entries.TotalCount);

        // A deposit into another branch's account is refused.
        var northBank = await CreateBankAccountAsync(_admin, _north);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/cash/deposits",
            new BankDepositRequest(_main, northBank, 10m, "DS-10", null, null), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/bank-accounts?branchId={_north}")).StatusCode);
    }

    [Fact]
    public async Task One_payment_settles_several_bills_and_other_branches_owe_the_payer()
    {
        var s = await Read<SupplierDto>(await _admin.PostAsJsonAsync("/api/suppliers",
            new SaveSupplierRequest("ARAMCO", "Aramco", null, null, null, null, null, null, 30, true), Json.Options));
        var a = await BillAsync(_main, s.Id, "A-1", 1_000m);
        var b = await BillAsync(_main, s.Id, "A-2", 2_000m);
        var c = await BillAsync(_north, s.Id, "N-1", 4_000m);
        var bank = await CreateBankAccountAsync(_admin, _main, opening: 50_000m);

        // Too much against a bill, or no bank account for a transfer, is refused.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/supplier-payments",
            new PaySupplierRequest(s.Id, _main, "BANK_TRANSFER", bank, null, null, null, [new(a.Id, 1_000.01m)]), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/supplier-payments",
            new PaySupplierRequest(s.Id, _main, "BANK_TRANSFER", null, null, null, null, [new(a.Id, 10m)]), Json.Options)).StatusCode);

        // MAIN pays its two bills in full and part of NORTH's.
        var pay = await Read<SupplierPaymentDetailDto>(await _admin.PostAsJsonAsync("/api/supplier-payments",
            new PaySupplierRequest(s.Id, _main, "BANK_TRANSFER", bank, null, "TRX-77", null,
                [new(a.Id, 1_000m), new(b.Id, 2_000m), new(c.Id, 1_500m)]), Json.Options));
        Assert.Equal(4_500m, pay.Amount);
        Assert.Equal(3, pay.Allocations.Count);
        var transfer = Assert.Single(pay.TransferNumbers);
        Assert.Equal(50_000m - 4_500m, (await BookAsync(bank)).Account.Balance);

        var statement = (await _admin.GetFromJsonAsync<SupplierStatementDto>($"/api/suppliers/{s.Id}/statement", Json.Options))!;
        var open = Assert.Single(statement.OpenBills);
        Assert.Equal("N-1", open.InvoiceNumber);
        Assert.Equal(2_500m, open.Balance);
        var north = Assert.Single(statement.Branches);
        Assert.Equal(_north, north.BranchId);
        Assert.Equal(2_500m, north.Outstanding);
        Assert.Equal(1_500m, Assert.Single(Assert.Single(statement.Payments).Allocations, x => x.InvoiceId == c.Id).Amount);

        var bill = (await _admin.GetFromJsonAsync<SupplierInvoiceDto>($"/api/supplier-invoices/{c.Id}", Json.Options))!;
        Assert.Equal(SupplierInvoiceStatus.PartiallyPaid, bill.Status);
        var part = Assert.Single(bill.Payments);
        Assert.Equal(1_500m, part.Amount);
        Assert.Equal(4_500m, part.PaymentTotal);
        Assert.Equal(_main, part.PaidByBranchId);

        // NORTH now owes MAIN what MAIN paid for it; the transfer was booked without approval.
        var position = (await _admin.GetFromJsonAsync<MoneyPositionDto>("/api/branch-transfers/position", Json.Options))!;
        var debt = Assert.Single(position.Debts);
        Assert.Equal(_north, debt.Debtor.Id);
        Assert.Equal(_main, debt.Creditor.Id);
        Assert.Equal(1_500m, debt.Amount);
        var list = (await _admin.GetFromJsonAsync<PagedResult<BranchTransferDto>>("/api/branch-transfers", Json.Options))!;
        var t = Assert.Single(list.Items);
        Assert.Equal(transfer, t.Number);
        Assert.Equal(BranchTransferKind.BillPayment, t.Kind);
        Assert.Equal(BranchTransferStatus.Approved, t.Status);

        // A manager of MAIN only cannot pay NORTH's bill.
        var manager = await ManagerAsync("m10b@test.local", _main);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/supplier-payments",
            new PaySupplierRequest(s.Id, _main, "BANK_TRANSFER", bank, null, null, null, [new(c.Id, 100m)]), Json.Options)).StatusCode);
    }

    [Fact]
    public async Task A_managers_transfer_waits_for_the_owner_and_moves_the_safes_when_approved()
    {
        await FundSafeAsync(_main, 5_000m);
        var manager = await ManagerAsync("m10c@test.local", _main);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await manager.PostAsJsonAsync("/api/branch-transfers",
            new CreateBranchTransferRequest(_main, _north, 6_000m, null, null, null, null, null), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/branch-transfers",
            new CreateBranchTransferRequest(_main, _main, 10m, null, null, null, null, null), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/branch-transfers",
            new CreateBranchTransferRequest(_north, _main, 10m, null, null, null, null, null), Json.Options)).StatusCode);

        var t = await Read<BranchTransferDto>(await manager.PostAsJsonAsync("/api/branch-transfers",
            new CreateBranchTransferRequest(_main, _north, 2_000m, null, null, null, "BAG-4", "Float for north"), Json.Options));
        Assert.Equal(BranchTransferStatus.Pending, t.Status);
        Assert.False(t.CanDecide);
        Assert.True(t.CanCancel);
        Assert.Equal(5_000m, await SafeAsync(_main));
        Assert.Equal(1, (await _admin.GetFromJsonAsync<MoneyPositionDto>("/api/branch-transfers/position", Json.Options))!.PendingApprovals);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsync($"/api/branch-transfers/{t.Id}/approve", null)).StatusCode);

        var approved = await Read<BranchTransferDto>(await _admin.PostAsync($"/api/branch-transfers/{t.Id}/approve", null));
        Assert.Equal(BranchTransferStatus.Approved, approved.Status);
        Assert.Equal(3_000m, await SafeAsync(_main));
        Assert.Equal(2_000m, await SafeAsync(_north));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsync($"/api/branch-transfers/{t.Id}/approve", null)).StatusCode);

        // The owner's own transfer back, from NORTH's safe into MAIN's bank, is booked at once.
        var mainBank = await CreateBankAccountAsync(_admin, _main);
        var back = await Read<BranchTransferDto>(await _admin.PostAsJsonAsync("/api/branch-transfers",
            new CreateBranchTransferRequest(_north, _main, 500m, null, mainBank, null, null, null), Json.Options));
        Assert.Equal(BranchTransferStatus.Approved, back.Status);
        Assert.Equal(1_500m, await SafeAsync(_north));
        Assert.Equal(500m, (await BookAsync(mainBank)).Account.Balance);

        var position = (await _admin.GetFromJsonAsync<MoneyPositionDto>("/api/branch-transfers/position", Json.Options))!;
        var debt = Assert.Single(position.Debts);
        Assert.Equal(_north, debt.Debtor.Id);
        Assert.Equal(1_500m, debt.Amount);
        Assert.Equal(3_000m + 1_500m, position.TotalCash);
        Assert.Equal(500m, position.TotalBank);
        var mainRow = position.Branches.Single(b => b.Branch.Id == _main);
        Assert.Equal(1_500m, mainRow.OwedToBranch);

        // A rejected or withdrawn transfer moves nothing.
        var r = await Read<BranchTransferDto>(await manager.PostAsJsonAsync("/api/branch-transfers",
            new CreateBranchTransferRequest(_main, _north, 100m, null, null, null, null, null), Json.Options));
        var rejected = await Read<BranchTransferDto>(await _admin.PostAsJsonAsync($"/api/branch-transfers/{r.Id}/reject", new ReasonRequest("Not agreed"), Json.Options));
        Assert.Equal(BranchTransferStatus.Rejected, rejected.Status);
        var c = await Read<BranchTransferDto>(await manager.PostAsJsonAsync("/api/branch-transfers",
            new CreateBranchTransferRequest(_main, _north, 100m, null, null, null, null, null), Json.Options));
        Assert.Equal(BranchTransferStatus.Cancelled, (await Read<BranchTransferDto>(await manager.PostAsync($"/api/branch-transfers/{c.Id}/cancel", null))).Status);
        Assert.Equal(3_000m, await SafeAsync(_main));

        // The manager sees transfers touching MAIN, not others.
        var seen = (await manager.GetFromJsonAsync<PagedResult<BranchTransferDto>>("/api/branch-transfers", Json.Options))!;
        Assert.Equal(4, seen.TotalCount);
    }

    [Fact]
    public async Task Days_left_come_from_recent_sales()
    {
        var g91 = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91").Id;
        var tank = (await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_main, 1, g91, 40000, 5000, 6000), Json.Options))).Id;
        var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_main, 1, null, null), Json.Options));
        var nozzle = (await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, tank, 0m), Json.Options))).Nozzles.Single().Id;
        (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_main], g91, 2.00m, null, null), Json.Options)).EnsureSuccessStatusCode();

        var before = Assert.Single((await _admin.GetFromJsonAsync<List<TankOutlookDto>>($"/api/stock/outlook?branchId={_main}", Json.Options))!);
        Assert.Equal(0m, before.AverageDailyLitres);
        Assert.Null(before.DaysToReorder);

        await Read<ShiftDto>(await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_main, 0, null, null), Json.Options));
        await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(_main, Guid.NewGuid(),
            [new SaleLineRequest(nozzle, 500m, null)], [new SalePaymentRequest("CASH", 1000m, null)], null, null), Json.Options));

        var o = Assert.Single((await _admin.GetFromJsonAsync<List<TankOutlookDto>>($"/api/stock/outlook?branchId={_main}", Json.Options))!);
        // One sale today: 500 L over one day, 5,500 L left, reorder at 5,000 L.
        Assert.Equal(500m, o.AverageDailyLitres);
        Assert.Equal(1, o.DaysOfHistory);
        Assert.False(o.EnoughHistory);
        Assert.Equal(1m, o.DaysToReorder);
        Assert.Equal(11m, o.DaysToEmpty);
    }
}
