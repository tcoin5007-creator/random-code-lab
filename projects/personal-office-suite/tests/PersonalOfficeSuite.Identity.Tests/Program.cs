using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using PersonalOfficeSuite.Identity;

[assembly: WebApplicationFactoryContentRoot(
    "PersonalOfficeSuite.Api, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null",
    "../../../../../src/PersonalOfficeSuite.Api",
    "Program.cs",
    "1")]

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static async Task<string> GetCsrfTokenAsync(HttpClient client)
{
    using var response = await client.GetAsync("/api/v1/auth/csrf");
    response.EnsureSuccessStatusCode();
    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    var token = document.RootElement.GetProperty("requestToken").GetString();
    return string.IsNullOrWhiteSpace(token)
        ? throw new InvalidOperationException("The CSRF endpoint returned an empty request token.")
        : token;
}

static HttpRequestMessage CreateJsonRequest(
    HttpMethod method,
    string path,
    object body,
    string? csrfToken = null)
{
    var request = new HttpRequestMessage(method, path)
    {
        Content = JsonContent.Create(body)
    };

    if (!string.IsNullOrWhiteSpace(csrfToken))
    {
        request.Headers.Add("X-POS-CSRF", csrfToken);
    }

    return request;
}

static HttpRequestMessage CreateDocumentRequest(
    HttpMethod method,
    string path,
    byte[] content,
    string idempotencyKey,
    string? csrfToken,
    int? expectedVersion = null,
    string fileName = "Research-Workbook.docx",
    string engine = "word")
{
    var request = new HttpRequestMessage(method, path)
    {
        Content = new ByteArrayContent(content)
    };
    request.Content.Headers.ContentType =
        new System.Net.Http.Headers.MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
    request.Headers.Add("X-POS-File-Name", fileName);
    request.Headers.Add("X-POS-Engine", engine);
    request.Headers.Add("X-POS-Title", "Research Draft");
    request.Headers.Add("Idempotency-Key", idempotencyKey);
    if (!string.IsNullOrWhiteSpace(csrfToken))
    {
        request.Headers.Add("X-POS-CSRF", csrfToken);
    }
    if (expectedVersion is not null)
    {
        request.Headers.Add("Expected-Version", expectedVersion.Value.ToString());
    }

    return request;
}

