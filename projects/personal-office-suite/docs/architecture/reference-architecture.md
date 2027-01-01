# Personal Office Suite Reference Architecture

## 1. Architectural objective

Deliver six independently evolvable productivity engines through one coherent suite, with common file, identity, storage, search, collaboration, automation and plugin infrastructure.

The architecture must support:
- Local/self-hosted operation without a mandatory Microsoft cloud account.
- Modular installation: an operator can enable only the product engines and plugins they need.
- Web-first use with a later desktop wrapper where it provides measurable value.
- Document and database portability.
- Explicit compatibility profiles by format, app version and platform.
- Automation through REST/OpenAPI, MCP and scheduled/background jobs.
- Isolation between product engines and third-party plugins.

## 2. Logical architecture

```text
User / Browser / Optional Desktop Shell
                 |
        Application Shell + Design System
                 |
       AuthN/AuthZ + Workspace Context
                 |
      API Gateway / Command Dispatcher
                 |
   +-------------+--------------+-------------------+
   |             |              |                   |
Word Engine   Excel Engine  PowerPoint Engine   Outlook/OneNote/Access
   |             |              |                   |
   +-------------+--------------+-------------------+
                 |
        Shared Domain Services
                 |
  +--------------+-------------------------------+
  | File/Package | Search | Versioning | Comments |
  | Sync         | Jobs   | Audit      | Export   |
  | Connectors   | Plugin Host | Scheduler        |
  +--------------+-------------------------------+
                 |
   PostgreSQL / Local SQLite / Object Storage
                 |
          Worker + Scheduler
                 |
      Optional Microsoft Graph Connectors
```

This diagram is a logical boundary map, not a claim that every component has already been implemented.

## 3. Product engines and ownership

Each engine owns its domain model, commands, validation, capability catalog, format adapters and domain test fixtures.

| Engine | Owns | Must not own |
|---|---|---|
| Word | Document sections, paragraphs, runs, fields, pagination and review state | Global identity, raw blob storage, plugin scheduling |
| Excel | Workbooks, sheets, cells, formulas, calculation graph, tables and charts | Generic file storage, global search infrastructure |
| PowerPoint | Presentations, slides, masters, layouts, shapes, media and animation timelines | Global identity, object storage lifecycle |
| Outlook | Mailbox views, messages, MIME, folders, calendar, contacts, tasks and sync state | Credential vault internals, global job execution |
| OneNote | Notebooks, section/page hierarchy, free-form content, ink and tags | Global search index lifecycle, shared identity |
| Access | Database schema, relations, query plans, forms, reports and transactions | Shared authentication and deployment lifecycle |

Engines communicate through versioned contracts and domain events, not direct access to another engine's private database tables.

## 4. Shared services

### 4.1 Application shell
Owns product switching, workspace selection, command search, navigation, common dialogs, theme, locale, keyboard shortcuts and notification surfaces.

### 4.2 Identity and authorization
Provides local account authentication, session lifecycle, workspace membership, role/capability checks and optional OAuth-based connectors. Service authorization must be checked on every protected operation, not only in the UI.

### 4.3 File and package service
Stores original bytes, extracted package metadata, content hashes, version records and storage locations. It must not rewrite document bytes merely because a file was uploaded or indexed.

### 4.4 Document/model services
Each app parses the input format into a domain representation. A format adapter serializes that model back to a package. Unknown/unmodeled parts should be retained and carried forward when safe.

### 4.5 Search
Indexes user-authorized metadata and supported content. Search scopes must honor workspace and document permissions. Sensitive Outlook message bodies and private document text must not leak into logs or cross-tenant results.

### 4.6 Versioning and collaboration
Begins with immutable versions and optimistic concurrency checks (ETag/version token). Co-editing is a later capability requiring a dedicated consistency strategy. Last-write-wins must not silently overwrite concurrent edits.

### 4.7 Integration adapters
Microsoft Graph, OneDrive, SharePoint, IMAP/SMTP, calendar and external storage adapters are optional and permission-scoped. The product must remain usable when an external service is disconnected or unavailable.

### 4.8 Automation
A command/event API drives a durable job queue, workers, scheduler and MCP server. Automation must use the same authorization and validation paths as interactive user actions.

## 5. File-processing pipeline

```text
Upload / Open
    -> Size, type and archive safety checks
    -> Hash + immutable source copy
    -> Package inventory / format detection
    -> Engine-specific parser
    -> Domain model + preserved unknown parts
    -> Validated user edits / commands
    -> Serializer / package writer
    -> Integrity and semantic checks
    -> Version commit
    -> Reopen / preview / export
```

A parser must enforce archive expansion limits, entry-count limits, path normalization, XML entity protections, recursion limits, cancellation and execution timeouts. File extension alone is not trusted as content type.

