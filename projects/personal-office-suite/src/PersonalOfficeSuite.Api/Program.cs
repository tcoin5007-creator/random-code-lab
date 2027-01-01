using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PersonalOfficeSuite.Core;
using PersonalOfficeSuite.Identity;
using PersonalOfficeSuite.Api;
using PersonalOfficeSuite.Storage;

var builder = WebApplication.CreateBuilder(args);

var dataDirectory = builder.Configuration["Identity:DataDirectory"]
    ?? Environment.GetEnvironmentVariable("POS_DATA_DIRECTORY")
    ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PersonalOfficeSuite");
Directory.CreateDirectory(dataDirectory);

var databasePath = builder.Configuration["Identity:DatabasePath"]
    ?? Path.Combine(dataDirectory, "identity.db");
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);

var connectionString = builder.Configuration.GetConnectionString("IdentityStore")
    ?? new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadWriteCreate,
        Cache = Microsoft.Data.Sqlite.SqliteCacheMode.Shared,
        Pooling = true,
        ForeignKeys = true,
        DefaultTimeout = 15
    }.ToString();

var keyDirectory = builder.Configuration["Identity:DataProtectionKeysDirectory"]
    ?? Path.Combine(dataDirectory, "data-protection-keys");
Directory.CreateDirectory(keyDirectory);

builder.Services
    .AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory))
    .SetApplicationName("PersonalOfficeSuite");

builder.Services.AddDbContext<SuiteIdentityDbContext>(options =>
    options.UseSqlite(connectionString, sqlite => sqlite.CommandTimeout(30)));

builder.Services.AddScoped<IdentityDatabaseInitializer>();

var resourceStoreRoot = builder.Configuration["Storage:RootPath"]
    ?? Environment.GetEnvironmentVariable("POS_RESOURCE_STORE_DIRECTORY")
    ?? Path.Combine(dataDirectory, "resources");
builder.Services.AddSingleton(new LocalResourceStore(
    resourceStoreRoot,
    new LocalResourceStoreOptions(
        MaximumBlobBytes: WorkspaceDocumentEndpoints.MaximumDocumentBytes)));

builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Password.RequiredUniqueChars = 4;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.SignIn.RequireConfirmedEmail = false;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<SuiteIdentityDbContext>()
    .AddSignInManager();

builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddCookie(IdentityConstants.ApplicationScheme, options =>
    {
        options.Cookie.Name = "__Host-POS.Session";
        options.Cookie.Path = "/";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.IsEssential = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.ReturnUrlParameter = string.Empty;
        options.Events.OnValidatePrincipal = SecurityStampValidator.ValidatePrincipalAsync;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-POS-CSRF";
    options.Cookie.Name = "__Host-POS.CSRF";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.IsEssential = true;
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("authentication", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 8,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            }));
});

builder.Services.AddHealthChecks();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<IdentityDatabaseInitializer>();
    await initializer.InitializeAsync();
}

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; "
        + "connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks(
    "/health/live",
    new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
    {
        Predicate = _ => false
    });

app.MapGet("/api/v1/system/status", () =>
{
    var response = new SystemStatus(
        ProductName: "Personal Office Suite",
        ServiceName: "personal-office-suite-api",
        Phase: "workspace-runtime",
        LifecycleStatus: "operational",
        ApiVersion: "v1",
        Engines: EngineRegistry.GetAll());

    return Results.Ok(response);
});

app.MapGet("/api/v1/engines", () => Results.Ok(EngineRegistry.GetAll()));

var auth = app.MapGroup("/api/v1/auth");

auth.MapGet("/csrf", (HttpContext httpContext, IAntiforgery antiforgery) =>
{
    var tokens = antiforgery.GetAndStoreTokens(httpContext);
    httpContext.Response.Headers["Cache-Control"] = "no-store";
    return Results.Ok(new CsrfTokenResponse(tokens.RequestToken ?? string.Empty));
})
.AllowAnonymous();