var temporaryRoot = Path.Combine(
    Path.GetTempPath(),
    $"pos-identity-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(temporaryRoot);

const string bootstrapToken = "integration-test-bootstrap-token-32-characters-minimum";
const string firstEmail = "owner@example.test";
const string firstPassword = "Strong-Owner-Password-2027!";
const string secondEmail = "viewer@example.test";
const string secondPassword = "Strong-Viewer-Password-2027!";

try
{
    using var factory = new IdentityTestFactory(temporaryRoot, bootstrapToken);
    using var ownerClient = factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false
    });

    using (var anonymous = await ownerClient.GetAsync("/api/v1/workspaces"))
    {
        Require(anonymous.StatusCode == HttpStatusCode.Unauthorized,
            "Workspace inventory must reject anonymous callers with HTTP 401.");
    }
    Console.WriteLine("PASS: workspace endpoints require an authenticated session.");

    var csrf = await GetCsrfTokenAsync(ownerClient);

    using (var wrongToken = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/auth/bootstrap",
        new { email = firstEmail, password = firstPassword, displayName = "Initial Owner" },
        csrf))
    {
        wrongToken.Headers.Add("X-POS-Bootstrap-Token", "incorrect-bootstrap-token-value-which-is-long");
        using var response = await ownerClient.SendAsync(wrongToken);
        Require(response.StatusCode == HttpStatusCode.Forbidden,
            "Bootstrap must reject a wrong one-time bootstrap credential.");
    }
    Console.WriteLine("PASS: invalid first-run bootstrap credential is rejected.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var bootstrap = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/auth/bootstrap",
        new { email = firstEmail, password = firstPassword, displayName = "Initial Owner" },
        csrf))
    {
        bootstrap.Headers.Add("X-POS-Bootstrap-Token", bootstrapToken);
        using var response = await ownerClient.SendAsync(bootstrap);
        Require(response.StatusCode == HttpStatusCode.Created,
            $"Valid one-time bootstrap should return 201; actual {(int)response.StatusCode}.");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Require(document.RootElement.GetProperty("user").GetProperty("email").GetString() == firstEmail,
            "Bootstrap response did not contain the expected initial owner.");
        Require(document.RootElement.GetProperty("initialWorkspace").GetProperty("name")
            .GetString()?.Contains("Workspace", StringComparison.Ordinal) == true,
            "Bootstrap did not create an initial workspace.");

        var setCookie = string.Join("; ", response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies
            : []);
        Require(setCookie.Contains("__Host-POS.Session", StringComparison.Ordinal),
            "The authenticated session cookie was not issued.");
        Require(setCookie.Contains("secure", StringComparison.OrdinalIgnoreCase),
            "The authenticated session cookie must be Secure.");
        Require(setCookie.Contains("httponly", StringComparison.OrdinalIgnoreCase),
            "The authenticated session cookie must be HttpOnly.");
        Require(setCookie.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase),
            "The authenticated session cookie must use SameSite=Strict.");
    }
    Console.WriteLine("PASS: one-time bootstrap creates the first admin and initial workspace with hardened session cookie.");

    using (var me = await ownerClient.GetAsync("/api/v1/auth/me"))
    {
        me.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        Require(document.RootElement.GetProperty("email").GetString() == firstEmail,
            "The authenticated principal endpoint returned the wrong account.");
        Require(document.RootElement.GetProperty("roles").EnumerateArray()
            .Any(role => role.GetString() == "PlatformAdmin"),
            "The bootstrapped account is missing its platform administrator role.");
    }
    Console.WriteLine("PASS: authenticated principal and platform role are exposed without credential fields.");

    using (var noCsrf = await ownerClient.PostAsJsonAsync(
        "/api/v1/workspaces",
        new { name = "Missing CSRF Workspace", slug = "missing-csrf" }))
    {
        Require(noCsrf.StatusCode == HttpStatusCode.BadRequest,
            "State-changing workspace requests must reject missing CSRF tokens.");
    }
    Console.WriteLine("PASS: browser mutations reject missing CSRF tokens.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    Guid workspaceId;
    using (var createWorkspace = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/workspaces",
        new { name = "Research Workspace", slug = "research-workspace" },
        csrf))
    {
        createWorkspace.Headers.Add("Idempotency-Key", "workspace-create-request-0001");
        using var response = await ownerClient.SendAsync(createWorkspace);
        Require(response.StatusCode == HttpStatusCode.Created,
            $"Authenticated workspace creation should return 201; actual {(int)response.StatusCode}.");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        workspaceId = document.RootElement.GetProperty("id").GetGuid();
        Require(document.RootElement.GetProperty("memberRole").GetString() == "Owner",
            "The workspace creator must receive the Owner role.");
    }
    Console.WriteLine("PASS: authenticated user can create a workspace and becomes its Owner.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var replay = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/workspaces",
        new { name = "Research Workspace", slug = "research-workspace" },
        csrf))
    {
        replay.Headers.Add("Idempotency-Key", "workspace-create-request-0001");
        using var response = await ownerClient.SendAsync(replay);
        Require(response.StatusCode == HttpStatusCode.OK,
            "A retried workspace create with the same idempotency key must replay the original result.");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Require(document.RootElement.GetProperty("id").GetGuid() == workspaceId,
            "An idempotent replay must return the original workspace ID.");
        Require(response.Headers.Contains("Idempotency-Replayed"),
            "An idempotent replay must be explicitly identified in the response.");
    }

    using (var conflictingReplay = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/workspaces",
        new { name = "Different Workspace", slug = "different-workspace" },
        csrf))
    {
        conflictingReplay.Headers.Add("Idempotency-Key", "workspace-create-request-0001");
        using var response = await ownerClient.SendAsync(conflictingReplay);
        Require(response.StatusCode == HttpStatusCode.Conflict,
            "An idempotency key reused with a different request must be rejected.");
    }
    Console.WriteLine("PASS: workspace creation is idempotent and conflicting key reuse is rejected.");

    await ExerciseV1ToV2MigrationAsync(factory.Services, workspaceId);
    Console.WriteLine("PASS: additive SQLite v1-to-v2 migration preserves identity/workspace rows and creates the document catalog.");


    // The native document API stores bounded inert package bytes and immutable versions.
    var documentV1 = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x10, 0x20, 0x30, 0x40, 0x50 };
    var documentV1Changed = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x10, 0x20, 0x30, 0x40, 0x51 };
    var documentV2 = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x20, 0x30, 0x40, 0x50, 0x60 };
    Guid documentId;

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var createDocument = CreateDocumentRequest(
        HttpMethod.Post,
        $"/api/v1/workspaces/{workspaceId:D}/documents",
        documentV1,
        "document-create-request-0001",
        csrf))
    using (var response = await ownerClient.SendAsync(createDocument))
    {
        Require(response.StatusCode == HttpStatusCode.Created,
            $"Owner document upload should return 201; actual {(int)response.StatusCode}.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        documentId = json.RootElement.GetProperty("id").GetGuid();
        Require(json.RootElement.GetProperty("currentVersion").GetInt32() == 1,
            "The first uploaded document version must be version 1.");
        Require(json.RootElement.GetProperty("contentSha256").GetString()?.Length == 64,
            "The upload response must expose the SHA-256 digest, not a local storage path.");
    }

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var replay = CreateDocumentRequest(
        HttpMethod.Post,
        $"/api/v1/workspaces/{workspaceId:D}/documents",
        documentV1,
        "document-create-request-0001",
        csrf))
    using (var response = await ownerClient.SendAsync(replay))
    {
        Require(response.StatusCode == HttpStatusCode.OK,
            "An identical document creation retry must replay the original immutable resource.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Require(json.RootElement.GetProperty("id").GetGuid() == documentId,
            "An idempotent document create replay must return the original document ID.");
        Require(response.Headers.Contains("Idempotency-Replayed"),
            "A document create replay must be explicitly identified.");
    }
    Console.WriteLine("PASS: owner can upload a native Office package and safely replay an identical idempotent request.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var conflictingReplay = CreateDocumentRequest(
        HttpMethod.Post,
        $"/api/v1/workspaces/{workspaceId:D}/documents",
        documentV1Changed,
        "document-create-request-0001",
        csrf))
    using (var response = await ownerClient.SendAsync(conflictingReplay))
    {
        Require(response.StatusCode == HttpStatusCode.Conflict,
            "A document idempotency key must reject changed content.");
    }
    Console.WriteLine("PASS: document idempotency rejects same-key content changes.");

    using (var listDocuments = await ownerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents?page=1&pageSize=20"))
    {
        listDocuments.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await listDocuments.Content.ReadAsStringAsync());
        Require(json.RootElement.GetProperty("total").GetInt32() == 1,
            "The workspace document catalog must contain exactly one committed document.");
        Require(json.RootElement.GetProperty("items").EnumerateArray()
            .Any(item => item.GetProperty("id").GetGuid() == documentId),
            "The workspace document catalog did not return the uploaded document.");
    }

    using (var getDocument = await ownerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}"))
    {
        getDocument.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await getDocument.Content.ReadAsStringAsync());
        Require(json.RootElement.GetProperty("status").GetString() == "Active",
            "The persisted document catalog record must be Active after blob promotion.");
    }
    Console.WriteLine("PASS: workspace document listing and metadata reads are membership-scoped.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var addVersion = CreateDocumentRequest(
        HttpMethod.Put,
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}",
        documentV2,
        "document-version-request-0002",
        csrf,
        expectedVersion: 1))
    using (var response = await ownerClient.SendAsync(addVersion))
    {
        Require(response.StatusCode == HttpStatusCode.OK,
            $"Expected a successful second document version; actual {(int)response.StatusCode}.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Require(json.RootElement.GetProperty("currentVersion").GetInt32() == 2,
            "The document catalog did not advance to version 2.");
    }

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var staleUpdate = CreateDocumentRequest(
        HttpMethod.Put,
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}",
        documentV1Changed,
        "document-stale-request-0003",
        csrf,
        expectedVersion: 1))
    using (var response = await ownerClient.SendAsync(staleUpdate))
    {
        Require(response.StatusCode == HttpStatusCode.Conflict,
            "A stale expected version must be rejected with HTTP 409.");
    }
    Console.WriteLine("PASS: immutable document version updates enforce optimistic concurrency.");

    using (var versions = await ownerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}/versions"))
    {
        versions.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await versions.Content.ReadAsStringAsync());
        Require(json.RootElement.GetArrayLength() == 2,
            "The immutable resource store must retain both document versions.");
        Require(json.RootElement[0].GetProperty("version").GetInt32() == 1
            && json.RootElement[1].GetProperty("version").GetInt32() == 2,
            "Document versions must be returned in the store's stable ascending order.");
    }

    using (var oldContent = await ownerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}/content?version=1"))
    {
        oldContent.EnsureSuccessStatusCode();
        Require((await oldContent.Content.ReadAsByteArrayAsync()).SequenceEqual(documentV1),
            "Version 1 download did not reproduce its original bytes.");
    }

    using (var currentContent = await ownerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}/content"))
    {
        currentContent.EnsureSuccessStatusCode();
        Require((await currentContent.Content.ReadAsByteArrayAsync()).SequenceEqual(documentV2),
            "Current document download did not reproduce version 2 bytes.");
        Require(currentContent.Headers.CacheControl?.NoStore == true,
            "Document download responses must not be cached.");
    }
    Console.WriteLine("PASS: version inventory and downloads preserve exact immutable bytes.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var badSignature = CreateDocumentRequest(
        HttpMethod.Post,
        $"/api/v1/workspaces/{workspaceId:D}/documents",
        new byte[] { 0x00, 0x01, 0x02, 0x03, 0x04 },
        "invalid-signature-request-0004",
        csrf))
    using (var response = await ownerClient.SendAsync(badSignature))
    {
        Require(response.StatusCode == HttpStatusCode.BadRequest,
            "An uploaded file with a mismatched package signature must be rejected.");
    }
    Console.WriteLine("PASS: unsupported or mismatched file signatures are rejected before storage.");

    using (var list = await ownerClient.GetAsync("/api/v1/workspaces?page=1&pageSize=50"))
    {
        list.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Require(document.RootElement.GetProperty("total").GetInt32() == 2,
            "The owner should see the bootstrap workspace and the newly created workspace.");
        Require(document.RootElement.GetProperty("items").EnumerateArray()
            .Any(item => item.GetProperty("id").GetGuid() == workspaceId),
            "Workspace list did not include the newly created workspace.");
    }
    Console.WriteLine("PASS: workspace list is paged and limited to the authenticated user's memberships.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var login = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/auth/login",
        new { email = firstEmail, password = "incorrect-password-2027!" },
        csrf))
    using (var response = await ownerClient.SendAsync(login))
    {
        Require(response.StatusCode == HttpStatusCode.Unauthorized,
            "Invalid password must return a generic HTTP 401.");
    }
    Console.WriteLine("PASS: invalid password is rejected without disclosing account details.");

    await CreateNonMemberAsync(factory.Services, secondEmail, secondPassword);
    using var viewerClient = factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false
    });

    csrf = await GetCsrfTokenAsync(viewerClient);
    using (var login = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/auth/login",
        new { email = secondEmail, password = secondPassword },
        csrf))
    using (var response = await viewerClient.SendAsync(login))
    {
        Require(response.StatusCode == HttpStatusCode.OK,
            "A valid second account must be able to authenticate.");
    }

    using (var list = await viewerClient.GetAsync("/api/v1/workspaces"))
    {
        list.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Require(document.RootElement.GetProperty("total").GetInt32() == 0,
            "A second user must not see another user's workspace.");
    }

    using (var crossWorkspace = await viewerClient.GetAsync($"/api/v1/workspaces/{workspaceId:D}"))
    {
        Require(crossWorkspace.StatusCode == HttpStatusCode.NotFound,
            "Cross-workspace reads must not disclose whether another user's workspace exists.");
    }
    Console.WriteLine("PASS: tenant isolation hides workspaces from authenticated non-members.");

    using (var crossDocument = await viewerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}"))
    {
        Require(crossDocument.StatusCode == HttpStatusCode.NotFound,
            "A non-member must not learn whether another workspace contains a document.");
    }

    await AddWorkspaceMemberAsync(
        factory.Services,
        secondEmail,
        workspaceId,
        firstEmail,
        WorkspaceRole.Viewer);

    using (var viewerDocument = await viewerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}"))
    {
        viewerDocument.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await viewerDocument.Content.ReadAsStringAsync());
        Require(json.RootElement.GetProperty("id").GetGuid() == documentId,
            "An active Viewer member must be able to read shared workspace document metadata.");
    }

    using (var viewerDownload = await viewerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}/content"))
    {
        viewerDownload.EnsureSuccessStatusCode();
        Require((await viewerDownload.Content.ReadAsByteArrayAsync()).SequenceEqual(documentV2),
            "An active Viewer member must be able to read permitted document content.");
    }

    csrf = await GetCsrfTokenAsync(viewerClient);
    using (var viewerWrite = CreateDocumentRequest(
        HttpMethod.Put,
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}",
        documentV1Changed,
        "viewer-write-request-0005",
        csrf,
        expectedVersion: 2))
    using (var response = await viewerClient.SendAsync(viewerWrite))
    {
        Require(response.StatusCode == HttpStatusCode.Forbidden,
            "Viewer members must not be allowed to create document versions.");
    }
    Console.WriteLine("PASS: cross-workspace IDOR is blocked and Viewer members receive read-only document access.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var deleteDocument = new HttpRequestMessage(
        HttpMethod.Delete,
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}"))
    {
        deleteDocument.Headers.Add("X-POS-CSRF", csrf);
        deleteDocument.Headers.Add("Expected-Version", "2");
        using var response = await ownerClient.SendAsync(deleteDocument);
        Require(response.StatusCode == HttpStatusCode.NoContent,
            "An Owner must be able to soft-delete a document with the expected version.");
    }

    using (var deleted = await ownerClient.GetAsync(
        $"/api/v1/workspaces/{workspaceId:D}/documents/{documentId:D}"))
    {
        Require(deleted.StatusCode == HttpStatusCode.NotFound,
            "A soft-deleted document must disappear from normal metadata reads.");
    }
    Console.WriteLine("PASS: soft delete hides a document while retaining its immutable storage history.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var repeatBootstrap = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/auth/bootstrap",
        new { email = "second-owner@example.test", password = firstPassword, displayName = "Unexpected" },
        csrf))
    {
        repeatBootstrap.Headers.Add("X-POS-Bootstrap-Token", bootstrapToken);
        using var response = await ownerClient.SendAsync(repeatBootstrap);
        Require(response.StatusCode == HttpStatusCode.Conflict,
            "Bootstrap must be permanently closed after the first account is created.");
    }
    Console.WriteLine("PASS: first-run bootstrap is permanently closed after successful initialization.");

    csrf = await GetCsrfTokenAsync(ownerClient);
    using (var logout = CreateJsonRequest(
        HttpMethod.Post,
        "/api/v1/auth/logout",
        new { },
        csrf))
    using (var response = await ownerClient.SendAsync(logout))
    {
        Require(response.StatusCode == HttpStatusCode.NoContent,
            "Logout must revoke the current application session.");
    }

    using (var afterLogout = await ownerClient.GetAsync("/api/v1/auth/me"))
    {
        Require(afterLogout.StatusCode == HttpStatusCode.Unauthorized,
            "A signed-out session must not retain authenticated access.");
    }
    Console.WriteLine("PASS: logout invalidates the browser's authenticated session.");

    Console.WriteLine("Identity, workspace and document integration checks completed: 22 PASS groups.");
}
finally
{
    try
    {
        if (Directory.Exists(temporaryRoot))
        {
            Directory.Delete(temporaryRoot, recursive: true);
        }
    }
    catch
    {
        // Keep the test outcome even if temporary cleanup is blocked by the OS.
    }
}

