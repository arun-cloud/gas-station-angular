using GasStation.Domain.Enums;
using Microsoft.AspNetCore.Identity;

namespace GasStation.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public required string FullName { get; set; }
    public UserRole Role { get; set; } = UserRole.Cashier;
    public UserStatus Status { get; set; } = UserStatus.Pending;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTime? LastLoginAt { get; set; }
}
