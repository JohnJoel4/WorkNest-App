using Microsoft.AspNetCore.Identity;

namespace WorkNest.Infrastructure.Identity;

public class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public string? JobTitle { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
