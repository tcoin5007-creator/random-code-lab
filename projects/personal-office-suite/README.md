# Personal Office Suite

**Project status:** Phase 2 in progress — shared core, bounded Word/Excel engines and the first native PowerPoint PPTX slice under review  
**Repository location:** `projects/personal-office-suite/`  
**Repository:** `tcoin5007-creator/random-code-lab`

Personal Office Suite is a self-hostable, modular productivity suite intended to provide a high-fidelity, independently implemented alternative to the major Microsoft Office desktop productivity applications.

This project is not affiliated with, endorsed by, or supported by Microsoft. Microsoft product names are used only to identify compatibility targets.

## Product scope

The first product family is the six core application engines approved for this project:

1. **Word Engine** — word processing, page layout, references, review, templates, and document interchange.
2. **Excel Engine** — workbooks, formula calculation, data analysis, charts, pivot-style analysis, and workbook interchange.
3. **PowerPoint Engine** — slide authoring, layouts, media, animation, presentation, and interchange.
4. **Outlook Engine** — email, calendar, contacts, tasks, rules, search, and mailbox interoperability.
5. **OneNote Engine** — notebooks, sections, pages, free-form notes, ink, tags, attachments, search, and synchronization.
6. **Access Engine** — relational data, queries, forms, reports, automation, and database interchange.

Shared infrastructure includes identity, workspaces, document storage, file conversion, search, synchronization, collaboration, plugin hosting, API access, background jobs, scheduling, audit logging, and observability.

OneDrive/SharePoint and Microsoft Graph are treated as optional interoperability connectors, not as dependencies required to run the suite. Visio, Project, and other Microsoft productivity products remain extension candidates and require their own scope and acceptance records before implementation. Legacy Office formats and legacy application content must be assessed in the compatibility catalog; they must not be silently discarded.

## Non-negotiable engineering principles

- No existing files or behavior in the parent Random Code Lab project may be modified as part of this work unless a separate, explicit change is approved.
- All Personal Office Suite source, tests, documentation, and infrastructure live under this project directory, except for narrowly scoped GitHub Actions workflows under the repository's root `.github/workflows/`.
- A feature is not considered implemented because a screen or toolbar exists. The underlying behavior, persistence, error handling, keyboard access, and file compatibility must be tested.
- No feature may be silently removed. Every discovered capability receives a stable catalog ID and a status: `UNASSESSED`, `RESEARCHED`, `SPECIFIED`, `IMPLEMENTED`, `VERIFIED`, `DEFERRED`, or `UNSUPPORTED_WITH_REASON`.
- Compatibility claims must be versioned and evidence-backed. Do not claim complete Microsoft Office parity until the relevant feature and file-format test matrices pass.
- Preserve user data and unknown OOXML/package parts wherever possible. Lossy conversions must be explicit, reported, and test-covered.
- Proprietary Microsoft source code, private symbols, credentials, or protected service endpoints must not be copied, extracted, or used to bypass access controls. Reimplementation is based on public specifications, permitted observations, user-authorized artifacts, and independently written code.
- Secrets, access tokens, user documents, mailboxes, and private captures must never be committed to this public repository.

## Initial technical direction

The architecture is domain-modular and format-first:

- A shared application shell and design system. The first React/Vite web workspace dashboard is in PR #28; it is a read-only API-backed capability catalog and not yet the six interactive editors.
- Independent domain engines for the six products.
- Explicit document and data models, separated from file-format adapters and renderers.
- Open-format interoperability first, with compatibility adapters for legacy and vendor-specific formats.
- A local-first data path with optional self-hosted server synchronization.
- Isolated plugins with declared capabilities and permissions.
- REST/OpenAPI and MCP interfaces for automation and agent integration.
- A background worker and scheduler layer for long-running and cron-triggered tasks.

Technology choices that materially affect fidelity, performance, or licensing must be recorded as Architecture Decision Records (ADRs) and validated with focused prototypes before being treated as irreversible.

## Delivery phases

