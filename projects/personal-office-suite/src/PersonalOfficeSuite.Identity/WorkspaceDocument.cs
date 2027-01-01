namespace PersonalOfficeSuite.Identity;

/// <summary>
/// Workspace-owned metadata for an immutable content-addressed document resource.
/// The document bytes and version manifests are held by LocalResourceStore.
/// </summary>
public sealed class WorkspaceDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WorkspaceId { get; set; }

    public Workspace? Workspace { get; set; }

    public Guid OwnerUserId { get; set; }

    public ApplicationUser? Owner { get; set; }

    public string EngineId { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    public string ResourceType { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public int CurrentVersion { get; set; }

    public string ContentSha256 { get; set; } = string.Empty;

    public long ByteLength { get; set; }

    /// <summary>Pending, Active, Failed or Deleted.</summary>
    public string Status { get; set; } = "Pending";

    public Guid VersionToken { get; set; } = Guid.NewGuid();

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? DeletedAtUtc { get; set; }
}

public sealed record WorkspaceDocumentSummary(
    Guid Id,
    Guid WorkspaceId,
    Guid OwnerUserId,
    string EngineId,
    string Title,
    string FileName,
    string ContentType,
    int CurrentVersion,
    string ContentSha256,
    long ByteLength,
    string Status,
    Guid VersionToken,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record WorkspaceDocumentVersionSummary(
    int Version,
    string ContentSha256,
    long ByteLength,
    string FileName,
    string ContentType,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc);
