# Personal Office Suite — Remaining Work Register and Release Gates

**Baseline commit:** `5d23f5c9d779f7315929ae054ae7ef774f7dc2c6` (local versioned resource store merged; includes Word rich, Excel calculation and signed plugin package manager milestones).
**Current target:** self-hostable, local-first six-engine productivity suite with separately installable, permissioned extensions.
**Rule:** a task is not complete because documentation, a DTO, a mock screen, a partial package writer, or a successful compile exists. It is complete only when implementation, positive/negative tests, compatibility evidence, documentation and release checks are attached.

## 1. Verified starting point

| Component | Verified state | Remaining truth boundary |
|---|---|---|
| Repository isolation | Initial project confined to `projects/personal-office-suite/` plus dedicated Actions workflows | Every future PR must pass the changed-path gate |
| Shared .NET/API core | .NET 10 host, six-engine registry, health/status/discovery; PR #30 exact head `75373dbe1bcb0b62d09d32efa21a5a0e452c6cd2` verifies one-time Identity bootstrap, secure session/CSRF, rate limiting, login/logout, workspace CRUD metadata, idempotency and membership isolation | Fresh-install SQLite only; document APIs not yet exposed; PostgreSQL, versioned production migrations, encrypted key ring, backup/restore, MFA/recovery, membership administration, multi-tenant operations and deployment remain open |
| Word basic DOCX and CLI | PR #5 merged; controlled create/read/append/validate workflow and package-safety guards passed | Basic text workflow only; no general DOCX preservation or Word parity |
| Word rich DOCX | PR #10 merged; exact-head build, CLI, OpenXmlValidator, controlled rich mutation/preservation and LibreOffice PDF render smoke passed | Rich DOCX subset only. No full editor, advanced pagination, full field/reference model, arbitrary package preservation or Microsoft Word rendering parity |
| Excel initial XLSX package | PR #7 merged; workbook/worksheet and literal text, numeric and Boolean cell round-trip plus package validation passed | Does not establish complete workbook semantics or UI |
| Excel bounded formula kernel | PR #11 merged; parser/AST, typed values, operators, references/ranges, dependency/cycle handling, starter function subset and cached-result persistence implemented and tested | Not full Excel semantics: date/time system, full coercion/locale, cross-sheet/defined-name/structured refs, dynamic arrays, volatile/iterative calculation, complete function catalogue and differential conformance remain open |
| Plugin package manager v1 | PR #15 merged; signed `.posplug` build, RSA-PSS verification, trust store, bounded archive checks, local install/list/uninstall CLI and adversarial lifecycle tests passed on exact PR head | Packages remain InstalledDisabled. No sandboxed runtime, permission enforcement/broker, consent UX, enable/activate, update channel, remote repository or rollback transaction |
| PowerPoint | First native PPTX package slice in PR #24: create/inspect, slide text, append/remove, OpenXmlValidator, atomic-failure and LibreOffice Impress PDF smoke; exact PR #24 head `0a3575ca604a01b70e41bc07abf0e03f4935b9c9` passed its PowerPoint run and descendant checks | Partial only. No arbitrary-deck editing/preservation, shapes/media/charts, advanced masters/layouts, notes/review, transitions/animations, full rendering/export/interchange, UI or Microsoft PowerPoint parity |
| Outlook | First local RFC 5322/MIME EML message-file slice in PR #25; exact current integration head `9176f4107d17b09a1ede45b2d5d9e0cccf1a3afc` passed Outlook run [53138302055](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302055) | Partial only; no mailbox accounts, Exchange/Graph/IMAP/SMTP transport, calendar, contacts, tasks, rules, search, sync, UI or live provider integration |
| OneNote | First native .posnote notebook package slice in PR #27: sections/pages, Heading/Text/ToDo blocks, attachment byte round-trip, page mutation, ZIP safety and atomic-failure tests; exact current integration head passed run [53138302004](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302004) | Partial only; no .one/.onepkg compatibility, free-form canvas, ink, tags, search/OCR, audio capture, sharing/sync or UI |
| Access | First native SQLite-backed .posdb relational database slice in PR #26: typed table schema, primary/unique/foreign-key constraints, parameterized inserts, transactional batch rollback, paged reads and integrity checks; exact current integration head passed run [53138302012](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302012) | Partial only; no .accdb/.mdb/ACE/Jet compatibility, SQL query engine, forms, reports, macros, Access UI or multi-user server profile |



## 1A. Latest stacked integration gate — PR #27 head

