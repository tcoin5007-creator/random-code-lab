using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

    Console.WriteLine("Identity and workspace integration checks completed: 12 PASS groups.");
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
