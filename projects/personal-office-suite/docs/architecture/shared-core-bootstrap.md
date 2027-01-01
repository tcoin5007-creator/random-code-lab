# Shared Core Bootstrap — Phase 1.0

## Delivered in this branch

The initial executable slice introduces:
- A .NET 10 API host.
- A shared engine descriptor contract.
- A registry for the six approved product engines.
- A liveness endpoint.
- Versioned system-status and engine-discovery endpoints.
- A dependency-free contract-check executable.
- A local HTTP smoke test.
- A dedicated CI workflow.

## Explicit status

The six engines are registered as `partial` because each now has at least one bounded implementation slice. The descriptors remain metadata; they do not claim that any engine is feature-complete or has Microsoft Office parity.

A first identity and workspace API slice is implemented on branch `pos/core-identity-workspaces`, stacked after the web dashboard PR #28. It uses ASP.NET Core Identity with a local SQLite store, a first-run-only administrator bootstrap token, secure application cookies, antiforgery request tokens, authentication rate limits, password lockout, workspace membership and server-side workspace isolation. The API exposes login/logout/me and workspace create/list/read endpoints; it does not expose document content or upload endpoints. This branch remains pending exact-head CI and independent review.

The identity database bootstrap uses EF Core EnsureCreated only for an empty database and records schema version 1. Unknown non-empty schemas fail closed. This is not yet an upgrade-migration system. Data Protection keys are persisted in a local directory but are not yet encrypted at rest. Production schema migration/restore, key encryption, account recovery/MFA, workspace membership administration, PostgreSQL, HTTPS deployment and security review remain open.

## Endpoints

| Method | Path | Purpose |
|---|---|---|
| GET | `/health/live` | Process liveness |
| GET | `/api/v1/system/status` | Foundation phase and engine registry |
| GET | `/api/v1/engines` | Engine discovery metadata |\n| GET | `/api/v1/auth/csrf` | Issue antiforgery cookie and request token |\n| POST | `/api/v1/auth/bootstrap` | One-time first administrator bootstrap |\n| POST | `/api/v1/auth/login` | Create authenticated session with rate limit and lockout |\n| GET | `/api/v1/auth/me` | Current authenticated principal |\n| POST | `/api/v1/auth/logout` | Revoke current session (CSRF required) |\n| GET | `/api/v1/workspaces` | List only caller memberships |\n| POST | `/api/v1/workspaces` | Create workspace and Owner membership (CSRF required) |\n| GET | `/api/v1/workspaces/{workspaceId}` | Read workspace only if caller is a member |

The liveness endpoint does not claim database or object-storage readiness. Readiness checks will be added when external dependencies are introduced.

## Local build

From `projects/personal-office-suite/`:

```bash
dotnet restore src/PersonalOfficeSuite.Api/PersonalOfficeSuite.Api.csproj
dotnet build src/PersonalOfficeSuite.Api/PersonalOfficeSuite.Api.csproj --configuration Release
dotnet build tests/PersonalOfficeSuite.ContractChecks/PersonalOfficeSuite.ContractChecks.csproj --configuration Release
dotnet run --project tests/PersonalOfficeSuite.ContractChecks/PersonalOfficeSuite.ContractChecks.csproj --configuration Release
python scripts/smoke_test_api.py
```

## Next engineering gate

Before adding user data or Office file processing:
1. Add workspace identity and authorization middleware.
2. Define the storage and immutable-version contracts.
3. Add safe file-ingestion and package-inventory services.
4. Add a representative DOCX, XLSX and PPTX synthetic fixture set.
5. Verify package round trips and unknown-part preservation.
6. Complete a security review for parsers and archive handling.
