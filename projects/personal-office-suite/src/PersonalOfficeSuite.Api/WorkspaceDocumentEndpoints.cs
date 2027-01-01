using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using PersonalOfficeSuite.Identity;
using PersonalOfficeSuite.Storage;

namespace PersonalOfficeSuite.Api;

/// <summary>
/// Authenticated, workspace-scoped document lifecycle API. File bodies are stored
/// as immutable versions in LocalResourceStore; catalog metadata is stored in the
/// identity database and is always filtered by the caller's active membership.
/// </summary>
public static class WorkspaceDocumentEndpoints
{
    public const long MaximumDocumentBytes = 64L * 1024 * 1024;

    private static readonly Regex IdempotencyKeyPattern = new(
        "^[A-Za-z0-9][A-Za-z0-9._:-]{15,127}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static IEndpointRouteBuilder MapWorkspaceDocumentEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/workspaces/{workspaceId:guid}/documents")
            .RequireAuthorization();

        group.MapGet("/", ListAsync);
        group.MapPost("/", CreateAsync);
        group.MapGet("/{documentId:guid}", GetAsync);
        group.MapPut("/{documentId:guid}", AddVersionAsync);
        group.MapGet("/{documentId:guid}/versions", ListVersionsAsync);
        group.MapGet("/{documentId:guid}/content", DownloadAsync);
        group.MapDelete("/{documentId:guid}", DeleteAsync);

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        Guid workspaceId,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        var access = await GetWorkspaceAccessAsync(
            workspaceId, principal, database, userManager, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        var currentPage = Math.Max(1, page ?? 1);
        var size = Math.Clamp(pageSize ?? 25, 1, 100);
        var query = database.WorkspaceDocuments
            .AsNoTracking()
            .Where(document =>
                document.WorkspaceId == workspaceId
                && document.DeletedAtUtc == null
                && document.Status == "Active");

        var total = await query.CountAsync(cancellationToken);
        var documents = await query
            .OrderByDescending(document => document.UpdatedAtUtc)
            .ThenBy(document => document.Id)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);
        var items = documents.Select(ToSummary).ToArray();

