# Identity and Workspace — Secure First Slice

**Feature groups:** SHR-001, SHR-003 (metadata boundary), SHR-012 (bounded session and authorization controls)  
**Implementation branch:** `pos/core-identity-workspaces`  
**Lifecycle:** VERIFIED for bounded PR #30 exact head `75373dbe1bcb0b62d09d32efa21a5a0e452c6cd2`; independent review and production release gates remain open  
**Runtime:** .NET 10 / ASP.NET Core Identity  
**Persistence:** EF Core SQLite 10.0.16  
**Authentication:** ASP.NET Core Identity cookie scheme

## Purpose

This slice moves the API beyond anonymous engine discovery by establishing a first controlled identity boundary and server-authorized workspace lifecycle. It is deliberately delivered before document upload, document content reads, file editing, mailbox data, or plugin activation.

No public self-registration exists. The first account is provisioned with a one-time bootstrap credential supplied out of band. Once the first user is created, the bootstrap state is closed in the database and cannot be re-opened through the public endpoint.

## Initial setup

The API stores its local identity database and Data Protection key ring outside the source tree.

PowerShell example:

```powershell
$env:POS_DATA_DIRECTORY = Join-Path $env:LOCALAPPDATA "PersonalOfficeSuite"
$env:POS_BOOTSTRAP_TOKEN = [Convert]::ToBase64String(
    [Security.Cryptography.RandomNumberGenerator]::GetBytes(48)
)
dotnet run --project projects/personal-office-suite/src/PersonalOfficeSuite.Api/PersonalOfficeSuite.Api.csproj
```

For the first administrator only, retrieve the CSRF request token and then call `POST /api/v1/auth/bootstrap` with the request token in `X-POS-CSRF`, the one-time bootstrap secret in `X-POS-Bootstrap-Token`, and an email, display name and password in the JSON body. Never put the bootstrap credential in a URL, browser storage, a committed configuration file or a log. Clear the environment variable after successful bootstrap.

Configuration keys `Identity:DataDirectory`, `Identity:DatabasePath`, `Identity:DataProtectionKeysDirectory` and `Identity:BootstrapToken` are also supported. Environment variables are preferred for the bootstrap secret. The database uses SQLite foreign-key enforcement and integer UTC ticks for sortable date/time values.

## API contract

All routes are under `/api/v1`.

| Method | Path | Auth | Purpose |
|---|---|---|---|
| GET | `/auth/csrf` | Anonymous | Issue the antiforgery cookie and return its request token; response is no-store |
| POST | `/auth/bootstrap` | Anonymous + bootstrap secret | Create the first platform administrator, initial workspace and Owner membership; returns 201 |
| POST | `/auth/login` | Anonymous | Verify credentials, apply Identity lockout and create a session; returns 200 or generic 401 |
| GET | `/auth/me` | Session | Return the authenticated user ID, email, display name and role names |
| POST | `/auth/logout` | Session + CSRF | Revoke the current cookie session; returns 204 |
| GET | `/workspaces?page=1&pageSize=25` | Session | List only workspaces where the user has an active membership |
| POST | `/workspaces` | Session + CSRF + `Idempotency-Key` | Create a workspace and an Owner membership for the caller; returns 201; an identical retry replays the resource and a changed request using the same key returns 409 |
| GET | `/workspaces/{workspaceId}` | Session + membership | Read one workspace; non-members receive 404 to avoid resource-existence disclosure |

The workspace page size is clamped to 1–100. The page number is clamped to a minimum of 1. Workspace slugs are unique and limited to lowercase ASCII letters, digits and hyphens.

## Security controls implemented

