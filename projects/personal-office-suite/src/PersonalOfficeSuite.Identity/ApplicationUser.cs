using Microsoft.AspNetCore.Identity;

namespace PersonalOfficeSuite.Identity;

/// <summary>
/// Application identity. Credentials and normalized identity fields remain in
/// the Identity store; display data is deliberately kept separate from profile claims.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public bool IsDisabled { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