        return Results.Ok(new PagedDocumentResponse(items, currentPage, size, total));
    }

    private static async Task<IResult> CreateAsync(
        Guid workspaceId,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        LocalResourceStore resourceStore,
        IAntiforgery antiforgery,
        CancellationToken cancellationToken)
    {
        var csrfError = await ValidateCsrfAsync(httpContext, antiforgery);
        if (csrfError is not null)
        {
            return csrfError;
        }

        var access = await GetWorkspaceAccessAsync(
            workspaceId, principal, database, userManager, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        if (!CanWrite(access.Role!.Role))
        {
            return Results.Forbid();
        }

        if (!TryGetUserId(principal, out var actorId))
        {
            return Results.Unauthorized();
        }

        var fileName = httpContext.Request.Headers["X-POS-File-Name"].ToString().Trim();
        var engineId = httpContext.Request.Headers["X-POS-Engine"].ToString().Trim();
        var contentType = httpContext.Request.ContentType?.Trim() ?? string.Empty;
        if (!DocumentProfileCatalog.TryResolve(engineId, fileName, contentType, out var profile))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["document"] = ["Engine, file extension and Content-Type must match one supported inert document profile."]
            });
        }

        var title = NormalizeTitle(httpContext.Request.Headers["X-POS-Title"].ToString(), fileName);
        if (title is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["title"] = ["Document title must contain 1–120 characters and no control characters."]
            });
        }

        var idempotencyKey = GetIdempotencyKey(httpContext);
        if (idempotencyKey is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["Idempotency-Key"] = ["A 16–128 character safe ASCII Idempotency-Key header is required."]
            });
        }

        if (httpContext.Request.ContentLength is 0
            || httpContext.Request.ContentLength > MaximumDocumentBytes)
        {
            return Results.Problem(
                title: "The document body size is invalid",
                detail: $"Document uploads must contain 1–{MaximumDocumentBytes} bytes.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        var prefix = await PrefixReplayStream.ReadPrefixAsync(
            httpContext.Request.Body,
            DocumentProfileCatalog.RequiredPrefixBytes(profile),
            cancellationToken);
        if (!DocumentProfileCatalog.ValidateSignature(profile, prefix))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["content"] = ["The file signature does not match the selected document format."]
            });
        }

        var prefixStream = new PrefixReplayStream(prefix, httpContext.Request.Body);
        var workspaceKey = workspaceId.ToString("N");
        var actorKey = actorId.ToString("N");
        const string operation = "document.create";
        var requestHash = ComputeDocumentRequestHash(
            workspaceId, profile.EngineId, fileName, contentType, title);

        var previous = await database.IdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.ActorUserId == actorId
                    && item.Operation == operation
                    && item.Key == idempotencyKey,
                cancellationToken);

        if (previous is not null)
        {
            var existing = await database.WorkspaceDocuments
                .SingleOrDefaultAsync(
                    document => document.Id == previous.ResourceId
                        && document.WorkspaceId == workspaceId
                        && document.DeletedAtUtc == null,
                    cancellationToken);
            if (existing is null
                || existing.EngineId != profile.EngineId
                || existing.FileName != fileName
                || existing.ContentType != contentType
                || !string.Equals(previous.RequestHash, requestHash, StringComparison.Ordinal))
            {
                return Results.Conflict(new { code = "idempotency_key_reused_or_resource_unavailable" });
            }

            try
            {
                await resourceStore.PutVersionAsync(
                    workspaceKey,
                    existing.ResourceId,
                    existing.ResourceType,
                    prefixStream,
                    fileName,
                    contentType,
                    actorKey,
                    expectedVersion: null,
                    idempotencyKey,
                    cancellationToken);

                await RefreshDocumentFromStoreAsync(
                    database, resourceStore, existing, cancellationToken);
                httpContext.Response.Headers["Idempotency-Replayed"] = "true";
                httpContext.Response.Headers["Cache-Control"] = "no-store";
                return Results.Ok(ToSummary(existing));
            }
            catch (IdempotencyConflictException)
            {
                return Results.Conflict(new { code = "idempotency_key_reused_with_different_content" });
            }
            catch (ResourceStoreException exception)
            {
                return MapStoreError(exception);
            }
        }

        var documentId = Guid.NewGuid();
        var resourceId = documentId.ToString("N");
        var now = DateTimeOffset.UtcNow;
        var document = new WorkspaceDocument
        {
            Id = documentId,
            WorkspaceId = workspaceId,
            OwnerUserId = actorId,
            EngineId = profile.EngineId,
            ResourceId = resourceId,
            ResourceType = profile.ResourceType,
            Title = title,
            FileName = fileName,
            ContentType = contentType,
            CurrentVersion = 0,
            ContentSha256 = string.Empty,
            ByteLength = 0,
            Status = "Pending",
            VersionToken = Guid.NewGuid(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        database.WorkspaceDocuments.Add(document);
        database.IdempotencyRecords.Add(new IdempotencyRecord
        {
            ActorUserId = actorId,
            Operation = operation,
            Key = idempotencyKey,
            RequestHash = requestHash,
            ResourceId = documentId,
            CreatedAtUtc = now
        });
        database.WorkspaceAuditEvents.Add(new WorkspaceAuditEvent
        {
            WorkspaceId = workspaceId,
            ActorUserId = actorId,
            Action = "document.creation.started",
            ResourceType = "document",
            ResourceId = documentId.ToString("D"),
            CorrelationId = httpContext.TraceIdentifier,
            MetadataJson = $"{{\"engine\":\"{profile.EngineId}\",\"stage\":\"pending\"}}"
        });

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            database.ChangeTracker.Clear();
            return Results.Conflict(new { code = "document_creation_conflict" });
        }

        try
        {
            var version = await resourceStore.PutVersionAsync(
                workspaceKey,
                resourceId,
                profile.ResourceType,
                prefixStream,
                fileName,
                contentType,
                actorKey,
                expectedVersion: null,
                idempotencyKey,
                cancellationToken);

            document.CurrentVersion = version.Version;
            document.ContentSha256 = version.BlobSha256;
            document.ByteLength = version.ByteLength;
            document.Status = "Active";
            document.UpdatedAtUtc = version.CreatedAtUtc;
            document.VersionToken = Guid.NewGuid();

            database.WorkspaceAuditEvents.Add(new WorkspaceAuditEvent
            {
                WorkspaceId = workspaceId,
                ActorUserId = actorId,
                Action = "document.created",
                ResourceType = "document",
                ResourceId = documentId.ToString("D"),
                CorrelationId = httpContext.TraceIdentifier,
                MetadataJson = $"{{\"engine\":\"{profile.EngineId}\",\"version\":1,\"bytes\":{version.ByteLength}}}"
            });

            await database.SaveChangesAsync(cancellationToken);
        }
        catch (ResourceStoreException exception)
        {
            // The catalog row and idempotency key intentionally remain Pending.
            // A retry with the same key safely resumes the same resource ID.
            return MapStoreError(exception);
        }
        catch (DbUpdateException)
        {
            // The immutable resource version remains recoverable by the same key.
            // A subsequent retry reconciles the Pending catalog row from its manifest.
            return Results.Problem(
                title: "Document metadata reconciliation is pending",
                detail: "The content version was stored safely, but catalog metadata could not be finalized. Retry with the same Idempotency-Key.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        httpContext.Response.Headers["Cache-Control"] = "no-store";
        return Results.Created(
            $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}",
            ToSummary(document));
    }

    private static async Task<IResult> GetAsync(
        Guid workspaceId,
        Guid documentId,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        LocalResourceStore resourceStore,
        CancellationToken cancellationToken)
    {
        var access = await GetWorkspaceAccessAsync(
            workspaceId, principal, database, userManager, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        var document = await FindDocumentAsync(database, workspaceId, documentId, cancellationToken);
        if (document is null)
        {
            return Results.NotFound();
        }

        try
        {
            await RefreshDocumentFromStoreAsync(database, resourceStore, document, cancellationToken);
        }
        catch (ResourceNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ResourceStoreException exception)
        {
            return MapStoreError(exception);
        }

        return Results.Ok(ToSummary(document));
    }

    private static async Task<IResult> AddVersionAsync(
        Guid workspaceId,
        Guid documentId,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        LocalResourceStore resourceStore,
        IAntiforgery antiforgery,
        CancellationToken cancellationToken)
    {
        var csrfError = await ValidateCsrfAsync(httpContext, antiforgery);
        if (csrfError is not null)
        {
            return csrfError;
        }

        var access = await GetWorkspaceAccessAsync(
            workspaceId, principal, database, userManager, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        if (!CanWrite(access.Role!.Role))
        {
            return Results.Forbid();
        }

        if (!TryGetUserId(principal, out var actorId))
        {
            return Results.Unauthorized();
        }

        var document = await FindDocumentAsync(database, workspaceId, documentId, cancellationToken);
        if (document is null)
        {
            return Results.NotFound();
        }

        var expectedHeader = httpContext.Request.Headers["Expected-Version"].ToString();
        if (!int.TryParse(expectedHeader, out var expectedVersion) || expectedVersion < 1)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["Expected-Version"] = ["Expected-Version must contain the current positive version number."]
            });
        }

        if (document.CurrentVersion != expectedVersion)
        {
            return Results.Conflict(new
            {
                code = "document_version_conflict",
                expectedVersion,
                currentVersion = document.CurrentVersion
            });
        }

        var fileName = httpContext.Request.Headers["X-POS-File-Name"].ToString().Trim();
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = document.FileName;
        }

        if (!DocumentProfileCatalog.TryResolve(
            document.EngineId,
            fileName,
            httpContext.Request.ContentType?.Trim(),
            out var profile))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["document"] = ["Updated file extension and Content-Type must match the document's registered engine."]
            });
        }

        var idempotencyKey = GetIdempotencyKey(httpContext);
        if (idempotencyKey is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["Idempotency-Key"] = ["A 16–128 character safe ASCII Idempotency-Key header is required."]
            });
        }

        if (httpContext.Request.ContentLength is 0
            || httpContext.Request.ContentLength > MaximumDocumentBytes)
        {
            return Results.Problem(
                title: "The document body size is invalid",
                detail: $"Document uploads must contain 1–{MaximumDocumentBytes} bytes.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        var prefix = await PrefixReplayStream.ReadPrefixAsync(
            httpContext.Request.Body,
            DocumentProfileCatalog.RequiredPrefixBytes(profile),
            cancellationToken);
        if (!DocumentProfileCatalog.ValidateSignature(profile, prefix))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["content"] = ["The file signature does not match the selected document format."]
            });
        }

        var title = NormalizeTitle(httpContext.Request.Headers["X-POS-Title"].ToString(), fileName);
        if (title is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["title"] = ["Document title must contain 1–120 characters and no control characters."]
            });
        }

        try
        {
            var version = await resourceStore.PutVersionAsync(
                workspaceId.ToString("N"),
                document.ResourceId,
                document.ResourceType,
                new PrefixReplayStream(prefix, httpContext.Request.Body),
                fileName,
                profile.ContentType,
                actorId.ToString("N"),
                expectedVersion,
                idempotencyKey,
                cancellationToken);

            var manifest = await resourceStore.GetMetadataAsync(
                workspaceId.ToString("N"),
                document.ResourceId,
                cancellationToken);
            ApplyCurrentVersion(document, manifest);
            document.Title = title;
            document.VersionToken = Guid.NewGuid();
            await database.SaveChangesAsync(cancellationToken);

            database.WorkspaceAuditEvents.Add(new WorkspaceAuditEvent
            {
                WorkspaceId = workspaceId,
                ActorUserId = actorId,
                Action = "document.version.created",
                ResourceType = "document",
                ResourceId = document.Id.ToString("D"),
                CorrelationId = httpContext.TraceIdentifier,
                MetadataJson = $"{{\"version\":{version.Version},\"bytes\":{version.ByteLength}}}"
            });
            await database.SaveChangesAsync(cancellationToken);

            httpContext.Response.Headers["Cache-Control"] = "no-store";
            return Results.Ok(ToSummary(document));
        }
        catch (ResourceVersionConflictException exception)
        {
            return Results.Conflict(new
            {
                code = "document_version_conflict",
                expectedVersion = exception.ExpectedVersion,
                currentVersion = exception.ActualVersion
            });
        }
        catch (IdempotencyConflictException)
        {
            return Results.Conflict(new { code = "idempotency_key_reused_with_different_content" });
        }
        catch (ResourceStoreException exception)
        {
            return MapStoreError(exception);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(new { code = "document_metadata_changed" });
        }
    }

    private static async Task<IResult> ListVersionsAsync(
        Guid workspaceId,
        Guid documentId,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        LocalResourceStore resourceStore,
        CancellationToken cancellationToken)
    {
        var access = await GetWorkspaceAccessAsync(
            workspaceId, principal, database, userManager, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        var document = await FindDocumentAsync(database, workspaceId, documentId, cancellationToken);
        if (document is null)
        {
            return Results.NotFound();
        }

        try
        {
            var versions = await resourceStore.GetVersionsAsync(
                workspaceId.ToString("N"),
                document.ResourceId,
                cancellationToken);
            return Results.Ok(versions.Select(version => new WorkspaceDocumentVersionSummary(
                version.Version,
                version.BlobSha256,
                version.ByteLength,
                version.FileName,
                version.ContentType,
                version.CreatedBy,
                version.CreatedAtUtc)).ToArray());
        }
        catch (ResourceStoreException exception)
        {
            return MapStoreError(exception);
        }
    }

    private static async Task<IResult> DownloadAsync(
        Guid workspaceId,
        Guid documentId,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        LocalResourceStore resourceStore,
        int? version,
        CancellationToken cancellationToken)
    {
        var access = await GetWorkspaceAccessAsync(
            workspaceId, principal, database, userManager, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        var document = await FindDocumentAsync(database, workspaceId, documentId, cancellationToken);
        if (document is null)
        {
            return Results.NotFound();
        }

        try
        {
            var snapshot = await resourceStore.ReadVersionAsync(
                workspaceId.ToString("N"),
                document.ResourceId,
                version,
                cancellationToken);
            if (snapshot.Version.ByteLength > MaximumDocumentBytes)
            {
                return Results.Problem(
                    title: "The document exceeds the download size limit",
                    statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            var result = Results.File(
                snapshot.Content,
                snapshot.Version.ContentType,
                snapshot.Version.FileName);
            return new NoStoreResult(result);
        }
        catch (ResourceNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ResourceVersionNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ResourceStoreException exception)
        {
            return MapStoreError(exception);
        }
    }

    private static async Task<IResult> DeleteAsync(
        Guid workspaceId,
        Guid documentId,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        IAntiforgery antiforgery,
        CancellationToken cancellationToken)
    {
        var csrfError = await ValidateCsrfAsync(httpContext, antiforgery);
        if (csrfError is not null)
        {
            return csrfError;
        }

        var access = await GetWorkspaceAccessAsync(
            workspaceId, principal, database, userManager, cancellationToken);
        if (access.Error is not null)
        {
            return access.Error;
        }

        if (!CanWrite(access.Role!.Role))
        {
            return Results.Forbid();
        }

        if (!TryGetUserId(principal, out var actorId))
        {
            return Results.Unauthorized();
        }

        var document = await FindDocumentAsync(database, workspaceId, documentId, cancellationToken);
        if (document is null)
        {
            return Results.NotFound();
        }

        if (!int.TryParse(httpContext.Request.Headers["Expected-Version"], out var expectedVersion)
            || expectedVersion != document.CurrentVersion)
        {
            return Results.Conflict(new
            {
                code = "document_version_conflict",
                currentVersion = document.CurrentVersion
            });
        }

        document.Status = "Deleted";
        document.DeletedAtUtc = DateTimeOffset.UtcNow;
        document.UpdatedAtUtc = DateTimeOffset.UtcNow;
        document.VersionToken = Guid.NewGuid();
        database.WorkspaceAuditEvents.Add(new WorkspaceAuditEvent
        {
            WorkspaceId = workspaceId,
            ActorUserId = actorId,
            Action = "document.deleted",
            ResourceType = "document",
            ResourceId = document.Id.ToString("D"),
            CorrelationId = httpContext.TraceIdentifier,
            MetadataJson = $"{{\"version\":{document.CurrentVersion},\"mode\":\"soft-delete\"}}"
        });

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(new { code = "document_metadata_changed" });
        }

        return Results.NoContent();
    }

    private static async Task<WorkspaceAccessResult> GetWorkspaceAccessAsync(
        Guid workspaceId,
        ClaimsPrincipal principal,
        SuiteIdentityDbContext database,
        UserManager<ApplicationUser> userManager,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId)
            || !await IsActiveUserAsync(userManager, userId))
        {
            return new WorkspaceAccessResult(null, Results.Unauthorized());
        }

        var access = await database.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.WorkspaceId == workspaceId
                && member.UserId == userId
                && !member.IsDisabled
                && member.Workspace != null
                && member.Workspace.DeletedAtUtc == null
                && member.Workspace.Status == "Active")
            .Select(member => new WorkspaceAccess(member.Role, member.Workspace!.Status))
            .SingleOrDefaultAsync(cancellationToken);

        return access is null
            ? new WorkspaceAccessResult(null, Results.NotFound())
            : new WorkspaceAccessResult(access, null);
    }

    private static Task<WorkspaceDocument?> FindDocumentAsync(
        SuiteIdentityDbContext database,
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken) =>
        database.WorkspaceDocuments.SingleOrDefaultAsync(
            document => document.Id == documentId
                && document.WorkspaceId == workspaceId
                && document.DeletedAtUtc == null
                && document.Status != "Deleted",
            cancellationToken);

    private static async Task RefreshDocumentFromStoreAsync(
        SuiteIdentityDbContext database,
        LocalResourceStore store,
        WorkspaceDocument document,
        CancellationToken cancellationToken)
    {
        var metadata = await store.GetMetadataAsync(
            document.WorkspaceId.ToString("N"),
            document.ResourceId,
            cancellationToken);

        if (metadata.CurrentVersion < 1)
        {
            throw new ResourceIntegrityException("The document manifest contains no committed versions.");
        }

        if (metadata.CurrentVersion > document.CurrentVersion || document.Status == "Pending")
        {
            ApplyCurrentVersion(document, metadata);
            document.Status = "Active";
            document.VersionToken = Guid.NewGuid();
            await database.SaveChangesAsync(cancellationToken);
        }
    }

    private static void ApplyCurrentVersion(
        WorkspaceDocument document,
        StoredResourceMetadata metadata)
    {
        var current = metadata.Versions.Single(item => item.Version == metadata.CurrentVersion);
        document.CurrentVersion = metadata.CurrentVersion;
        document.ContentSha256 = current.BlobSha256;
        document.ByteLength = current.ByteLength;
        document.FileName = current.FileName;
        document.ContentType = current.ContentType;
        document.Status = "Active";
        document.UpdatedAtUtc = metadata.ModifiedAtUtc;
    }

    private static async Task<bool> IsActiveUserAsync(
        UserManager<ApplicationUser> userManager,
        Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        return user is not null
            && !user.IsDisabled
            && !await userManager.IsLockedOutAsync(user);
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private static bool CanWrite(WorkspaceRole role) =>
        role is WorkspaceRole.Owner or WorkspaceRole.Admin or WorkspaceRole.Editor;

    private static async Task<IResult?> ValidateCsrfAsync(
        HttpContext httpContext,
        IAntiforgery antiforgery)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(httpContext);
            return null;
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(
                title: "The request could not be validated",
                detail: "Refresh the CSRF token and retry the request.",
                statusCode: StatusCodes.Status400BadRequest);
        }
    }

    private static string ComputeDocumentRequestHash(
        Guid workspaceId,
        string engineId,
        string fileName,
        string contentType,
        string title)
    {
        var canonical = $"{workspaceId:N}\\n{engineId}\\n{fileName}\\n{contentType}\\n{title}";
        return Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(canonical)));
    }

    private static string? GetIdempotencyKey(HttpContext context)
    {
        var value = context.Request.Headers["Idempotency-Key"].ToString().Trim();
        return IdempotencyKeyPattern.IsMatch(value) ? value : null;
    }

    private static string? NormalizeTitle(string supplied, string fileName)
    {
        var value = string.IsNullOrWhiteSpace(supplied)
            ? Path.GetFileNameWithoutExtension(fileName)
            : supplied.Trim();
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > 120
            || value.Any(char.IsControl))
        {
            return null;
        }

        return value;
    }

    private static IResult MapStoreError(ResourceStoreException exception) =>
        exception switch
        {
            ResourceVersionConflictException conflict => Results.Conflict(new
            {
                code = "document_version_conflict",
                expectedVersion = conflict.ExpectedVersion,
                currentVersion = conflict.ActualVersion
            }),
            IdempotencyConflictException => Results.Conflict(new
            {
                code = "idempotency_key_reused_with_different_content"
            }),
            ResourceIntegrityException => Results.Problem(
                title: "Stored document integrity check failed",
                statusCode: StatusCodes.Status500InternalServerError),
            ResourceSizeLimitException sizeLimit => Results.Problem(
                title: "The document exceeds the configured size limit",
                detail: $"Maximum accepted size is {sizeLimit.MaximumBytes} bytes.",
                statusCode: StatusCodes.Status413PayloadTooLarge),
            ResourceNotFoundException or ResourceVersionNotFoundException => Results.NotFound(),
            _ => Results.Problem(
                title: "The document operation could not be completed",
                statusCode: StatusCodes.Status400BadRequest)
        };

    private static WorkspaceDocumentSummary ToSummary(WorkspaceDocument document) =>
        new(
            document.Id,
            document.WorkspaceId,
            document.OwnerUserId,
            document.EngineId,
            document.Title,
            document.FileName,
            document.ContentType,
            document.CurrentVersion,
            document.ContentSha256,
            document.ByteLength,
            document.Status,
            document.VersionToken,
            document.CreatedAtUtc,
            document.UpdatedAtUtc);

    private sealed record WorkspaceAccess(WorkspaceRole Role, string Status);

    private sealed record WorkspaceAccessResult(
        WorkspaceAccess? Role,
        IResult? Error);
    
    public sealed record PagedDocumentResponse(
        IReadOnlyList<WorkspaceDocumentSummary> Items,
        int Page,
        int PageSize,
        int Total);

    private sealed class NoStoreResult(IResult inner) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers["Cache-Control"] = "no-store";
            await inner.ExecuteAsync(httpContext);
        }
    }
}