auth.MapPost("/bootstrap", async Task<IResult> (
    HttpContext httpContext,
    BootstrapRequest request,
    IConfiguration configuration,
    SuiteIdentityDbContext database,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IAntiforgery antiforgery,
    CancellationToken cancellationToken) =>
{
    var csrfFailure = await ValidateCsrfAsync(httpContext, antiforgery);
    if (csrfFailure is not null)
    {
        return csrfFailure;
    }

    var configuredToken = configuration["Identity:BootstrapToken"]
        ?? Environment.GetEnvironmentVariable("POS_BOOTSTRAP_TOKEN");
    var suppliedToken = httpContext.Request.Headers["X-POS-Bootstrap-Token"].ToString();

    if (!IsValidBootstrapToken(configuredToken, suppliedToken))
    {
        return Results.Problem(
            title: "Bootstrap is unavailable",
            detail: "The one-time bootstrap credential is invalid or has not been configured.",
            statusCode: StatusCodes.Status403Forbidden);
    }

    if (!IsValidEmail(request.Email)
        || string.IsNullOrWhiteSpace(request.DisplayName)
        || request.DisplayName.Trim().Length > 120
        || string.IsNullOrEmpty(request.Password)
        || request.Password.Length > 256
        || request.Password.Length < 12)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["request"] = ["A valid email, display name (1–120 characters) and password (12–256 characters) are required."]
        });
    }

    await using var transaction = await database.Database
        .BeginTransactionAsync(cancellationToken);

    // Claim the singleton bootstrap row before reading the user table. This
    // serializes concurrent first-run attempts at the SQLite write boundary.
    var claimed = await database.BootstrapStates
        .Where(state => state.Id == 1 && !state.IsCompleted)
        .ExecuteUpdateAsync(
            setters => setters
                .SetProperty(state => state.IsCompleted, true)
                .SetProperty(state => state.CompletedAtUtc, (DateTimeOffset?)DateTimeOffset.UtcNow),
            cancellationToken);

    if (claimed != 1)
    {
        return Results.Conflict(new { code = "bootstrap_already_completed" });
    }

    var existingUsers = await userManager.Users.CountAsync(cancellationToken);
    if (existingUsers != 0)
    {
        await transaction.RollbackAsync(cancellationToken);
        return Results.Conflict(new { code = "bootstrap_already_completed" });
    }

    var email = request.Email.Trim();
    var user = new ApplicationUser
    {
        Id = Guid.NewGuid(),
        UserName = email,
        Email = email,
        DisplayName = request.DisplayName.Trim(),
        EmailConfirmed = false,
        IsDisabled = false,
        CreatedAtUtc = DateTimeOffset.UtcNow
    };

    var createResult = await userManager.CreateAsync(user, request.Password);
    if (!createResult.Succeeded)
    {
        await transaction.RollbackAsync(cancellationToken);
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["password"] = createResult.Errors
                .Select(error => error.Code)
                .Distinct(StringComparer.Ordinal)
                .ToArray()
        });
    }

    var roleResult = await userManager.AddToRoleAsync(user, "PlatformAdmin");
    if (!roleResult.Succeeded)
    {
        await transaction.RollbackAsync(cancellationToken);
        return Results.Problem(
            title: "Bootstrap could not be completed",
            detail: "The initial account could not be assigned its platform role.",
            statusCode: StatusCodes.Status500InternalServerError);
    }

    var initialWorkspaceName = user.DisplayName.Length <= 100
        ? $"{user.DisplayName}'s Workspace"
        : $"{user.DisplayName[..100]}'s Workspace";
    var workspace = CreateWorkspace(
        initialWorkspaceName,
        user.Id,
        role: WorkspaceRole.Owner);
    database.Workspaces.Add(workspace);
    database.WorkspaceAuditEvents.Add(new WorkspaceAuditEvent
    {
        WorkspaceId = workspace.Id,
        ActorUserId = user.Id,
        Action = "workspace.created",
        ResourceType = "workspace",
        ResourceId = workspace.Id.ToString("D"),
        CorrelationId = httpContext.TraceIdentifier,
        MetadataJson = "{\"source\":\"initial-bootstrap\"}"
    });

    await database.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    await signInManager.SignInAsync(user, isPersistent: false);

    return Results.Created(
        "/api/v1/auth/me",
        new BootstrapResponse(
            ToUserSummary(user, ["PlatformAdmin"]),
            ToWorkspaceSummary(workspace, WorkspaceRole.Owner)));
})
.AllowAnonymous()
.RequireRateLimiting("authentication");

