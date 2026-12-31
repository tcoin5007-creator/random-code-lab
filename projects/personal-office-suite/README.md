# Personal Office Suite

**Project status:** Phase 2 in progress — shared core, Word DOCX slices and initial Excel XLSX package slice  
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

- A shared application shell and design system.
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
│   └── PersonalOfficeSuite.Word.Cli/
├── packages/
├── services/
├── plugins/
├── infrastructure/
├── tests/
│   ├── PersonalOfficeSuite.ContractChecks/
│   └── PersonalOfficeSuite.Word.Tests/
└── scripts/
```

Empty implementation directories are created only when their first owned artifact lands; documentation does not imply that runnable software already exists.

## Current implementation status

The project includes a minimal .NET 10 API host, shared engine contracts, and Word/Excel document engines. The rich Word DOCX slice has merged after exact-head build, CLI, Open XML validation, preservation, rich mutation and LibreOffice rendering workflows passed. See [the rich Word slice contract](docs/product/word-engine-rich-slice.md). Excel supports XLSX workbook/cell I/O and a bounded formula calculation kernel (parser, selected functions, dependency/circular detection, cached-result persistence and hostile ZIP rejection), merged after exact-head build and executable contract workflows passed. Formula compatibility remains limited pending the documented differential corpus. See [the Excel formula-kernel contract](docs/product/excel-calculation-kernel.md). The signed plugin package v1 manager has passed build, adversarial package, signature, lifecycle and full CLI keygen/pack/inspect/install/list/uninstall tests. It installs packages in a disabled state; runtime sandboxing, capability/permission enforcement and activation have not been implemented. See [the plugin package contract](docs/product/plugin-package-contract.md). PowerPoint, Outlook, OneNote and Access remain planned. Product capabilities must be introduced with source, tests, documentation and compatibility evidence.