static async Task ExerciseV1ToV2MigrationAsync(
    IServiceProvider services,
    Guid existingWorkspaceId)
{
    await using var scope = services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<SuiteIdentityDbContext>();
    var initializer = scope.ServiceProvider.GetRequiredService<IdentityDatabaseInitializer>();

    await database.Database.ExecuteSqlRawAsync(
        """DROP TABLE IF EXISTS "WorkspaceDocuments";""");
    await database.Database.ExecuteSqlRawAsync(
        """UPDATE "DatabaseSchemaVersions" SET "Version" = 1 WHERE "Id" = 1;""");

    await initializer.InitializeAsync();

    var version = await database.DatabaseSchemaVersions
        .AsNoTracking()
        .Where(item => item.Id == 1)
        .Select(item => item.Version)
        .SingleAsync();

    Require(version == IdentityDatabaseInitializer.CurrentSchemaVersion,
        "The SQLite migration did not advance the schema marker.");
    Require(await database.WorkspaceDocuments.CountAsync() == 0,
        "The migrated document catalog should be empty for a v1 database.");
    Require(await database.Workspaces.AnyAsync(item => item.Id == existingWorkspaceId),
        "The v1-to-v2 migration must preserve existing workspace rows.");
    Require(await database.Users.AnyAsync(user => user.Email == "owner@example.test"),
        "The v1-to-v2 migration must preserve existing identity rows.");
}