- The application session cookie is named `__Host-POS.Session`, uses `Secure`, `HttpOnly`, `SameSite=Strict` and `Path=/`, and has a bounded eight-hour lifetime with sliding renewal.
- The antiforgery cookie is `__Host-POS.CSRF`; state-changing browser routes require the request token in `X-POS-CSRF`.
- The bootstrap endpoint requires a configured token of at least 32 characters. Token comparison uses SHA-256 digests and a constant-time comparison.
- Bootstrap has a singleton database claim row updated inside a transaction before account creation. Concurrent first-run requests cannot both claim the bootstrap state.
- Bootstrap and login are rate-limited to eight attempts per minute per remote IP.
- ASP.NET Core Identity applies password policy, password hashing and lockout after five failed attempts for fifteen minutes.
- Workspace queries are scoped on the server to the authenticated user and an active membership. A guessed workspace ID is not sufficient to read its metadata.
- Workspace role and owner relationships are persisted as typed fields and foreign keys; the initial account receives the global `PlatformAdmin` role and owns its initial workspace.
- Audit records contain operation metadata and correlation IDs only. Document bodies, mail bodies, passwords, session tokens and secrets are not audit payloads.
- HTTP security response headers set content-type sniffing protection, a restrictive referrer policy, frame denial and a same-origin Content Security Policy.
- No CORS policy is enabled. Browser access is intended to be same-origin.
- The authentication and workspace features are server-enforced; hiding a button in the web client is not treated as authorization.

## Database bootstrap and migration boundary

Version 1 uses EF Core `EnsureCreated` only when the SQLite database is empty. A singleton schema-version marker is written at creation. If the database is non-empty but does not carry the expected marker/version, startup fails closed instead of guessing or attempting a destructive repair.

This is a safe new-install bootstrap, not an upgrade migration system. Before production schema evolution, the project must add reviewed EF migrations (or an equivalently versioned migration runner), backup-before-upgrade, forward migration, rollback/restore tests and multi-process startup serialization. Do not manually delete the schema marker or database to bypass a version error.

The Data Protection key ring is persisted in the configured data directory so application restarts can validate existing cookies. This first slice does not encrypt that key ring at rest; production deployment must protect it with restrictive filesystem permissions and a certificate/KMS-backed key-encryption policy. Back up the key ring with the identity database and restore them as a coordinated unit.

## Verification

The executable integration harness `tests/PersonalOfficeSuite.Identity.Tests` starts the actual API host using a temporary SQLite database and HTTPS TestServer. Its acceptance profile covers:

1. anonymous workspace API access is rejected;
2. an invalid bootstrap secret is rejected;
3. the valid one-time bootstrap creates an initial administrator and workspace;
4. the session cookie has Secure, HttpOnly and SameSite=Strict attributes;
5. the authenticated principal endpoint returns safe account data and the expected role;
6. a state-changing operation without the antiforgery request token is rejected;
7. workspace creation grants the caller Owner membership;
8. workspace listing returns only the caller's memberships;
9. invalid passwords produce a generic 401 response;
10. an authenticated non-member cannot list or read another user's workspace;
11. workspace creation replays an identical request and rejects a changed body using the same idempotency key;\n12. bootstrap cannot be reused and logout removes authenticated access.

The exact-head .NET workflow builds and runs this harness, the existing API/engine contract checks, frontend tests/build, and the HTTP API smoke test. The bounded PR #30 head `75373dbe1bcb0b62d09d32efa21a5a0e452c6cd2` passed: [.NET/API + frontend + 12 Identity integration groups + HTTP smoke](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976240), [Word regression](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976239), [repository boundary validation](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143970077), and [.NET push verification](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143970058).

## Explicitly not implemented

This slice does not yet provide email verification, password reset, MFA/passkeys, recovery codes, admin user management, session/device inventory and revocation, invitation flows, workspace membership administration, role editing, PostgreSQL server repositories, encrypted Data Protection keys, backup/restore automation, document metadata/content APIs, upload scanning, editors, collaboration or connector credentials.

In particular, **do not expose document upload/read/write routes yet**. The next shared-storage stage must connect immutable resource versions to this identity boundary, require workspace membership and role authorization on every operation, and include cross-workspace IDOR, conflict, cancellation and byte-preservation tests before any document content is exposed.
