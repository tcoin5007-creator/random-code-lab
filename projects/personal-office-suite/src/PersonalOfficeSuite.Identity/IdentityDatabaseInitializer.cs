using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace PersonalOfficeSuite.Identity;

/// <summary>
/// Creates the initial local SQLite schema on an empty data directory.
/// Existing non-empty databases without the expected schema marker fail closed;
/// this initializer deliberately does not pretend to migrate an older schema.
/// Version upgrades must ship reviewed EF migrations and restore tests.
/// </summary>
public sealed class IdentityDatabaseInitializer(
    SuiteIdentityDbContext database,
    RoleManager<IdentityRole<Guid>> roleManager)
{
    public const int CurrentSchemaVersion = 1;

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

            if (marker?.Version != CurrentSchemaVersion || bootstrap is null)
            {
                throw new InvalidOperationException(
                    $"The identity database schema is unsupported. Expected schema version {CurrentSchemaVersion}.");
            }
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
}