| Phase | Deliverable | Exit condition |
|---|---|---|
| 0 | Repository isolation, scope, research method, architecture, QA gates | Documents reviewed; no parent-project regression |
| 1 | Shared foundation and file/package infrastructure | Storage, versioning, permissions, format inspection and test harness work |
| 2 | Word, Excel and PowerPoint vertical slices | Create/open/edit/save/reopen round-trip tests pass for selected formats |
| 3 | Outlook and OneNote vertical slices | Mail/calendar and notebook workflows pass deterministic integration tests |
| 4 | Access engine | Tables, relationships, queries, forms and reports pass database fixtures |
| 5 | Plugin runtime, MCP, API, scheduler and deployment | Signed/validated plugin lifecycle and self-host deployment tests pass |
| 6 | Compatibility expansion and hardening | Feature catalog coverage and release gates meet the declared release profile |

Phases may overlap only when module contracts and test ownership are stable.

## Delivery tracking

The exhaustive implementation backlog, per-engine feature inventory, plugin/runtime readiness criteria, ten-pass audit protocol and release gates are maintained in [`docs/product/remaining-work-register.md`](docs/product/remaining-work-register.md). This register is the source of truth for work not yet delivered; a feature remains open until its code, tests and evidence meet the release gates.

## Repository layout

```text
projects/personal-office-suite/
├── AGENTS.md
├── README.md
├── docs/
│   ├── architecture/
│   ├── decisions/
│   ├── governance/
│   ├── product/
│   ├── quality/
│   └── research/
├── apps/
├── src/
│   ├── PersonalOfficeSuite.Core/
│   ├── PersonalOfficeSuite.Api/
│   ├── PersonalOfficeSuite.Word/
│   ├── PersonalOfficeSuite.Word.Cli/
│   └── PersonalOfficeSuite.Storage/
├── packages/
├── services/
├── plugins/
├── infrastructure/
├── tests/
│   ├── PersonalOfficeSuite.ContractChecks/
│   ├── PersonalOfficeSuite.Word.Tests/
│   └── PersonalOfficeSuite.Storage.Tests/
└── scripts/
```

Empty implementation directories are created only when their first owned artifact lands; documentation does not imply that runnable software already exists.

## Secure API bootstrap (first identity/workspace slice)

The API does not expose public registration. For a fresh local installation, set a data directory and a high-entropy bootstrap secret outside the repository before starting the API. The secret is accepted only for the first administrator and the bootstrap database claim is permanent after success.

```powershell
$env:POS_DATA_DIRECTORY = Join-Path $env:LOCALAPPDATA "PersonalOfficeSuite"
$env:POS_BOOTSTRAP_TOKEN = [Convert]::ToBase64String(
    [Security.Cryptography.RandomNumberGenerator]::GetBytes(48)
)
dotnet run --project src/PersonalOfficeSuite.Api/PersonalOfficeSuite.Api.csproj
```

The browser obtains an antiforgery request token from GET /api/v1/auth/csrf, then sends it in X-POS-CSRF for bootstrap, login, logout and workspace creation. The bootstrap credential is sent separately in X-POS-Bootstrap-Token and must never be placed in a URL or committed config. Clear the environment variable after the first account is created. The first API integration slice is specified in docs/product/identity-workspace-first-slice.md.

This initial SQLite schema bootstrap is for a fresh database only; it deliberately refuses an unknown non-empty schema. Production upgrades need versioned migrations, backup/restore evidence, encrypted Data Protection keys and deployment behind enforced HTTPS before release.

## Current implementation status