auth.MapPost("/login", async Task<IResult> (
    HttpContext httpContext,
    LoginRequest request,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IAntiforgery antiforgery) =>
{
    var csrfFailure = await ValidateCsrfAsync(httpContext, antiforgery);
    if (csrfFailure is not null)
    {
        return csrfFailure;
    }

    if (!IsValidEmail(request.Email)
        || string.IsNullOrEmpty(request.Password)
        || request.Password.Length > 256)
    {
        return Results.Unauthorized();
    }

    var user = await userManager.FindByEmailAsync(request.Email.Trim());
    if (user is null || user.IsDisabled)
    {
        return Results.Unauthorized();
    }

    var result = await signInManager.PasswordSignInAsync(
        user,
        request.Password,
        isPersistent: false,
        lockoutOnFailure: true);

    if (!result.Succeeded)
    {
        return Results.Unauthorized();
    }

    var roles = await userManager.GetRolesAsync(user);
    httpContext.Response.Headers["Cache-Control"] = "no-store";
    return Results.Ok(ToUserSummary(user, roles));
})
.AllowAnonymous()
.RequireRateLimiting("authentication");

auth.MapGet("/me", async Task<IResult> (
    ClaimsPrincipal principal,
    UserManager<ApplicationUser> userManager) =>
{
    var user = await userManager.GetUserAsync(principal);
    if (user is null || user.IsDisabled)
    {
        return Results.Unauthorized();
    }

    var roles = await userManager.GetRolesAsync(user);
    return Results.Ok(ToUserSummary(user, roles));
})
.RequireAuthorization();

auth.MapPost("/logout", async Task<IResult> (
    HttpContext httpContext,
    SignInManager<ApplicationUser> signInManager,
    IAntiforgery antiforgery) =>
{
    var csrfFailure = await ValidateCsrfAsync(httpContext, antiforgery);
    if (csrfFailure is not null)
    {
        return csrfFailure;
    }

    await signInManager.SignOutAsync();
    httpContext.Response.Headers["Cache-Control"] = "no-store";
    return Results.NoContent();
})
.RequireAuthorization();

var workspaces = app.MapGroup("/api/v1/workspaces")
    .RequireAuthorization();

workspaces.MapGet("/", async Task<IResult> (
    ClaimsPrincipal principal,
    SuiteIdentityDbContext database,
    UserManager<ApplicationUser> userManager,
    int? page,
    int? pageSize,
    CancellationToken cancellationToken) =>
{
    if (!TryGetUserId(principal, out var userId)
        || !await IsActiveUserAsync(userManager, userId))
    {
        return Results.Unauthorized();
    }

    var currentPage = Math.Max(1, page ?? 1);
    var size = Math.Clamp(pageSize ?? 25, 1, 100);
    var query = database.Workspaces
        .AsNoTracking()
        .Where(workspace =>
            workspace.DeletedAtUtc == null
            && workspace.Members.Any(member =>
                member.UserId == userId && !member.IsDisabled));

    var total = await query.CountAsync(cancellationToken);
    var items = await query
        .OrderByDescending(workspace => workspace.UpdatedAtUtc)
        .Skip((currentPage - 1) * size)
        .Take(size)
        .Select(workspace => new WorkspaceSummary(
            workspace.Id,
            workspace.Name,
            workspace.Slug,
            workspace.OwnerUserId,
            workspace.Members
                .Where(member => member.UserId == userId && !member.IsDisabled)
                .Select(member => member.Role)
                .First(),
            workspace.Status,
            workspace.VersionToken,
            workspace.CreatedAtUtc,
            workspace.UpdatedAtUtc))
        .ToListAsync(cancellationToken);

    return Results.Ok(new PagedWorkspaceResponse(items, currentPage, size, total));
});