Integration head: `9176f4107d17b09a1ede45b2d5d9e0cccf1a3afc` (current PR #27 head).

| Workflow | Run | Result |
|---|---:|---|
| OneNote .posnote acceptance | [53138302004](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302004) | PASS |
| Access .posdb acceptance | [53138302012](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302012) | PASS |
| Outlook EML/MIME acceptance | [53138302055](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302055) | PASS |
| PowerPoint PPTX | [53138302010](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302010) | PASS |
| Word DOCX regression | [53138302041](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302041) | PASS |
| .NET/API and six-engine registry contracts | [53138302235](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138302235) | PASS |
| Docs/catalog/repository boundary on same head | [53138295941](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53138295941) | PASS |

The current descendant integration chain verifies the listed bounded engine slices together. It does not establish full Office parity or a release sign-off. The Excel exact-head checks remain from PR #23 head `ee2f90a6eafb997ba8a192fcef250058b3be9d5e`: Excel [53131279361](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53131279361), .NET/API [53131279445](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53131279445), repository validation [53131279013](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53131279013), and Word regression [53131279250](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53131279250). The web dashboard PR #28 exact head `7bf4a2ac9e3c08508025c4b5f35ea6f8602de1f0` passed frontend/.NET/API [53139883022](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53139883022) and Word regression [53139883198](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53139883198). These are not replacements for running the full suite against a final release candidate after all PRs are retargeted and integrated.

All six descriptors remain `partial`; all feature backlogs and ten release gates remain active. PRs #22–#28 remain open, stacked and unmerged; PR #22/#23 are ready for review and PR #24–#28 are draft. A new Identity/Workspace PR is being prepared on branch `pos/core-identity-workspaces`.



## 1B. Identity and Workspace gate — PR #30 head

Exact code head: `75373dbe1bcb0b62d09d32efa21a5a0e452c6cd2`.

| Workflow | Run | Result |
|---|---:|---|
| .NET/API build, frontend checks, 12 Identity/Workspace integration groups and HTTP smoke | [53143976240](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976240) | PASS |
| Word DOCX round-trip, preservation and visual/PDF regression | [53143976239](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976239) | PASS |
| Repository docs/catalog/project-boundary validation | [53143970077](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143970077) | PASS |
| .NET/API push verification on the same code head | [53143970058](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143970058) | PASS |

The integration log records 12 executable PASS groups, including cross-user workspace isolation, CSRF enforcement, bootstrap one-time behavior, idempotent workspace creation and logout. API and contract builds passed with 0 warnings and 0 errors. This is a verified bounded local identity/workspace slice, not production-ready multi-tenant SaaS. Versioned EF migrations, backup/restore, encrypted Data Protection keys, MFA/recovery, PostgreSQL, invitations/role administration and security review remain open.

## 1B. Web Workspace status — PR #28

The first React/Vite workspace shell is implemented as a read-only application dashboard. It is designed to be served by the same ASP.NET Core origin as the API.

- Implemented: responsive navigation for all six engines, dashboard status metrics, engine search, per-engine verified/unavailable capability detail, Persian/English switch, RTL/LTR, API error/retry states and disabled editor affordances.
- API integration: live `GET /api/v1/system/status` and `GET /api/v1/engines`; no mock data is used when the API fails.
- Security boundary: only read-only same-origin GET requests are made. No user data, credentials or documents are stored by the frontend.
- Tests: Vitest for catalog filtering/counts; strict TypeScript build; production Vite build; API smoke verifies root HTML and emitted JS/CSS are served by ASP.NET Core.
- Not included: login/authentication, workspace ACLs, document manager, interactive editors, upload/download, recent/search indexing, collaboration, plugin activation, job/audit screens, backup/restore or deployment wizard.
- Dependency reproducibility blocker: no committed npm lockfile. Exact direct versions are pinned, but the npm dependency tree still needs a reviewed lockfile and supply-chain scan before production promotion.

PR: [#28 — API-backed web workspace dashboard](https://github.com/tcoin5007-creator/random-code-lab/pull/28). This is a draft stacked on PR #27.

## 2. Release-level definition of done

A release candidate is blocked unless all applicable gates below are satisfied:

1. All feature IDs in the release scope have owner, status, acceptance criteria, input/output contract, negative cases and evidence references in `docs/product/feature-catalog.md`.
2. Public interfaces have explicit versioning, validation, stable error semantics and compatibility notes.
3. File operations are round-tripped: create/open/edit/save/close/reopen; unsupported or unknown content is preserved or reported as a loss before save.
4. OOXML packages pass Open XML validation; fixtures are reopened by at least one independent office implementation. Reference-app results are recorded by exact product/version/OS.
5. Formula/calculation results are differentially tested against a declared reference implementation and version, with date system, locale, precision and error semantics covered.
6. Unit, property-based, fuzz, integration, regression, accessibility, rendering and installer tests appropriate to the feature pass.
7. Security tests cover malformed input, ZIP bombs, path traversal, active content, external relationships, XXE/parser limits, permissions, secrets, plugin escape attempts, and untrusted package metadata.
8. Data safety tests establish that failed/cancelled operations leave source files unchanged; overwrite, backup, restore, recovery and migration paths are tested.
9. Build reproducibility, pinned dependency policy, licenses, SBOM, vulnerability review and signed artifacts are produced.
10. A clean-machine installation, upgrade, rollback, uninstall and data-retention test passes. A GitHub Actions green tick alone is not a release sign-off.

## 3. Word Engine backlog

### WRD-001 — document lifecycle
- [x] Rich DOCX first delivery slice: PR #10 merged after exact-head CI and controlled render/preservation fixtures passed.
- [ ] Expand beyond the rich delivery slice: close remaining Word model/layout/preservation gaps and add additional format/reference-application fixtures.
- [ ] Add stable document model with blocks, inline runs, sections and explicit unknown-content nodes.
- [ ] Save/Save As, file locking, crash-safe temp-file replacement, backups, recovery journal and autosave policies.
- [ ] Templates, style inheritance, document properties, custom properties, embedded fonts policy.
- [ ] Compare/merge and deterministic conflict policy.
- [ ] Full package preservation matrix: custom XML, custom properties, altChunk, embedded packages, external relationships, unknown extension lists, drawing objects and signatures; test only claimed scenarios.

### WRD-002 / WRD-003 — text and page layout
- [ ] Styles, themes, font fallback, RTL/complex scripts, language tags, tabs, indents, borders, shading, widow/orphan control.
- [ ] Section breaks, columns, page/section numbering, page borders/background, page sizes and printer-aware layout.
- [ ] Table layout, merged/split cells, nested tables, repeating header rows, captions, formulas and pagination behavior.
- [ ] Lists: multilevel numbering, restart/continue, custom bullet glyphs, outline/navigation synchronization.

### WRD-004 to WRD-008 — headers, objects and references
- [ ] First/even/odd headers and footers; linked/unlinked section references; PAGE/NUMPAGES/DATE/REF fields and update policy.
- [ ] Image insertion from verified PNG/JPEG content, dimensions/DPI, alt text, crop/rotation and unsupported format reporting.
- [ ] Shapes, drawing canvas, text boxes, native charts, embedded/linked objects and OLE safety boundary.
- [ ] TOC update model, index, captions, bookmarks, cross-reference fields, footnotes/endnotes, citation source manager and bibliography.

### WRD-009 to WRD-015 — review, forms, proofing, accessibility and interchange
- [ ] Comments with replies/anchors/authors; tracked insertion/deletion/formatting/property changes; accept/reject selected/all; compare and protection.
- [ ] Content controls, form fields, restricted editing and validation.
- [ ] Templates and mail merge preview/output; synthetic-source fixtures only.
- [ ] Spell/grammar provider contracts, language dictionaries and offline capability.
- [ ] Navigation pane, headings, reading order, alt text validation and accessibility report.
- [ ] DOCX Transitional/Strict capability matrix, ODT, RTF, HTML, TXT, PDF export and legacy DOC import investigation; every conversion reports fidelity losses.
- [ ] Interactive UI: editing, selection, keyboard shortcuts, IME, undo/redo, clipboard and accessibility.

## 4. Excel Engine backlog — full scope

### XLS-001 — workbook and worksheet lifecycle
- [ ] Multi-sheet create/open/rename/delete/reorder/copy/visibility; sheet views, workbook properties and protection metadata.
- [ ] Shared strings, rich text, formula cells, cached values, cell metadata, comments/notes, hyperlinks, merged ranges, row/column dimensions.
- [ ] Freeze panes, split panes, selections, print areas/titles, page setup, headers/footers and workbook calculation properties.
- [ ] Defined names at workbook and sheet scope; formula scope resolution and broken-name handling.

### XLS-002 / XLS-006 — cell model and formatting
- [ ] Typed value model: blank, string, Boolean, number, date/time serial, error, formula and array/spill.
- [ ] Styles, fonts, fills, borders, alignments, themes, number formats and style deduplication.
- [ ] Conditional formatting rules, icon sets, data bars, color scales, priority/stop-if-true behavior.
- [ ] Data validation list/decimal/date/custom rules, input messages and error alerts.
- [ ] Formula/value distinction and calculation-state correctness; never return formula source as if it were its result.

### XLS-003 / XLS-004 — calculation engine and function compatibility
- [x] Initial bounded formula tokenizer/parser/AST, operator precedence, scalar A1 references and rectangular same-sheet ranges merged in PR #11.
- [ ] Expand parser and reference model: sheet-qualified references, workbook/sheet names and structured table references.
- [x] Initial recursive dependency resolution, evaluation order, cycle reporting and bounded workbook recalculation merged in PR #11.
- [ ] Extend recursive evaluation to a persistent dependency DAG, dirty propagation, incremental invalidation and performance-tested deterministic scheduling.
- [ ] Excel error values (#NULL!, #DIV/0!, #VALUE!, #REF!, #NAME?, #NUM!, #N/A, #GETTING_DATA) and exact propagation rules.
- [ ] Coercion semantics for blanks, text, numbers, Booleans, dates and errors; comparison and locale rules.
- [ ] Date systems 1900/1904, serial 60 compatibility behavior, time fractions, leap-year and timezone boundaries.
- [x] Initial deterministic arithmetic, aggregate, logical, math, text and information function subset merged in PR #11.
- [ ] Expand lookup/reference, trig, date/time, statistical and financial function families with per-function compatibility fixtures.
- [ ] Function registry data schema: function ID, min/max args, argument coercion, volatility, array behavior, compatibility version and test vectors.
- [ ] Volatile functions and iterative calculation remain opt-in, bounded and deterministic where possible.
- [ ] Dynamic arrays, spill ranges, LET/LAMBDA, implicit intersection and structured references only after baseline grammar and semantics are stable.
- [ ] Differential testing against Microsoft Excel and LibreOffice versions using synthetic workbooks; document intentional semantic differences.

### XLS-005 / XLS-007 / XLS-008 / XLS-009 — data and analysis
- [ ] Sort/filter with locale-aware comparisons, stable sort and hidden row semantics.
- [ ] Excel tables, calculated columns, structured references, total rows and table expansion.
- [ ] Remove duplicates, text-to-columns, import wizard, external data refresh policy.
- [ ] Charts: column/bar/line/area/pie/scatter/combo; series, axes, labels, data tables and style/theme.
- [ ] Pivot cache, PivotTable layout, grouping, calculated fields, slicers, refresh and PivotChart semantics.
- [ ] Data model relationships, measures and hierarchical fields; separate provider and fidelity claims.

### XLS-010 to XLS-015 — acquisition, analysis, collaboration and interchange
- [ ] CSV/TSV/text/JSON/XML import/export with encoding, delimiter, quote, locale and formula-injection safeguards.
- [ ] Goal Seek, scenarios, What-If data tables, Solver integration and statistical analysis modules.
- [ ] Comments/notes, sheet/workbook protection, sharing, coauthoring and conflict resolution.
- [ ] VBA/XLSM metadata quarantine; macros never execute by default. Office Scripts/custom functions/add-ins through declared APIs only.
- [ ] XLSX/XLTX/ODS/CSV/PDF and legacy XLS import/export matrix with preservation and conversion-loss reports.
- [ ] Formula bar, grid UI, selection, fill handle, multi-cell paste, undo/redo, keyboard navigation, accessibility and large-sheet virtualization.

### Bounded Excel delivery slices — verified, not full feature completion

| Delivery | Verified subset | Current evidence | Explicitly still open |
|---|---|---|---|
| PR #22 — XLSX worksheet/style/validation/base-table tranche | Worksheet lifecycle and scoped-name guardrails; cell styles and number formats; validation metadata; native table create/list/remove | Exact-head Excel/.NET/API/repository workflows plus Python matrix 3.10–3.13; five Excel executable PASS groups | General OOXML preservation, full styles/themes/conditional formatting, entry-time validation UI, complete reference graph, advanced table semantics |
| PR #23 — advanced tables/filter/chart tranche | Table rename, row-only resize, built-in style flags, table-column rename; worksheet/table exact-value AutoFilter metadata; native column and line charts linked to sheet cells | Exact-head commit c8ca7f81...; three CI workflows passed; seven Excel executable PASS groups including new boundary regressions | Filter execution/row visibility; custom/date/dynamic filters/sort; totals/calculated columns/auto-expansion; chart caches/rendering/advanced families; Microsoft Excel rendering parity |

These rows record evidence-backed bounded delivery only. They do not mark XLS-001, XLS-002, XLS-005, XLS-006 or XLS-008 complete as entire product capability groups. Keep the full-scope backlog below open until every listed sub-capability has its own implementation, tests and compatibility evidence.

### Excel calculation release gate
- [ ] Formula engine passes grammar tests (valid/invalid expressions and edge cases).
- [ ] Dependency graph passes DAG, dependency mutation, cycle and incremental recomputation tests.
- [ ] Function catalog has no untested function marked compatible.
- [ ] Numeric/date/locale tests pass against the release's declared reference profiles.
- [ ] 100k+ cell performance, memory, cancellation, progress reporting and deterministic repeatability are measured.

## 5. PowerPoint Engine backlog (PPT)

- [ ] PPTX package lifecycle, slide list/order, sections, masters, layouts, themes and placeholders.
- [ ] Text frames/runs, paragraphs, bullets, shapes, coordinates, grouping, z-order and rotation.
- [ ] Tables, native charts and editable diagrams with relationships to embedded workbook data.
- [ ] Images, audio/video media, transcoding policy, poster frames and external asset safety.
- [ ] Transitions, animations, timing, triggers, sequence and motion paths.
- [ ] Notes, presenter view, rehearse timings, slide show controls and audience display.
- [ ] Comments/review, speaker notes privacy, accessibility reading order, alt text, captions and contrast.
- [ ] PPTX/PPTM/POTX/POTM/ODP/PDF/image export and legacy PPT import evaluation.
- [ ] Full slide editor UI, master editor, drag/resize, alignment guides, keyboard, undo/redo and rendered regression.

## 6. Outlook Engine backlog (OUT)

- [ ] Account/provider abstraction with OAuth2 authorization-code/PKCE, revocation and least-privilege scopes.
- [ ] MIME parser/serializer, HTML/plain-text bodies, attachment content IDs, encodings, message headers and drafts.
- [ ] Mailboxes/folders, conversation threading, rules, categories, flags, archive/junk and retention policy.
- [ ] Full-text and metadata search; indexing, filters, ranking and local cache.
- [ ] Calendar events, recurrence expansion, time zones/DST, attendee state, free/busy and reminders.
- [ ] Contacts, groups, distribution lists, tasks and synchronization.
- [ ] IMAP/SMTP/CalDAV/CardDAV plus optional Graph connectors; no mandatory Microsoft cloud dependency.
- [ ] Attachment malware scanning, safe preview, phishing warnings, S/MIME integration boundaries and synthetic-only test data.
- [ ] Offline edits, conflict resolution, retry/idempotency, audit and deletion semantics.
- [ ] Mail/calendar UI, notifications, accessibility and connector permission management.

## 7. OneNote Engine backlog (ONE)

- [ ] Notebook/section group/section/page graph, ordering, IDs and local persistence.
- [ ] Free-form canvas with positioned content containers and stable anchors.
- [ ] Rich text, tables, links, attachments, printouts, embedded files and page backgrounds.
- [ ] Ink model: strokes, pressure, pen/highlighter/eraser and optional handwriting recognition.
- [ ] Tags, custom tag definitions, templates, task state and metadata.
- [ ] Capture pipelines for clipboard, screen clipping, camera/image and audio notes with explicit consent.
- [ ] Search/indexing, OCR provider, language support, result navigation and retention.
- [ ] Synchronization, offline edits, version history, conflict handling, restore and sharing permissions.
- [ ] Interchange and export: PDF, HTML, image, package import/export; OneNote-specific fidelity must be measured.
- [ ] Notebook UI, canvas zoom/pan, keyboard accessibility and import fuzz testing.

## 8. Access Engine backlog (ACC)

- [ ] Database lifecycle, schema catalog, backup/restore, compact/repair and migration.
- [ ] Tables, typed fields, indexes, constraints, primary/foreign keys and relationship integrity.
- [ ] SQL parser/planner/executor; SELECT/INSERT/UPDATE/DELETE, joins, aggregates, parameters and transactions.
- [ ] Saved queries, query designer, crosstabs and deterministic null/coercion behavior.
- [ ] Form model, controls, validation, event contracts, subforms and navigation.
- [ ] Report model, grouping, sorting, page breaks, calculations, print and PDF export.
- [ ] Import/export, ODBC/SQLite/PostgreSQL adapters and schema migration tools.
- [ ] Multi-user locking, concurrency, isolation, deadlocks, crash recovery and audit.
- [ ] ACCDB/MDB compatibility research; macros/VBA quarantined and never run without explicit safe execution policy.
- [ ] Database UI: table designer, query editor, form/report designer, relationship view and accessibility.

## 9. Shared platform backlog (SHR)

- [x] First local file-backed resource store slice: immutable SHA-256 blobs, resource manifest inspection, version history, optimistic concurrency, idempotency, bounded streaming, integrity checks, path/reparse safeguards and concurrent-writer contract tests (PR #18).
- [ ] Production local/server storage: SQLite metadata repository, PostgreSQL adapter, S3-compatible backend, backup/restore, retention, recovery journal, garbage collection, encryption/key management and operational restore drills.
- [x] First bounded identity/workspace API slice on `pos/core-identity-workspaces` (pending exact-head CI/review): one-time first-admin bootstrap, Identity accounts, secure session cookies, CSRF, login lockout/rate limit, workspace create/list/read, Owner membership, membership-scoped reads, metadata-only audit and workspace-create idempotency.
- [ ] Production identity and tenant operations: email verification, password reset, MFA/passkeys, device/session inventory and revocation, recovery codes, invitations, membership/role administration and account lifecycle UI.
- [ ] Production data protection: EF schema migrations, SQLite/PostgreSQL deployment profiles, encrypted Data Protection key ring, backup/restore and clean-machine recovery tests.
- [ ] SQLite local persistence plus a documented server-side PostgreSQL adapter; migration versioning and forward/backward recovery strategy.
- [ ] Search/index service with per-user access filtering and deletion propagation.
- [ ] Clipboard and drag/drop cross-engine transfer with explicit content types and sanitization.
- [ ] PDF/export/print service with job status, cancellation and per-format fidelity report.
- [ ] Sync engine with offline queue, idempotency keys, retry/backoff, conflict UI and tombstone handling.
- [ ] Collaboration primitives: presence, comments, document locking/co-editing and permission enforcement.
- [ ] REST/OpenAPI and MCP contracts with authentication, scope checks, rate limiting, input validation and audit.
- [ ] Background job queue, scheduler, cron, time zones, cancellation, retry and dead-letter queue.
- [ ] Structured logging, metrics, distributed tracing, health/readiness probes, diagnostics export and PII redaction.
- [ ] Localization, RTL, keyboard access, screen-reader semantics and WCAG 2.2 AA audit.

## 10. Plugin and extension runtime backlog

### Package contract
- [x] Strict manifest v1 for plugin ID, version, publisher, host API compatibility, runtime declaration, entrypoint, allowlisted capabilities, permission requests and dependencies.
- [x] Versioned .posplug ZIP layout; canonical SHA-256 digest, RSA-PSS-SHA256 signature, archive limits, traversal/duplicate/symlink/decompression safeguards.
- [x] Offline key generation and administrator-supplied public-key trust store; unknown or invalid signatures rejected.
- [ ] Add license metadata, engine compatibility declarations, artifact inventory and manifest schema migration policy.
- [ ] Expand dependency resolution beyond exact installed version / wildcard; add SemVer range constraints, conflict explanation and lockfile.

### Installation lifecycle
- [x] CLI inspect, install, list and uninstall operations for a local package store; all installed entries are recorded as InstalledDisabled.
- [x] Install uses an immutable verified package snapshot, bounded staging extraction and atomic directory promotion; duplicate version installs are rejected.
- [ ] Permission-preview/consent UI, enable/disable/activation lifecycle, update and rollback transaction.
- [ ] User, workspace and system install scopes with explicit admin policy.
- [ ] Offline bundle installation UX, progress, cancellation/recovery reporting and no silent external downloads.

### Execution/security
- [x] Manifest permission/capability vocabulary and requested scopes are validated; overbroad filesystem scopes are rejected. This is validation only, not runtime enforcement.
- [ ] Brokered permission enforcement, user consent, isolated process/WASM runtime, resource quotas, timeouts, cancellation, IPC schema validation and output sanitization.
- [ ] Permission revocation, secret isolation, audit events, plugin crash containment and kill switch.
- [ ] Compatibility negotiation, API deprecation, safe mode and extension disable recovery.
- [ ] Plugin SDK, template, local test harness, sample plugin, signing instructions and compatibility tests.

### Installer and distribution
- [ ] Signed plugin repository metadata, release channel, immutable version artifacts and checksums.
- [ ] Install UI and CLI commands; progress, logs, consent prompt, cancellation and rollback status.
- [ ] Clean install/upgrade/downgrade/uninstall tests on supported Windows/Linux/macOS profiles.
- [x] Signed local package creation, manifest/signature validation, disabled-by-default install/list/uninstall and CLI E2E are verified on PR #15.
- [ ] No plugin is labeled execution-ready until sandbox, runtime permission enforcement, lifecycle, update/rollback and escape tests pass.

## 11. Desktop shell, installer and self-hosting backlog

- [ ] Decide and prototype desktop technology (Tauri/Electron/.NET hybrid) with recorded ADR and threat model.
- [ ] Web/shared UI shell, application launcher, document manager, recent items and command palette.
- [ ] Offline application boot with no cloud account or network dependency.
- [ ] Desktop installers per OS, code signing, update channel, repair/uninstall and data-preservation flow.
- [ ] Self-host server image/deployment manifests, reverse proxy/TLS, health checks, secrets, backups and migration job.
- [ ] Admin console, first-run setup, diagnostics, log export and storage quota configuration.
- [ ] Reproducible release bundle: application binaries, plugin catalog, SBOM, licenses, checksums, signatures and release notes.

## 12. Ten-pass audit required before every merge/release

| Pass | Review | Required evidence |
|---|---|---|
| 1 | Scope completeness | Feature IDs mapped to tests and UI/API/file outcomes; no orphaned requirements |
| 2 | Architecture/contracts | Module boundaries, API compatibility, data types, versioning, error model |
| 3 | Code correctness | Build with warnings-as-errors, static analysis, nullability, cancellation and resource lifecycle |
| 4 | File-format correctness | OPC/OOXML schema validation, relationships, content types and round-trip reopen |
| 5 | Preservation/data integrity | Golden fixtures, unknown-part preservation, failed-write hash unchanged, backup/restore |
| 6 | Security | Adversarial archives, active content, injection, permissions, plugin isolation and secret scan |
| 7 | Functional/regression | Unit, integration, negative, property/fuzz and bug-reproduction tests |
| 8 | UX/render/accessibility | Rendered comparison, keyboard flows, screen reader semantics, RTL and localization |
| 9 | Operations/install | Clean install, upgrade, rollback, uninstall, migration and backup recovery |
| 10 | Release sign-off | Exact commit CI, artifact digest, SBOM/license report, compatibility matrix and known-issues list |

Each pass must identify reviewer, exact commit SHA, test run URL, result and open defects. A failed pass blocks promotion.

## 13. Current implementation / PR / CI register

| Item | Current verified state | Remaining boundary |
|---|---|---|
| Foundation and shared .NET API | PR #5 merged; API health/status/discovery, engine registry, contract and smoke checks run successfully on the current main lineage | No production authentication, database, object store, tenant security or deployment profile yet |
| Word text slice + CLI | PR #5 merged and tested | Basic controlled DOCX text workflow only |
| Word rich DOCX authoring | PR #10 merged; exact-head Word workflow passed on the transplanted source branch and PR #15 exact head passed the full Word workflow | Not full Word; advanced layout, multilevel lists, objects, full reference model, editor/review UX, proofing, collaboration, accessibility, legacy formats and Microsoft Word fidelity remain open |
| Excel XLSX package slice | PR #7 baseline is merged; PR #22 and stacked PR #23 have passed their declared exact-head gates. PR #23 hardening head c8ca7f81c56d73605bf29398a00590167a857a49 passed Excel executable tests (7 PASS groups), .NET/API contracts and repository/documentation/isolation validation | Both delivery PRs remain open and unmerged. The delivered scopes are bounded package-level profiles; formula/UI parity, row-filter evaluation/visibility, chart rendering parity, advanced chart families, pivot analysis and broader OOXML preservation remain open |
| Excel calculation kernel | PR #11 merged; parser/formula/package security and .NET/API/contract/repository checks passed on the current-main transplant | Bounded parser/function subset only; date/time, full coercion/locale, cross-sheet refs, named/structured refs, dynamic arrays, volatile/iterative behavior and differential conformance remain open |
| Delivery register | PR #13 initial and PR #16 post-plugin refresh are merged; this PR refreshes the register after PR #18 storage delivery | Governance artifact only; it does not mark open product capabilities complete |
| Plugin package manager v1 | PR #15 merged; exact-head plugin build, signature/security/lifecycle suite, full CLI keygen → pack → inspect → install → list → uninstall E2E, API/contract, repository validator, Word regression and existing Python tests passed | Packages remain InstalledDisabled; runtime/sandbox, permission enforcement, consent, update/rollback, remote repository, activation and cross-platform clean-install tests remain open |
| Local resource store v1 | PR #18 merged; exact code-head storage tests and .NET/API checks passed, with final delivery-register/catalog validation successful; content addressing, immutable versions, manifest inspection, optimistic concurrency, idempotency, integrity and adversarial path/metadata tests passed | File-backed single-host prototype only; no SQLite/PostgreSQL server repository, object storage, authZ, at-rest encryption, backup/restore, garbage collection or public API/MCP integration |
| PowerPoint | First native PPTX create/inspect/slide-text lifecycle slice in PR #24; exact head `0a3575ca604a01b70e41bc07abf0e03f4935b9c9` and descendant PR #27 integration checks passed | Partial only. No arbitrary-deck editing, preservation matrix, shapes/media/charts, layouts/masters UI, notes/review, transitions/animations, rendering/export, interchange or application UI |
| Outlook / OneNote / Access | Partial bounded engines delivered in PRs #25–#27: Outlook EML/MIME file handling, OneNote `.posnote` package lifecycle, Access `.posdb` relational data slice; all passed their exact descendant integration checks on PR #27 head | No live Outlook/Exchange transport, native `.one/.onepkg`, `.accdb/.mdb` compatibility, complete query/form/report engines, provider integration or full product UI |

Current open delivery PRs:
- [PR #22 — worksheet lifecycle, styles, data validation and base native tables](https://github.com/tcoin5007-creator/random-code-lab/pull/22) — Ready for Review; exact-head Excel, .NET/API, repository-validation and Python 3.10–3.13 gates passed; not merged.
- [PR #23 — advanced tables, AutoFilter and native Column/Line charts](https://github.com/tcoin5007-creator/random-code-lab/pull/23) — Ready for Review, stacked after #22; exact-head Excel (7 PASS groups), .NET/API, repository validation and Word regression passed; not merged.
- [PR #24 — native PPTX package lifecycle](https://github.com/tcoin5007-creator/random-code-lab/pull/24) — Draft, stacked after #23; PowerPoint package and LibreOffice Impress tests passed on its exact head; not merged.
- [PR #25 — RFC 5322/MIME EML message engine](https://github.com/tcoin5007-creator/random-code-lab/pull/25) — Draft, stacked after #24; Outlook EML/MIME tests passed on its exact head; not merged.
- [PR #26 — native .posdb relational engine](https://github.com/tcoin5007-creator/random-code-lab/pull/26) — Draft, stacked after #25; Access database tests passed on its exact head; not merged.
- [PR #27 — native .posnote notebook engine](https://github.com/tcoin5007-creator/random-code-lab/pull/27) — Draft, stacked after #26; OneNote, Access, Outlook, PowerPoint, Word and .NET/API exact integration-head checks passed; not merged.
- [PR #28 — API-backed web workspace dashboard](https://github.com/tcoin5007-creator/random-code-lab/pull/28) — Draft, stacked after #27; frontend tests/build, .NET/API and Word regression passed on exact head; not merged.
- [PR #30 — secure Identity and Workspace API foundation](https://github.com/tcoin5007-creator/random-code-lab/pull/30) — Draft, stacked after #28; exact head `75373dbe1bcb0b62d09d32efa21a5a0e452c6cd2` passed .NET/API, frontend, 12 identity integration PASS groups, HTTP smoke, Word regression and repository validation.

Final dependency order: #22 → #23 → #24 → #25 → #26 → #27 → #28 → #30 → subsequent authenticated document lifecycle and editor deliveries. After every upstream merge, retarget the next PR to its new base, rerun the full relevant exact-head CI matrix, resolve reviews and run regression/security checks before moving to the next dependent PR. This sequence does not mean that bounded PRs complete the full Office Suite; the remaining feature backlog and final release gates still apply.

The project repository currently reports public. The existing private-repository requirement is a release blocker: make the repository private through the repository owner/admin settings or an authorized GitHub administration integration before any final publication or real user-data use. No credentials or private documents may be committed while the repository is public.

Useful merged PRs:
- [PR #5 — foundation and initial Word engine](https://github.com/tcoin5007-creator/random-code-lab/pull/5)
- [PR #7 — initial Excel XLSX package engine](https://github.com/tcoin5007-creator/random-code-lab/pull/7)
- [PR #10 — rich Word DOCX engine](https://github.com/tcoin5007-creator/random-code-lab/pull/10)
- [PR #11 — bounded Excel formula calculation kernel](https://github.com/tcoin5007-creator/random-code-lab/pull/11)
- [PR #13 — current delivery register](https://github.com/tcoin5007-creator/random-code-lab/pull/13)
- [PR #15 — signed plugin package manager v1](https://github.com/tcoin5007-creator/random-code-lab/pull/15)
- [PR #16 — delivery register refresh after plugin package manager](https://github.com/tcoin5007-creator/random-code-lab/pull/16)
- [PR #18 — local versioned resource store](https://github.com/tcoin5007-creator/random-code-lab/pull/18)

A feature is promoted only when its exact current PR head passes the relevant workflow set; successful historical source-branch CI is evidence, not a substitute for new-head verification. PR #15 exact-head evidence: [plugin lifecycle/security CI](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53020254060), [.NET API/contracts](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53020254054), [repository boundary/catalog](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53020254025), [Word regression/render smoke](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53020254142), and [parent-project Python test matrix](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53020254017). The local resource store's exact code-head gates are [storage contract/security tests](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53022088391) and [.NET API/contracts](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53022088383); final delivery-register/catalog validation passed at [this head](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53022184743).

## 14. Explicit non-claims

- No Microsoft Office source code, private service endpoint or proprietary binary analysis is claimed.
- LibreOffice rendering checks are regression evidence for LibreOffice, not proof of Microsoft Word/Excel/PowerPoint rendering parity.
- Formula text persistence is not formula calculation.
- A registered engine is not a complete application.
- A signed package manager can build, verify and locally install a plugin package, but does not constitute a sandboxed execution runtime. The current release deliberately keeps installed plugins disabled.
- A green workflow is not sufficient without reviewing its test coverage and artifacts.