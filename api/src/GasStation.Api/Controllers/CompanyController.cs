using GasStation.Api.Infrastructure;
using GasStation.Application.Companies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/company")]
[Authorize]
public sealed class CompanyController(ICompanyService company) : ControllerBase
{
    [HttpGet]
    public Task<CompanyDto> Get(CancellationToken ct) => company.GetAsync(ct);

    [HttpPut, Authorize(Policy = Policies.AdminOnly)]
    public Task<CompanyDto> Update(UpdateCompanyRequest request, CancellationToken ct) => company.UpdateAsync(request, ct);

    /// <summary>Every signed-in user needs settings (VAT, formats, language) to render screens.</summary>
    [HttpGet("settings")]
    public Task<CompanySettingsDto> GetSettings(CancellationToken ct) => company.GetSettingsAsync(ct);

    [HttpPut("settings"), Authorize(Policy = Policies.AdminOnly)]
    public Task<CompanySettingsDto> UpdateSettings(UpdateCompanySettingsRequest request, CancellationToken ct) =>
        company.UpdateSettingsAsync(request, ct);
}
