# Plugin Runtime, Scheduler and Self-Hosted Deployment

## 1. Plugin model

A plugin is an independently versioned package with a validated manifest, entry point, declared capabilities, requested permissions, configuration schema, health check and uninstall/rollback procedure.

The host must not treat a plugin as trusted merely because it was installed by an administrator.

### Manifest fields (provisional)

- `manifestVersion`
- `pluginId`, `name`, `version`, `publisher`
- `hostApiRange`
- `entrypoint` and runtime type
- `capabilities[]`
- `permissions[]`
- `commands[]` and optional events
- `configurationSchema`
- `scheduledTasks[]`
- `resources` (CPU, memory, concurrency and execution timeout)
- `signature` and package digest

The schema must be finalized and versioned before third-party plugin development begins.

## 2. Plugin lifecycle

```text
Package received
    -> Signature / digest / manifest validation
    -> Dependency and compatibility check
    -> Permission review and administrator/user consent
    -> Install into isolated plugin store
    -> Start / health check
    -> Enable declared commands and event subscriptions
    -> Monitor resource use and audit operations
    -> Disable / upgrade / rollback / uninstall
```

A plugin that fails validation or health checks remains disabled. Uninstall must revoke registrations, schedules, credentials and subscriptions, and must not delete user-owned documents without a separate explicit workflow.

## 3. Isolation and permissions

- No unrestricted host filesystem, shell, database or network access.
- Every capability is declared and checked by the host.
- Server-side plugins run in isolated processes or containers with non-root identity, read-only base filesystem, resource limits and network egress policy.
- WASM is a candidate for tightly bounded compute-only plugins; it is not assumed to support every integration use case.
- Local-machine plugins require a separate trust boundary and explicit local permissions; server container isolation does not automatically secure a desktop process.
- Secrets are exposed through brokered operations, never as environment dumps or global configuration objects.
- Plugin logs are redacted and size-limited.
- Host APIs are versioned and contract-tested.

## 4. Scheduler and cron

The scheduler is a durable application service, not a promise that the operating system cron daemon directly executes arbitrary plugin code.

Each scheduled task records:
- Task and plugin IDs.
- Cron expression and parser version.
- IANA time-zone identifier.
- Enabled state and next/last execution time.
- Misfire policy and maximum concurrency.
- Retry policy and bounded backoff.
- Timeout, cancellation and idempotency key.
- Permission context and audit reference.

Required behavior:
- Correct daylight-saving and time-zone handling.
- No duplicate concurrent run unless explicitly permitted.
- Missed-run policy is explicit: skip, run once on recovery, or bounded catch-up.
- Retries must be bounded and idempotent.
- Every run has an immutable status record and sanitized logs.
- User can pause, run now, inspect history and revoke a schedule.

## 5. Deployment profiles

### Local profile
- Single-host web application and API.
- Local SQLite metadata and filesystem/object storage.
- Local worker and scheduler.
- No mandatory cloud connector.
- Optional desktop/browser integration in a later phase.

### Self-hosted VPS profile
- Reverse proxy with TLS.
- Application/API service.
- Worker and scheduler services.
- PostgreSQL.
- S3-compatible object storage or mounted durable volume.
- Secret management outside Git.
- Backups, restore validation and health monitoring.

### Development profile
- Docker Compose.
- Synthetic fixture data.
- Separate test credentials and volumes.
- Explicitly disabled external connectors unless required by an integration test.

## 6. Operational requirements

- Health/readiness endpoints distinguish database, object storage, queue and worker availability.
- Database migrations are versioned and backed up before destructive changes.
- Backups cover both metadata and document blobs; restore tests verify referential integrity.
- Logs, metrics and traces avoid document bodies, email bodies, tokens and personal identifiers.
- Container images and dependencies are pinned and scanned.
- Default network policy denies unnecessary outbound access.
- A full installation/uninstallation guide and a recovery runbook are release requirements.