The project includes a minimal .NET 10 API host and independently scoped Word, Excel, plugin-package and local resource-storage modules. The rich Word DOCX slice is merged to main after exact-head build, CLI, Open XML validation, preservation, rich mutation and LibreOffice rendering tests. The Excel package and bounded formula calculation kernel are merged to main; the current calculation subset covers arithmetic, references/ranges, dependency and circular handling, cached result persistence and a documented starter function catalogue. The next bounded Excel delivery is in PR #22 (worksheet lifecycle, cell styles, data validation and base native tables) and PR #23 (advanced native tables, AutoFilter metadata, and native column/line charts). Both PRs passed their declared exact-head CI gates, including XLSX executable tests, .NET/API contracts and repository validation; PR #23's exact head reports seven Excel PASS groups. These two delivery PRs are still open and have not been merged into main. They do not establish full Excel compatibility: date/time serials, broad coercion parity, cross-sheet references, full structured-reference support, dynamic arrays, full function catalogue, conditional formatting/themes, row-filter execution, advanced chart families, rendering parity, pivots, import/export, collaboration and UI remain incomplete.

The shared storage module now has a separate content-addressed local resource store with immutable blobs, validated manifest inspection, version history, optimistic concurrency, idempotency, cancellation, path-safety and integrity checks. It is verified for a bounded single-host local profile, not the final multi-user store; SQLite/PostgreSQL, object storage, encryption, authorization, backup/restore and garbage collection remain open. See [the local resource store contract](docs/product/local-resource-store-first-slice.md). The plugin package manager provides signed .posplug packaging, offline RSA-PSS signing, trusted-key verification, bounded archive extraction, manifest/permission/dependency validation, local inventory and uninstall. The installed state is **InstalledDisabled**. It does not execute plugin payloads: a sandboxed runtime, permission broker, lifecycle supervisor, resource limits, consent UI and kill switch are still required before plugins can be activated. See [the plugin package contract](docs/product/plugin-package-contract.md).

PowerPoint now has a first native PPTX package slice in PR #24: create, inspect, add/remove slides with title/body text, OpenXmlValidator, bounded ZIP safety and atomic-failure tests. It remains a partial engine; arbitrary imported deck preservation, free-form shapes, media, charts, notes, masters/layout editing, transitions, animations, external rendering and format conversion are not delivered. Outlook now has a first local RFC 5322/MIME EML message-file slice in PR #25: create, inspect, Unicode headers, To/Cc/Bcc, plain/HTML alternatives, bounded attachments and decoded-byte round-trip using MimeKit.Core 5.2.1. It does not connect to Outlook/Exchange or provide mailbox sync, calendar, contacts, tasks, rules or a mail UI. Access now has a first SQLite-backed native .posdb relational database slice in PR #26: typed schema, keys/constraints, parameterized inserts, transactional rollback, paged reads and integrity checks using Microsoft.Data.Sqlite 11.0.1. It is not an .accdb/.mdb or ACE/Jet engine and does not yet provide Access SQL, forms, reports or UI. OneNote now has a first native .posnote notebook package slice in PR #27: sections/pages, Heading/Text/ToDo blocks, bounded attachments, SHA-256 integrity, page mutations and ZIP safety. It is an independent suite format, not Microsoft .one/.onepkg compatibility; free-form canvas, ink, tags, search/OCR, synchronization and UI remain incomplete. A first identity/workspace API slice is now implemented on branch pos/core-identity-workspaces: local SQLite-backed ASP.NET Core Identity, one-time administrator bootstrap, secure cookie sessions, CSRF protection, login lockout/rate limits, workspace creation/list/read and server-side membership isolation. The new branch is stacked after PR #28 and remains pending exact-head CI/review. Account recovery, email verification, MFA, workspace membership administration, production schema migrations, Data Protection key encryption, document lifecycle, collaboration, synchronization, desktop shell and final installers remain incomplete. The first web workspace shell remains dashboard/catalog-only: it has Persian/English direction switching, responsive navigation, API status/engine discovery and compatibility-boundary display. A separate first identity/workspace API slice is now implemented on the next branch: local SQLite-backed ASP.NET Core Identity, one-time administrator bootstrap, secure cookie sessions, CSRF protection, login lockout/rate limits, workspace creation/list/read and server-side membership isolation. The dashboard does not yet surface those account/workspace flows, and no document content or editor endpoints are exposed. The identity database bootstrap is new-install only; production schema migrations, protected Data Protection key encryption, backup/restore and operations are still release blockers. Product capabilities must be introduced with source, tests, documentation and compatibility evidence.
