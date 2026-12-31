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

The six engines are registered as `planned`. The registry is a discovery contract only; it does not contain Word, Excel, PowerPoint, Outlook, OneNote or Access functionality.

The Word Engine now has a separate DOCX library and local CLI, but this API host still does not expose document upload or editing endpoints. Word is reported as `partial`; Excel, PowerPoint, Outlook, OneNote and Access remain `planned`. The API currently has no authentication, persistence, file upload, mailbox connection, plugin loading or cron execution. These must not be exposed to an untrusted network until their security and authorization layers are implemented.

## Endpoints

| Method | Path | Purpose |
|---|---|---|
| GET | `/health/live` | Process liveness |
| GET | `/api/v1/system/status` | Foundation phase and engine registry |
| GET | `/api/v1/engines` | Engine discovery metadata |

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