workspaces.MapGet("/{workspaceId:guid}", async Task<IResult> (
    Guid workspaceId,
    ClaimsPrincipal principal,
    SuiteIdentityDbContext database,
    UserManager<ApplicationUser> userManager,
    CancellationToken cancellationToken) =>
{
    if (!TryGetUserId(principal, out var userId)
        || !await IsActiveUserAsync(userManager, userId))
    {
        return Results.Unauthorized();
    }

    var workspace = await database.Workspaces
        .AsNoTracking()
        .Where(item =>
            item.Id == workspaceId
            && item.DeletedAtUtc == null
            && item.Members.Any(member =>
                member.UserId == userId && !member.IsDisabled))
        .Select(item => new WorkspaceSummary(
            item.Id,
            item.Name,
            item.Slug,
            item.OwnerUserId,
            item.Members
                .Where(member => member.UserId == userId && !member.IsDisabled)
                .Select(member => member.Role)
                .First(),
            item.Status,
            item.VersionToken,
            item.CreatedAtUtc,
            item.UpdatedAtUtc))
        .SingleOrDefaultAsync(cancellationToken);

    return workspace is null ? Results.NotFound() : Results.Ok(workspace);
});

workspaces.MapPost("/", async Task<IResult> (
    HttpContext httpContext,
    CreateWorkspaceRequest request,
    ClaimsPrincipal principal,
    SuiteIdentityDbContext database,
    UserManager<ApplicationUser> userManager,
    IAntiforgery antiforgery,
    CancellationToken cancellationToken) =>
{
    var csrfFailure = await ValidateCsrfAsync(httpContext, antiforgery);
    if (csrfFailure is not null)
    {
        return csrfFailure;
    }

    if (!TryGetUserId(principal, out var userId)
        || !await IsActiveUserAsync(userManager, userId))
    {
        return Results.Unauthorized();
    }

    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["name"] = ["Workspace name must contain between 1 and 120 characters."]
        });
    }

    var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].ToString().Trim();
    if (!Regex.IsMatch(
        idempotencyKey,
        "^[A-Za-z0-9._:-]{16,128}$",
        RegexOptions.CultureInvariant))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["Idempotency-Key"] = ["An Idempotency-Key containing 16–128 safe ASCII characters is required."]
        });
    }

    if (!string.IsNullOrWhiteSpace(request.Slug)
        && !Regex.IsMatch(
            request.Slug.Trim(),
            "^[A-Za-z0-9]+(?:[-_ ]+[A-Za-z0-9]+)*$",
            RegexOptions.CultureInvariant))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["slug"] = ["Workspace slug contains unsupported characters."]
        });
    }

    var workspaceName = request.Name.Trim();
    var requestedSlug = string.IsNullOrWhiteSpace(request.Slug)
        ? null
        : NormalizeSlug(request.Slug);

    if (requestedSlug is not null && (requestedSlug.Length < 3 || requestedSlug.Length > 96))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["slug"] = ["Workspace slug must contain between 3 and 96 lowercase ASCII letters, digits or hyphens."]
        });
    }

    var requestHash = ComputeWorkspaceRequestHash(workspaceName, requestedSlug);
    const string operation = "workspace.create";

    var previous = await database.IdempotencyRecords
        .AsNoTracking()
        .SingleOrDefaultAsync(
            item => item.ActorUserId == userId
                && item.Operation == operation
                && item.Key == idempotencyKey,
            cancellationToken);

    if (previous is not null)
    {
        if (!string.Equals(previous.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return Results.Conflict(new { code = "idempotency_key_reused_with_different_request" });
        }

        var replay = await FindWorkspaceSummaryAsync(
            database,
            previous.ResourceId,
            userId,
            cancellationToken);
        if (replay is null)
        {
            return Results.Conflict(new { code = "idempotent_resource_no_longer_available" });
        }

        httpContext.Response.Headers["Idempotency-Replayed"] = "true";
        httpContext.Response.Headers["Cache-Control"] = "no-store";
        return Results.Ok(replay);
    }

    var workspace = CreateWorkspace(workspaceName, userId, WorkspaceRole.Owner);
    workspace.Slug = requestedSlug ?? workspace.Slug;

    if (requestedSlug is not null
        && await database.Workspaces.AnyAsync(
            item => item.Slug == requestedSlug,
            cancellationToken))
    {
        return Results.Conflict(new { code = "workspace_slug_already_exists" });
    }

    database.Workspaces.Add(workspace);
    database.WorkspaceAuditEvents.Add(new WorkspaceAuditEvent
    {
        WorkspaceId = workspace.Id,
        ActorUserId = userId,
        Action = "workspace.created",
        ResourceType = "workspace",
        ResourceId = workspace.Id.ToString("D"),
        CorrelationId = httpContext.TraceIdentifier,
        MetadataJson = "{\"source\":\"workspace-api\"}"
    });
    database.IdempotencyRecords.Add(new IdempotencyRecord
    {
        ActorUserId = userId,
        Operation = operation,
        Key = idempotencyKey,
        RequestHash = requestHash,
        ResourceId = workspace.Id,
        CreatedAtUtc = DateTimeOffset.UtcNow
    });

    try
    {
        await database.SaveChangesAsync(cancellationToken);
    }
    catch (DbUpdateException)
    {
        // A concurrent request may have won the same idempotency key. Detach
        // the rejected graph before reading the committed winner.
        database.ChangeTracker.Clear();
        var winner = await database.IdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.ActorUserId == userId
                    && item.Operation == operation
                    && item.Key == idempotencyKey,
                cancellationToken);

        if (winner is not null
            && string.Equals(winner.RequestHash, requestHash, StringComparison.Ordinal))
        {
            var replay = await FindWorkspaceSummaryAsync(
                database,
                winner.ResourceId,
                userId,
                cancellationToken);
            if (replay is not null)
            {
                httpContext.Response.Headers["Idempotency-Replayed"] = "true";
                httpContext.Response.Headers["Cache-Control"] = "no-store";
                return Results.Ok(replay);
            }
        }

        return Results.Conflict(new { code = "workspace_conflict" });
    }

    httpContext.Response.Headers["Cache-Control"] = "no-store";
    return Results.Created(
        $"/api/v1/workspaces/{workspace.Id:D}",
        ToWorkspaceSummary(workspace, WorkspaceRole.Owner));
});