## 6. Persistence model

- **PostgreSQL:** authoritative server metadata, account/workspace state, document references, version metadata, permissions, plugin registrations, job state and audit events.
- **SQLite:** local-first workspace state and offline metadata cache.
- **Object storage:** immutable source and derived file blobs; S3-compatible backend is preferred for self-hosted deployments.
- **Search index:** begin with a pluggable database-backed index; introduce a dedicated search service only after benchmarks justify it.
- **Secrets:** managed outside repository source, encrypted at rest, and never returned to plugins unless a permissioned connector operation requires access.

Document bytes and application-specific structured data must be versioned together so that recovery does not create orphaned files or dangling metadata.

## 7. API and event boundaries

- HTTP APIs are versioned under `/api/v1` and described by OpenAPI.
- Long-running operations return job IDs and observable lifecycle states.
- MCP tools expose narrow, typed operations (for example create/read/update document or workbook ranges) and never unrestricted database or filesystem access.
- Domain events use stable event names, schema versions, correlation IDs and idempotency keys.
- Event delivery is at-least-once unless a narrower guarantee is implemented and tested; consumers must be idempotent.
- An outbox pattern prevents database commit/event publication divergence.

## 8. Cross-cutting requirements

- Accessibility: target WCAG 2.2 AA for the web application.
- Security: threat-model file parsers, integrations, sync, plugins and automation.
- Observability: structured logs, traces, metrics and job history without leaking user content.
- Resilience: cancellation, retries with bounds, backoff, dead-letter handling and recovery.
- Localization: Unicode throughout; locale-specific date/number/formula handling; right-to-left layout and keyboard flow.
- Upgrade safety: schema migrations are versioned, tested and recoverable.

## 9. Architectural risks

| Risk | Mitigation |
|---|---|
| OOXML surface is broader than the first implementation | Capability-by-capability catalog; preserve unknown parts; differential fixtures |
| Excel function semantics are expensive to reproduce | Dedicated calculation-engine spike and versioned compatibility suite |
| Word layout differs across fonts/renderers | Deterministic layout profile, font inventory, visual regression baselines |
| Outlook integrations expose private data | Least-privilege connector scopes, encrypted tokens, synthetic test mailbox |
| Access formats rely on Windows-specific behavior | Separate database semantics from ACCDB/MDB adapter; platform-specific compatibility gates |
| Plugin code can access host data | Isolated process/container, manifest permissions, quotas and explicit grants |
| Self-host deployments vary | Supported deployment profiles, pinned images, migration/backup/restore tests |

## 10. Architecture decision process

Any decision that changes public APIs, persistence schema, format semantics, plugin security, or deployment requirements must be recorded as an ADR. Prototypes must state hypotheses, datasets, benchmarks, licensing findings, and a go/no-go result.


## 11. Implemented local persistence prototype — bounded status

The first reusable storage adapter is implemented in `src/PersonalOfficeSuite.Storage`. It stores immutable SHA-256-addressed blobs and resource-version manifests on a local filesystem. Its first delivery tests version round-trips, optimistic concurrency, idempotency, workspace-path partitioning, corrupted-blob detection, invalid metadata rejection, cancellation cleanup and local symbolic-link checks.

This is not yet the authoritative metadata database depicted in the logical architecture. The intended server profile remains PostgreSQL plus S3-compatible object storage; the local profile remains SQLite plus local blob storage. Those repository adapters, authenticated workspace authorization, encryption-at-rest, backup/restore, garbage collection and operational durability tests are still unimplemented.

## 12. Implemented identity and workspace first slice

The API now has an initial authenticated identity boundary on branch pos/core-identity-workspaces. It uses ASP.NET Core Identity with a SQLite-backed Identity EF store; first-user bootstrap is controlled by an out-of-band one-time token; anonymous self-registration is not exposed. Application sessions are Secure, HttpOnly and SameSite=Strict cookies, and browser mutations require antiforgery request tokens. Login and bootstrap have IP-partitioned rate limits; Identity applies password hashing and lockout. The API returns only the caller's active workspace memberships and hides workspace reads from non-members.

This is a bounded single-host bootstrap, not yet the final multi-tenant server deployment. The current database setup uses EnsureCreated on an empty database and a schema-version sentinel; unknown non-empty schemas fail closed. Versioned upgrade migrations, backup/restore, encrypted Data Protection key storage, MFA, account recovery, invitations, role administration, PostgreSQL, HTTPS deployment hardening and a separate threat-model review remain release gates. Do not attach document storage or expose content endpoints until cross-workspace authorization, optimistic concurrency, idempotency, retention and recovery tests pass.
