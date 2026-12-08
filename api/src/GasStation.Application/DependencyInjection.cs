using FluentValidation;
using GasStation.Application.Branches;
using GasStation.Application.Companies;
using GasStation.Application.ReferenceData;
using Microsoft.Extensions.DependencyInjection;

namespace GasStation.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<IBranchService, BranchService>();
        services.AddScoped<IReferenceDataService, ReferenceDataService>();
        return services;
    }
}
