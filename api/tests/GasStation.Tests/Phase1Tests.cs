using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Auth;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Companies;
using GasStation.Application.Users;
using GasStation.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace GasStation.Tests;

public sealed class Phase1Tests : ApiTestBase
{
    [Fact]
    public async Task Admin_can_log_in_and_read_profile()
    {
        var client = await Factory.CreateAdminClientAsync();
        var me = await client.GetFromJsonAsync<CurrentUserDto>("/api/auth/me", Json.Options);
        Assert.Equal(UserRole.Admin, me!.Role);
        Assert.NotEmpty(me.Branches); // admins see every active branch, including the seeded MAIN branch
    }

    [Fact]
    public async Task Wrong_password_returns_401_problem_details()
    {
        var res = await Factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(ApiFactory.AdminEmail, "WrongPass1"), Json.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Equal("application/problem+json", res.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Invalid_input_returns_400_with_field_errors()
    {
        var res = await Factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("", "not-an-email", "short", null), Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Contains("\"email\"", body);
        Assert.Contains("\"password\"", body);
    }

    [Fact]
    public async Task Registered_user_waits_for_approval_then_gets_branch_access()
    {
        var anon = Factory.CreateClient();
        var reg = await anon.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Cash Ier", "cashier@test.local", "Cashier123", null), Json.Options);
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);
        var pendingUser = await reg.Content.ReadFromJsonAsync<CurrentUserDto>(Json.Options);

        var blocked = await anon.PostAsJsonAsync("/api/auth/login", new LoginRequest("cashier@test.local", "Cashier123"), Json.Options);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);

        var admin = await Factory.CreateAdminClientAsync();
        var branches = await admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options);
        var main = branches!.Items.Single(b => b.Code == "MAIN");
        var approve = await admin.PostAsJsonAsync($"/api/users/{pendingUser!.Id}/approve",
            new ApproveUserRequest(UserRole.Cashier, [main.Id]), Json.Options);
        approve.EnsureSuccessStatusCode();

        var cashier = await Factory.CreateClientAsAsync("cashier@test.local", "Cashier123");
        var me = await cashier.GetFromJsonAsync<CurrentUserDto>("/api/auth/me", Json.Options);
        Assert.Equal(UserRole.Cashier, me!.Role);
        Assert.Equal("MAIN", Assert.Single(me.Branches).Code);
    }

    [Fact]
    public async Task Cashier_cannot_use_admin_endpoints_or_other_branches()
    {
        var admin = await Factory.CreateAdminClientAsync();
        var other = await (await admin.PostAsJsonAsync("/api/branches",
            new SaveBranchRequest("JED-01", "Jeddah 1", null, null, "Jeddah", null), Json.Options))
            .Content.ReadFromJsonAsync<BranchDto>(Json.Options);
        var branches = await admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options);
        var main = branches!.Items.Single(b => b.Code == "MAIN");
        (await admin.PostAsJsonAsync("/api/users",
            new CreateUserRequest("C", "c2@test.local", "Cashier123", null, UserRole.Cashier, [main.Id]), Json.Options))
            .EnsureSuccessStatusCode();

        var cashier = await Factory.CreateClientAsAsync("c2@test.local", "Cashier123");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/branches/{other!.Id}")).StatusCode);
        var visible = await cashier.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options);
        Assert.Equal("MAIN", Assert.Single(visible!.Items).Code);
    }

    [Fact]
    public async Task Admin_can_update_vat_settings()
    {
        var admin = await Factory.CreateAdminClientAsync();
        var current = await admin.GetFromJsonAsync<CompanySettingsDto>("/api/company/settings", Json.Options);
        Assert.Equal(15m, current!.VatRate);

        var res = await admin.PutAsJsonAsync("/api/company/settings", new UpdateCompanySettingsRequest(
            15m, false, "SAR", "en", "Asia/Riyadh", "04:00", "dd/MM/yyyy", 2, 3), Json.Options);
        res.EnsureSuccessStatusCode();
        var saved = await res.Content.ReadFromJsonAsync<CompanySettingsDto>(Json.Options);
        Assert.False(saved!.PricesIncludeVat);
        Assert.Equal("04:00", saved.BusinessDayCutoff);
    }

    [Fact]
    public async Task Refresh_token_rotates_with_short_grace_and_logout_revokes()
    {
        var anon = Factory.CreateClient();
        var login = await (await anon.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(ApiFactory.AdminEmail, ApiFactory.AdminPassword), Json.Options))
            .Content.ReadFromJsonAsync<AuthResponse>(Json.Options);

        var first = await (await anon.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(login!.RefreshToken), Json.Options))
            .Content.ReadFromJsonAsync<AuthResponse>(Json.Options);
        Assert.NotEqual(login.RefreshToken, first!.RefreshToken);

        // A reload that lost the rotated token may present the old one again within the grace window.
        var retry = await anon.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(login.RefreshToken), Json.Options);
        retry.EnsureSuccessStatusCode();

        (await anon.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(first.RefreshToken), Json.Options)).EnsureSuccessStatusCode();
        var afterLogout = await anon.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken), Json.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Duplicate_branch_code_returns_409()
    {
        var admin = await Factory.CreateAdminClientAsync();
        var res = await admin.PostAsJsonAsync("/api/branches",
            new SaveBranchRequest("main", "Dup", null, null, null, null), Json.Options);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Every_record_gets_audit_fields()
    {
        var admin = await Factory.CreateAdminClientAsync();
        var me = await admin.GetFromJsonAsync<CurrentUserDto>("/api/auth/me", Json.Options);
        var created = await (await admin.PostAsJsonAsync("/api/branches",
            new SaveBranchRequest("DMM-01", "Dammam", null, null, null, null), Json.Options))
            .Content.ReadFromJsonAsync<BranchDto>(Json.Options);
        Assert.True(created!.CreatedAt > DateTime.UtcNow.AddMinutes(-1));

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GasStation.Infrastructure.Persistence.AppDbContext>();
        var row = await db.Branches.FindAsync(created.Id);
        Assert.Equal(me!.Id, row!.CreatedBy);
    }
}