app.MapWorkspaceDocumentEndpoints();

app.Run();

static async Task<IResult?> ValidateCsrfAsync(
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

static bool IsValidBootstrapToken(string? expected, string supplied)
{
    if (string.IsNullOrWhiteSpace(expected) || expected.Length < 32 || supplied.Length < 32)
    {
        return false;
    }

    var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
    var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
    return CryptographicOperations.FixedTimeEquals(expectedHash, suppliedHash);
}

static bool IsValidEmail(string? email) =>
    !string.IsNullOrWhiteSpace(email)
    && email.Length <= 256
    && new EmailAddressAttribute().IsValid(email.Trim());

static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
    Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

static async Task<bool> IsActiveUserAsync(
    UserManager<ApplicationUser> userManager,
    Guid userId)
{
    var user = await userManager.FindByIdAsync(userId.ToString("D"));
    if (user is null || user.IsDisabled)
    {
        return false;
    }

    // Read and evaluate lockout through the Identity store abstraction; this avoids
    // relying on provider translation of nullable DateTimeOffset comparisons.
    return !await userManager.IsLockedOutAsync(user);
}

static string ComputeWorkspaceRequestHash(string name, string? slug)
{
    var canonical = $"{name}\\n{slug ?? string.Empty}";
    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
}

static Task<WorkspaceSummary?> FindWorkspaceSummaryAsync(
    SuiteIdentityDbContext database,
    Guid workspaceId,
    Guid userId,
    CancellationToken cancellationToken) =>
    database.Workspaces
        .AsNoTracking()
        .Where(workspace =>
            workspace.Id == workspaceId
            && workspace.DeletedAtUtc == null
            && workspace.Members.Any(member =>
                member.UserId == userId && !member.IsDisabled))
        .Select(workspace => new WorkspaceSummary(
            workspace.Id,
            workspace.Name,
            workspace.Slug,
            workspace.OwnerUserId,
            workspace.Members
                .Where(member => member.UserId == userId && !member.IsDisabled)
                .Select(member => member.Role)
                .First(),
            workspace.Status,
            workspace.VersionToken,
            workspace.CreatedAtUtc,
            workspace.UpdatedAtUtc))
        .SingleOrDefaultAsync(cancellationToken);

static Workspace CreateWorkspace(string name, Guid ownerUserId, WorkspaceRole role)
{
    var now = DateTimeOffset.UtcNow;
    var workspace = new Workspace
    {
        Id = Guid.NewGuid(),
        Name = name,
        Slug = $"workspace-{Guid.NewGuid():N}"[..22],
        OwnerUserId = ownerUserId,
        Status = "Active",
        VersionToken = Guid.NewGuid(),
        CreatedAtUtc = now,
        UpdatedAtUtc = now
    };
    workspace.Members.Add(new WorkspaceMember
    {
        Id = Guid.NewGuid(),
        WorkspaceId = workspace.Id,
        UserId = ownerUserId,
        Role = role,
        JoinedAtUtc = now,
        IsDisabled = false
    });
    return workspace;
}

static string NormalizeSlug(string raw)
{
    var lower = raw.Trim().ToLowerInvariant();
    var builder = new StringBuilder(lower.Length);
    var previousHyphen = false;

    foreach (var character in lower)
    {
        if (character is >= 'a' and <= 'z' or >= '0' and <= '9')
        {
            builder.Append(character);
            previousHyphen = false;
        }
        else if ((character == '-' || character == '_' || character == ' ') && !previousHyphen && builder.Length > 0)
        {
            builder.Append('-');
            previousHyphen = true;
        }
    }

    return builder.ToString().Trim('-');
}

static WorkspaceSummary ToWorkspaceSummary(Workspace workspace, WorkspaceRole role) =>
    new(
        workspace.Id,
        workspace.Name,
        workspace.Slug,
        workspace.OwnerUserId,
        role,
        workspace.Status,
        workspace.VersionToken,
        workspace.CreatedAtUtc,
        workspace.UpdatedAtUtc);

static AuthenticatedUserSummary ToUserSummary(
    ApplicationUser user,
    IEnumerable<string> roles) =>
    new(
        user.Id,
        user.Email ?? string.Empty,
        user.DisplayName,
        roles.OrderBy(role => role, StringComparer.Ordinal).ToArray());

public sealed record BootstrapRequest(string Email, string Password, string DisplayName);

public sealed record LoginRequest(string Email, string Password);

public sealed record CreateWorkspaceRequest(string Name, string? Slug);

public sealed record CsrfTokenResponse(string RequestToken);

public sealed record BootstrapResponse(
    AuthenticatedUserSummary User,
    WorkspaceSummary InitialWorkspace);

public sealed record PagedWorkspaceResponse(
    IReadOnlyList<WorkspaceSummary> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record SystemStatus(
    string ProductName,
    string ServiceName,
    string Phase,
    string LifecycleStatus,
    string ApiVersion,
    IReadOnlyList<EngineDescriptor> Engines);

public sealed class ApiEntryPoint { }
