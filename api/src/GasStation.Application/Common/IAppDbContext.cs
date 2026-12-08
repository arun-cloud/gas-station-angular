using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Common;

/// <summary>Unit of work over the business tables. Identity tables are kept in Infrastructure.</summary>
public interface IAppDbContext
{
    DbSet<Company> Companies { get; }
    DbSet<CompanySettings> CompanySettings { get; }
    DbSet<Branch> Branches { get; }
    DbSet<UserBranch> UserBranches { get; }
    DbSet<ReferenceDataCategory> ReferenceDataCategories { get; }
    DbSet<ReferenceDataValue> ReferenceDataValues { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
