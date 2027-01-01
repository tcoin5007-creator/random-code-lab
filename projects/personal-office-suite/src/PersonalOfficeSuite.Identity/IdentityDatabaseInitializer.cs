using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace PersonalOfficeSuite.Identity;

/// <summary>
/// Creates the initial local SQLite schema and applies additive, versioned
/// SQLite migrations. Each migration is transactional and never drops document
/// or identity data. Unknown/newer schemas fail closed.
/// </summary>
public sealed class IdentityDatabaseInitializer(
    SuiteIdentityDbContext database,
    RoleManager<IdentityRole<Guid>> roleManager)
{
    public const int CurrentSchemaVersion = 2;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var created = await database.Database
            .EnsureCreatedAsync(cancellationToken)
            .ConfigureAwait(false);

        if (created)
        {
            database.DatabaseSchemaVersions.Add(new DatabaseSchemaVersion
            {
                Id = 1,
                Version = CurrentSchemaVersion,
                AppliedAtUtc = DateTimeOffset.UtcNow
            });
            database.BootstrapStates.Add(new BootstrapState
            {
                Id = 1,
                IsCompleted = false
            });
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await UpgradeSchemaAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await roleManager.RoleExistsAsync("PlatformAdmin").ConfigureAwait(false))
        {
            var result = await roleManager.CreateAsync(new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = "PlatformAdmin",
                NormalizedName = "PLATFORMADMIN"
            }).ConfigureAwait(false);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    "The platform administrator role could not be initialized.");
            }
        }
    }

    private async Task UpgradeSchemaAsync(CancellationToken cancellationToken)
    {
        DatabaseSchemaVersion? marker;
        BootstrapState? bootstrap;
        try
        {
            marker = await database.DatabaseSchemaVersions
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == 1, cancellationToken)
                .ConfigureAwait(false);
            bootstrap = await database.BootstrapStates
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == 1, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (
            exception is Microsoft.Data.Sqlite.SqliteException
            or InvalidOperationException)
        {
            throw new InvalidOperationException(
                "The identity database is not a recognized Personal Office Suite schema. "
                + "Restore a known backup or run a reviewed schema migration before starting this version.",
                exception);
        }

        if (marker is null || bootstrap is null)
        {
            throw new InvalidOperationException(
                "The identity database is missing its required bootstrap or schema-version marker.");
        }

        if (marker.Version == 1)
        {
            await MigrateV1ToV2Async(cancellationToken).ConfigureAwait(false);
            marker = await database.DatabaseSchemaVersions
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == 1, cancellationToken)
                .ConfigureAwait(false);
        }

        if (marker?.Version != CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"The identity database schema is unsupported. Expected schema version {CurrentSchemaVersion}.");
        }
    }

    /// <summary>
    /// Version 2 adds the workspace document catalog. Content-addressed blobs and
    /// immutable version manifests remain in LocalResourceStore. SQLite DDL and
    /// schema-marker advancement commit in one transaction.
    /// </summary>
    private async Task MigrateV1ToV2Async(CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        await database.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "WorkspaceDocuments" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_WorkspaceDocuments" PRIMARY KEY,
                "WorkspaceId" TEXT NOT NULL,
                "OwnerUserId" TEXT NOT NULL,
                "EngineId" TEXT NOT NULL,
                "ResourceId" TEXT NOT NULL,
                "ResourceType" TEXT NOT NULL,
                "Title" TEXT NOT NULL,
                "FileName" TEXT NOT NULL,
                "ContentType" TEXT NOT NULL,
                "CurrentVersion" INTEGER NOT NULL,
                "ContentSha256" TEXT NOT NULL,
                "ByteLength" INTEGER NOT NULL,
                "Status" TEXT NOT NULL,
                "VersionToken" TEXT NOT NULL,
                "CreatedAtUtc" INTEGER NOT NULL,
                "UpdatedAtUtc" INTEGER NOT NULL,
                "DeletedAtUtc" INTEGER NULL,
                CONSTRAINT "FK_WorkspaceDocuments_Workspaces_WorkspaceId"
                    FOREIGN KEY ("WorkspaceId") REFERENCES "Workspaces" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_WorkspaceDocuments_AspNetUsers_OwnerUserId"
                    FOREIGN KEY ("OwnerUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "AK_WorkspaceDocuments_WorkspaceId_ResourceId"
                    UNIQUE ("WorkspaceId", "ResourceId")
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await database.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_WorkspaceDocuments_WorkspaceId_CreatedAtUtc"
                ON "WorkspaceDocuments" ("WorkspaceId", "CreatedAtUtc");
            CREATE INDEX IF NOT EXISTS "IX_WorkspaceDocuments_OwnerUserId"
                ON "WorkspaceDocuments" ("OwnerUserId");
            """,
            cancellationToken).ConfigureAwait(false);

        var changed = await database.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "DatabaseSchemaVersions"
            SET "Version" = {CurrentSchemaVersion},
                "AppliedAtUtc" = {DateTimeOffset.UtcNow.UtcDateTime.Ticks}
            WHERE "Id" = 1 AND "Version" = 1
            """,
            cancellationToken).ConfigureAwait(false);

        if (changed != 1)
        {
            var current = await database.DatabaseSchemaVersions
                .AsNoTracking()
                .Where(item => item.Id == 1)
                .Select(item => item.Version)
                .SingleOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (current != CurrentSchemaVersion)
            {
                throw new InvalidOperationException(
                    "The identity schema changed concurrently; restart after confirming the database version.");
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
