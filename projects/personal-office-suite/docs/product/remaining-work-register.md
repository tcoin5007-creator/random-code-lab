# Personal Office Suite — Remaining Work Register and Release Gates

**Baseline commit:** `68221da13e44f272537db3d3b0e4fe7aae02a338` (initial Excel package engine merged).
**Current target:** self-hostable, local-first six-engine productivity suite with separately installable, permissioned extensions.
**Rule:** a task is not complete because documentation, a DTO, a mock screen, a partial package writer, or a successful compile exists. It is complete only when implementation, positive/negative tests, compatibility evidence, documentation and release checks are attached.

## 1. Verified starting point

| Component | Verified state | Remaining truth boundary |
|---|---|---|
| Repository isolation | Initial project confined to `projects/personal-office-suite/` plus dedicated Actions workflows | Every future PR must pass the changed-path gate |
| Shared .NET/API core | .NET 10 host, engine registry, health/status/discovery routes; API smoke and contract checks have passed on recorded runs | No production auth, database, document store, tenancy, rate limits, audit, or deployment yet |
| Word basic DOCX | Initial create/read/append/validate CLI and bounded DOCX package checks passed | Text-first subset only; not general DOCX preservation or Word parity |
| Word rich DOCX | Separate rich implementation branch/PR under active repair and validation | Must not merge until compilation, OpenXmlValidator, round-trip, preservation, extended tests and rendered smoke all pass |
| Excel initial XLSX | PR #7 merged to `main`; build and executable XLSX checks passed on exact PR head | Only create workbook, one sheet, literal cell values, Boolean values, formula-string persistence, package validation; no calculation |
| PowerPoint / Outlook / OneNote / Access | Registered as planned engines | No executable product implementation yet |
| Plugin system | Architecture direction is documented | No validated runtime, installer, package signer, permissions UI, sandbox or rollback-ready release |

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
- [ ] Rich DOCX branch: fix every compiler/schema/test/rendering defect; rebase its work on current `main` without copying unrelated changes.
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
- [ ] Formula tokenizer/parser/AST with operator precedence, references, ranges, strings, sheet-qualified references, names and structured references.
- [ ] Dependency graph, cycle detection, topological order, dirty propagation, incremental recalculation and deterministic full recalculation.
- [ ] Excel error values (#NULL!, #DIV/0!, #VALUE!, #REF!, #NAME?, #NUM!, #N/A, #GETTING_DATA) and exact propagation rules.
- [ ] Coercion semantics for blanks, text, numbers, Booleans, dates and errors; comparison and locale rules.
- [ ] Date systems 1900/1904, serial 60 compatibility behavior, time fractions, leap-year and timezone boundaries.
- [ ] Initial deterministic function families: arithmetic/aggregate, logical, text, lookup/reference, math/trig, date/time, statistical and information.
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

- [ ] Local-first file/document storage with atomic writes, checksums, version history, backup, restore and retention.
- [ ] Identity, user/profile, sessions, MFA-ready auth boundary, workspace/tenant isolation and permission model.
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
- [ ] Versioned manifest schema (plugin ID, version, publisher, engine compatibility, entry points, permissions, dependencies, artifacts, hashes, signature and license).
- [ ] Package format and deterministic archive layout; canonical hashing, size limits and ZIP traversal/duplicate-entry protection.
- [ ] Signature verification and trust roots; unsigned/untrusted plugins disabled by default.
- [ ] Dependency resolution with semantic-version constraints, conflict explanation and lockfile.

### Installation lifecycle
- [ ] Discover, inspect, preview requested permissions, install, enable, disable, update, rollback and uninstall.
- [ ] Atomic staging, integrity verification, migration transaction, health check and rollback on activation failure.
- [ ] User, workspace and system install scopes with explicit admin policy.
- [ ] Offline bundle installation; no silent external downloads or execution during package inspection.

### Execution/security
- [ ] Capability-based permissions (filesystem scopes, network hosts, engine APIs, notifications, clipboard, processes) with least privilege.
- [ ] Isolated process/WASM runtime, resource quotas, timeouts, cancellation, IPC schema validation and output sanitization.
- [ ] Permission revocation, secret isolation, audit events, plugin crash containment and kill switch.
- [ ] Compatibility negotiation, API deprecation, safe mode and extension disable recovery.
- [ ] Plugin SDK, template, local test harness, sample plugin, signing instructions and compatibility tests.

### Installer and distribution
- [ ] Signed plugin repository metadata, release channel, immutable version artifacts and checksums.
- [ ] Install UI and CLI commands; progress, logs, consent prompt, cancellation and rollback status.
- [ ] Clean install/upgrade/downgrade/uninstall tests on supported Windows/Linux/macOS profiles.
- [ ] No plugin is labeled install-ready until package signature, manifest validation, sandbox, permissions, lifecycle and rollback tests pass.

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
| Word rich DOCX authoring | PR #10 merged after exact-head compilation, CLI, Open XML validation, custom-part preservation, rich mutation tests and LibreOffice render smoke | Not full Word; advanced layout, lists, objects, references, review UI, proofing, collaboration, accessibility, legacy formats and Microsoft Word fidelity remain open |
| Excel XLSX package slice | PR #7 merged and tested | Base workbook/cell I/O; no full worksheet model or UI |
| Excel calculation kernel | PR #11 merged; exact-head build, formula/package tests, .NET contract/API checks, repo validation and PR event checks succeeded | Bounded parser/function subset only; full Excel semantics and differential conformance remain open |
| Delivery register | PR #13 open on the current-main base | Governance document only, not product implementation |
| Plugin package verifier/store/CLI | PR #15 merged; Plugin Package workflow (build, CLI help/usage, full keygen → pack → inspect → install → list → uninstall E2E, signed package security/lifecycle tests), .NET API/contract, repository validation and Word DOCX regression workflows all passed on exact PR head | Installed packages remain disabled. Runtime/sandbox, capability broker, consent/enforcement, updates, rollback, remote repository and activation remain open |
| PowerPoint / Outlook / OneNote / Access | Registered as planned engines | No executable engine yet |

Useful merged PRs:
- [PR #5 — foundation and initial Word engine](https://github.com/tcoin5007-creator/random-code-lab/pull/5)
- [PR #7 — initial Excel XLSX package engine](https://github.com/tcoin5007-creator/random-code-lab/pull/7)
- [PR #10 — rich Word DOCX engine](https://github.com/tcoin5007-creator/random-code-lab/pull/10)
- [PR #11 — bounded Excel formula calculation kernel](https://github.com/tcoin5007-creator/random-code-lab/pull/11)
- [PR #13 — current delivery register](https://github.com/tcoin5007-creator/random-code-lab/pull/13)
- [PR #15 — signed plugin package manager](https://github.com/tcoin5007-creator/random-code-lab/pull/15)

A feature is promoted only when its exact current PR head passes the relevant workflow set; successful historical source-branch CI is evidence, not a substitute for new-head verification.

## 14. Explicit non-claims

- No Microsoft Office source code, private service endpoint or proprietary binary analysis is claimed.
- LibreOffice rendering checks are regression evidence for LibreOffice, not proof of Microsoft Word/Excel/PowerPoint rendering parity.
- Formula text persistence is not formula calculation.
- A registered engine is not a complete application.
- A documented plugin architecture is not an installable/sandboxed plugin system.
- A green workflow is not sufficient without reviewing its test coverage and artifacts.
## 15. Plugin package manager verified implementation snapshot

PR #15 merged the bounded v1 signed package workflow. The exact PR-head run passed these jobs:

- Plugin Package verification: source library/tests build, admin CLI build, CLI help and usage error contract, full keygen/pack/inspect/install/list/uninstall CLI lifecycle, signed package security and lifecycle tests.
- Shared .NET API and engine contract checks.
- Repository documentation, feature catalog and changed-path isolation gate.
- Word Engine DOCX, rich mutation, Open XML, preservation and PDF render regression workflow.

Verified command lifecycle: create local RSA key pair and trust store; create a source folder containing manifest and payload; build/sign/verify `.posplug`; inspect; install as `InstalledDisabled`; list; uninstall. No payload execution occurs.

Outstanding plugin delivery: sandbox runtime, capability broker, permission consent/enforcement, resource quotas, process/WASM isolation, IPC, lifecycle health checks, crash containment, kill switch, remote catalog/repository signatures, update/rollback and administrator UI. The package manager is install-ready for disabled storage, not execution-ready.