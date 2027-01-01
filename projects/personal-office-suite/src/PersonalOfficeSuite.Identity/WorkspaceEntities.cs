namespace PersonalOfficeSuite.Identity;

public enum WorkspaceRole
{
    Owner = 1,
    Admin = 2,
    Editor = 3,
    Viewer = 4
}

public sealed class Workspace
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    public Guid OwnerUserId { get; set; }

    public ApplicationUser? Owner { get; set; }

    public string Status { get; set; } = "Active";

    public Guid VersionToken { get; set; } = Guid.NewGuid();

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? DeletedAtUtc { get; set; }

    public ICollection<WorkspaceMember> Members { get; set; } = new List<WorkspaceMember>();
}

public sealed class WorkspaceMember
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WorkspaceId { get; set; }

    public Workspace? Workspace { get; set; }

    public Guid UserId { get; set; }

    public ApplicationUser? User { get; set; }

    public WorkspaceRole Role { get; set; } = WorkspaceRole.Viewer;

    public Guid? InvitedByUserId { get; set; }

    public ApplicationUser? InvitedByUser { get; set; }

    public bool IsDisabled { get; set; }

    public DateTimeOffset JoinedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class WorkspaceAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WorkspaceId { get; set; }

    public Guid ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string ResourceType { get; set; } = string.Empty;

    public string? ResourceId { get; set; }

    public string CorrelationId { get; set; } = string.Empty;

    public DateTimeOffset OccurredAtUtc { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Metadata-only JSON. Document bodies, MIME bodies, credentials and tokens
    /// must never be written to audit metadata.
    /// </summary>
    public string MetadataJson { get; set; } = "{}";
}


public sealed class IdempotencyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ActorUserId { get; set; }

    public ApplicationUser? Actor { get; set; }

    public string Operation { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string RequestHash { get; set; } = string.Empty;

    public Guid ResourceId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class DatabaseSchemaVersion
{
    public int Id { get; set; } = 1;

    public int Version { get; set; } = 1;

    public DateTimeOffset AppliedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class BootstrapState
{
    public int Id { get; set; } = 1;

    public bool IsCompleted { get; set; }

    public DateTimeOffset? CompletedAtUtc { get; set; }
}

public sealed record WorkspaceSummary(
    Guid Id,
    string Name,
    string Slug,
    Guid OwnerUserId,
    WorkspaceRole MemberRole,
    string Status,
    Guid VersionToken,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AuthenticatedUserSummary(
    Guid Id,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles);