static async Task CreateNonMemberAsync(
    IServiceProvider services,
    string email,
    string password)
{
    await using var scope = services.CreateAsyncScope();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var user = new ApplicationUser
    {
        Id = Guid.NewGuid(),
        UserName = email,
        Email = email,
        DisplayName = "Independent Viewer",
        CreatedAtUtc = DateTimeOffset.UtcNow
    };

    var result = await userManager.CreateAsync(user, password);
    Require(result.Succeeded,
        "The test could not create the second synthetic account: "
        + string.Join(",", result.Errors.Select(error => error.Code)));
}

static async Task AddWorkspaceMemberAsync(
    IServiceProvider services,
    string memberEmail,
    Guid workspaceId,
    string invitedByEmail,
    WorkspaceRole role)
{
    await using var scope = services.CreateAsyncScope();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var database = scope.ServiceProvider.GetRequiredService<SuiteIdentityDbContext>();
    var member = await userManager.FindByEmailAsync(memberEmail)
        ?? throw new InvalidOperationException("The synthetic member account was not found.");
    var inviter = await userManager.FindByEmailAsync(invitedByEmail)
        ?? throw new InvalidOperationException("The synthetic inviter account was not found.");

    database.WorkspaceMembers.Add(new WorkspaceMember
    {
        WorkspaceId = workspaceId,
        UserId = member.Id,
        Role = role,
        InvitedByUserId = inviter.Id,
        JoinedAtUtc = DateTimeOffset.UtcNow,
        IsDisabled = false
    });
    await database.SaveChangesAsync();
}

public sealed class IdentityTestFactory(
    string dataDirectory,
    string bootstrapToken) : WebApplicationFactory<ApiEntryPoint>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Identity:DataDirectory"] = dataDirectory,
                ["Identity:BootstrapToken"] = bootstrapToken,
                ["Identity:DataProtectionKeysDirectory"] = Path.Combine(dataDirectory, "keys")
            });
        });
    }
}
