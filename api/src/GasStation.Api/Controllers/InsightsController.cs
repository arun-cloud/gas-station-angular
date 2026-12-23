using GasStation.Api.Infrastructure;
using GasStation.Application.Automation;
using GasStation.Application.Common;
using GasStation.Application.Insights;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/audit-logs")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class AuditLogsController(IAuditLogService audit) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AuditLogDto>> List([FromQuery] AuditLogQuery query, CancellationToken ct) => audit.ListAsync(query, ct);

    [HttpGet("entity-types")]
    public Task<IReadOnlyList<string>> EntityTypes(CancellationToken ct) => audit.EntityTypesAsync(ct);
}

[ApiController]
[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController(INotificationService notifications, IBranchAccessService access) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<NotificationDto>> List([FromQuery] NotificationQuery query, CancellationToken ct) => notifications.ListAsync(query, ct);

    [HttpGet("unread-count")]
    public Task<UnreadCountDto> Unread([FromQuery] Guid branchId, CancellationToken ct) => notifications.UnreadCountAsync(branchId, ct);

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        await notifications.MarkReadAsync(id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll([FromQuery] Guid branchId, CancellationToken ct)
    {
        await notifications.MarkAllReadAsync(branchId, ct);
        return NoContent();
    }

    /// <summary>Check the branch now instead of waiting for the background scan.</summary>
    [HttpPost("scan"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public async Task<IActionResult> Scan([FromQuery] Guid branchId, CancellationToken ct)
    {
        await access.EnsureAccessAsync(branchId, ct);
        await notifications.ScanAsync(branchId, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/reports")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
public sealed class ReportsController(IReportService reports, IDailyReportService daily, IMorningReportService summaries) : ControllerBase
{
    /// <summary>The daily performance summary of one day as a PDF, the same file the morning email carries.</summary>
    [HttpGet("daily-summary.pdf")]
    public async Task<FileContentResult> Summary([FromQuery] Guid branchId, [FromQuery] DateOnly day, [FromQuery] string? language, CancellationToken ct)
    {
        var file = await summaries.PdfAsync(branchId, day, language ?? "ar", ct);
        return File(file.Content, "application/pdf", file.FileName);
    }

    [HttpGet("daily")]
    public Task<DailyReportDto> Daily([FromQuery] ReportQuery query, CancellationToken ct) => daily.GetAsync(query, ct);

    [HttpGet("sales")]
    public Task<SalesReportDto> Sales([FromQuery] ReportQuery query, CancellationToken ct) => reports.SalesAsync(query, ct);

    [HttpGet("margin")]
    public Task<MarginReportDto> Margin([FromQuery] ReportQuery query, CancellationToken ct) => reports.MarginAsync(query, ct);

    [HttpGet("vat")]
    public Task<VatReportDto> Vat([FromQuery] ReportQuery query, CancellationToken ct) => reports.VatAsync(query, ct);
}

[ApiController]
[Route("api/dashboard")]
[Authorize]
public sealed class DashboardController(IDashboardService dashboard) : ControllerBase
{
    [HttpGet]
    public Task<BranchDashboardDto> Branch([FromQuery] Guid branchId, CancellationToken ct) => dashboard.BranchAsync(branchId, ct);

    [HttpGet("overview"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<IReadOnlyList<BranchOverviewDto>> Overview(CancellationToken ct) => dashboard.OverviewAsync(ct);
}
