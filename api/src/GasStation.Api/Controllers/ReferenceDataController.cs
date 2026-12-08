using GasStation.Api.Infrastructure;
using GasStation.Application.ReferenceData;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GasStation.Api.Controllers;

[ApiController]
[Route("api/reference-data")]
[Authorize]
public sealed class ReferenceDataController(IReferenceDataService refs) : ControllerBase
{
    [HttpGet, Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<IReadOnlyList<ReferenceCategoryDto>> List([FromQuery] bool includeInactive, CancellationToken ct) =>
        refs.ListAsync(includeInactive, ct);

    /// <summary>Active values for dropdowns, e.g. GET /api/reference-data/FUEL_TYPE/values.</summary>
    [HttpGet("{categoryCode}/values")]
    public Task<IReadOnlyList<ReferenceValueDto>> Values(string categoryCode, CancellationToken ct) =>
        refs.GetValuesAsync(categoryCode, ct);

    [HttpPost("categories"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<ReferenceCategoryDto> CreateCategory(SaveReferenceCategoryRequest request, CancellationToken ct) =>
        refs.CreateCategoryAsync(request, ct);

    [HttpPut("categories/{id:guid}"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<ReferenceCategoryDto> UpdateCategory(Guid id, SaveReferenceCategoryRequest request, CancellationToken ct) =>
        refs.UpdateCategoryAsync(id, request, ct);

    [HttpPut("categories/{id:guid}/active"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<ReferenceCategoryDto> SetCategoryActive(Guid id, SetActiveRequest request, CancellationToken ct) =>
        refs.SetCategoryActiveAsync(id, request.IsActive, ct);

    [HttpPost("categories/{categoryId:guid}/values"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<ReferenceValueDto> CreateValue(Guid categoryId, SaveReferenceValueRequest request, CancellationToken ct) =>
        refs.CreateValueAsync(categoryId, request, ct);

    [HttpPut("values/{id:guid}"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<ReferenceValueDto> UpdateValue(Guid id, SaveReferenceValueRequest request, CancellationToken ct) =>
        refs.UpdateValueAsync(id, request, ct);

    [HttpPut("values/{id:guid}/active"), Authorize(Policy = Policies.ManagerOrAdmin)]
    public Task<ReferenceValueDto> SetValueActive(Guid id, SetActiveRequest request, CancellationToken ct) =>
        refs.SetValueActiveAsync(id, request.IsActive, ct);
}
