# Product Capability Catalog

**Scope baseline:** Microsoft Office desktop productivity core approved on 2026-12-31.  
**Catalog rule:** every discovered capability must receive an ID and a status. This catalog is a structured inventory baseline, not a claim that every item has been researched or implemented.

## Status vocabulary

- `UNASSESSED` — listed but not yet evidenced or scoped.
- `RESEARCHED` — evidence/specification captured.
- `SPECIFIED` — acceptance criteria and test cases approved.
- `IMPLEMENTED` — source code and tests exist.
- `VERIFIED` — meets the declared compatibility profile.
- `DEFERRED` — postponed with reason, impact, and revisit condition.
- `UNSUPPORTED_WITH_REASON` — intentionally unsupported with an explicit rationale.

Each catalog row should eventually include: feature ID, owner engine, description, user workflow, input/output formats, platform/version profile, permissions, edge cases, evidence links, tests, and status.

## Shared suite capabilities (SHR)

| ID | Capability group | Required inventory |
|---|---|---|
| SHR-001 | Workspace and identity | Local profile, account lifecycle, authentication, session management, workspace separation, recovery |
| SHR-002 | Navigation and shell | Application launcher, file open/recent, command search, ribbon/toolbar patterns, contextual menus, status areas |
| SHR-003 | File lifecycle | New/open/save/save-as, autosave, recovery, lock handling, version history, conflict handling |
| SHR-004 | Format adapters | OOXML, ODF, PDF, text/CSV, legacy formats, package inspection, conversion warnings |
| SHR-005 | Clipboard and drag/drop | Copy/paste, rich clipboard formats, images, tables, external data, cross-application transfer |
| SHR-006 | Printing and export | Print preview, page setup, PDF export, image export, print fidelity |
| SHR-007 | Search | Global search, in-document search, indexing, filters, ranking, result navigation |
| SHR-008 | Collaboration | Comments, presence, co-editing, sharing, permissions, conflict resolution |
| SHR-009 | Accessibility and localization | Keyboard navigation, focus order, accessible names, screen readers, RTL, locale, dates, numbers |
| SHR-010 | Extensibility | Plugin manifests, capabilities, lifecycle, events, commands, settings, sandboxing |
| SHR-011 | Automation | REST API, MCP tools, task queue, scheduler, cron, webhooks, idempotency |
| SHR-012 | Security and audit | Permission checks, encryption, audit events, malware checks, safe import, policy enforcement |
| SHR-013 | Data portability | Import/export, open standards, backups, workspace export, metadata retention |
| SHR-014 | Offline and sync | Local cache, queued changes, sync status, conflict policy, retry and recovery |

## Word Engine (WRD)

| ID | Capability group | Required inventory |
|---|---|---|
| WRD-001 | Document lifecycle | Blank documents, templates, open/save, autosave, recovery, compare and merge |
| WRD-002 | Text model | Runs, paragraphs, sections, styles, fonts, language and character formatting |
| WRD-003 | Page layout | Margins, orientation, columns, page/section breaks, page borders, background |
| WRD-004 | Headers and footers | Different first/even/odd pages, fields, numbering, linked sections |
| WRD-005 | Lists and outlines | Bullets, multilevel numbering, outline levels, restart/continue numbering |
| WRD-006 | Tables | Layout, merge/split, repeating headers, captions, formulas, nested content |
| WRD-007 | Objects and media | Images, shapes, text boxes, charts, SmartArt-like diagrams, embedded/linked objects |
| WRD-008 | References | TOC, index, footnotes, endnotes, citations, bibliography, cross-references |
| WRD-009 | Review | Comments, tracked changes, accept/reject, compare, document protection |
| WRD-010 | Forms and fields | Content controls, form fields, document properties, field updates |
| WRD-011 | Templates and mail merge | Templates, reusable building blocks, data sources, merge preview and output |
| WRD-012 | Proofing and language | Spelling, grammar integration points, hyphenation, dictionaries, language-specific layout |
| WRD-013 | Navigation and accessibility | Navigation pane, headings, reading order, alt text, accessibility checker |
| WRD-014 | Automation | Macro metadata, add-in points, document automation APIs, safe execution policy |
| WRD-015 | Interchange | DOCX/OOXML, ODT, PDF, RTF, TXT, HTML, legacy DOC and fidelity reporting |

## Excel Engine (XLS)

| ID | Capability group | Required inventory |
|---|---|---|
| XLS-001 | Workbook model | Workbooks, worksheets, visibility, sheet groups, workbook properties |
| XLS-002 | Cell model | Values, formulas, styles, formats, comments/notes, hyperlinks, merged ranges |
| XLS-003 | Calculation engine | Dependency graph, recalculation, volatile functions, iterative calculation, error values |
| XLS-004 | Function compatibility | Function catalogue, arguments, coercion, dates, locale, dynamic arrays, compatibility versions |
| XLS-005 | Data operations | Sort, filter, tables, validation, text-to-columns, remove duplicates |
| XLS-006 | Formatting | Styles, themes, conditional formatting, number formats, rules, row/column dimensions |
| XLS-007 | Named entities | Defined names, structured references, external names, formula scopes |
| XLS-008 | Charts and visuals | Chart families, axes, series, labels, combo charts, sparklines, shapes |
| XLS-009 | Pivot analysis | Pivot tables, pivot charts, grouping, slicers, caches, refresh semantics |
| XLS-010 | Data acquisition | CSV/text/JSON/XML imports, connection metadata, refresh and credentials handling |
| XLS-011 | Data model | Relationships, measures, hierarchy and columnar model compatibility |
| XLS-012 | Analysis tools | Goal seek, scenarios, data tables, solver integration points, statistical analysis |
| XLS-013 | Collaboration and protection | Co-authoring, comments, sheet/workbook protection, sharing and permissions |
| XLS-014 | Automation | VBA metadata, Office Scripts integration points, custom functions, add-ins |
| XLS-015 | Interchange | XLSX/XLSM/XLTX/XLTM, ODS, CSV/TSV, PDF, legacy XLS and fidelity reporting |

The function catalogue must be data-driven and versioned. A function is not considered compatible merely because its name is recognized; argument coercion, arrays, errors, date systems, locale, precision and edge cases must be tested.

## PowerPoint Engine (PPT)

| ID | Capability group | Required inventory |
|---|---|---|
| PPT-001 | Presentation lifecycle | Create, open, save, recover, templates and versions |
| PPT-002 | Slide structure | Slides, sections, layouts, masters, themes and placeholders |
| PPT-003 | Text and shapes | Text runs, bullets, tables, geometry, grouping, alignment and ordering |
| PPT-004 | Media and assets | Images, audio, video, embedded objects, cropping and compression |
| PPT-005 | Charts and diagrams | Native charts, data links, diagram objects and editable shapes |
| PPT-006 | Transitions | Transition types, timing, sound and presentation sequence |
| PPT-007 | Animations | Effects, triggers, ordering, duration, motion paths and timing |
| PPT-008 | Presenter workflow | Notes, presenter view, rehearse timings, screen modes and controls |
| PPT-009 | Review and collaboration | Comments, revisions, sharing and co-authoring |
| PPT-010 | Accessibility | Reading order, alt text, captions, contrast, accessibility review |
| PPT-011 | Export and delivery | PDF, images, video, handouts, print layout and package portability |
| PPT-012 | Interchange | PPTX/PPTM/POTX/POTM, ODP, legacy PPT and fidelity reporting |

## Outlook Engine (OUT)

| ID | Capability group | Required inventory |
|---|---|---|
| OUT-001 | Account and mailbox model | Multiple accounts, profiles, folders, shared mailboxes and delegation |
| OUT-002 | Message composition | Plain text, HTML, rich formatting, signatures, templates and drafts |
| OUT-003 | Message transport and MIME | MIME parsing/serialization, attachments, inline content, headers and encoding |
| OUT-004 | Mail organization | Rules, categories, flags, focused views, archive, junk and retention integration points |
| OUT-005 | Search | Full-text, sender/recipient, date, attachment, folder and advanced queries |
| OUT-006 | Calendar | Events, recurrence, time zones, attendees, availability and reminders |
| OUT-007 | Meeting workflow | Invitations, responses, scheduling, updates, cancellations and conferencing links |
| OUT-008 | Contacts | People, address books, groups, distribution lists and contact resolution |
| OUT-009 | Tasks | Tasks, reminders, categories, due dates and completion state |
| OUT-010 | Offline and sync | Local cache, synchronization, conflict resolution and retry |
| OUT-011 | Security | Phishing safety, attachment scanning, S/MIME integration points, consent and permissions |
| OUT-012 | Interchange and connectors | EML, MSG, ICS, vCard, PST import/export investigation, Graph and IMAP/SMTP adapters |

Mail and calendar data are sensitive. Test fixtures must be synthetic; connector permissions must be narrowly scoped and revocable.

## OneNote Engine (ONE)

| ID | Capability group | Required inventory |
|---|---|---|
| ONE-001 | Notebook hierarchy | Notebooks, section groups, sections, pages and subpages |
| ONE-002 | Free-form canvas | Containers, positioning, text blocks, images and mixed content |
| ONE-003 | Rich content | Formatting, tables, links, attachments, embedded files and printouts |
| ONE-004 | Ink and drawing | Pen, highlighter, eraser, strokes, pressure and conversion integration points |
| ONE-005 | Tags and organization | Built-in/custom tags, task markers, templates and page metadata |
| ONE-006 | Capture | Screen clipping, image capture, audio notes and external content import |
| ONE-007 | Search and OCR | Text search, image OCR, tag search and result navigation |
| ONE-008 | Sharing and sync | Notebook sharing, permissions, offline edits, synchronization and conflict handling |
| ONE-009 | History | Page versions, restore, deleted content and audit history |
| ONE-010 | Interchange | OneNote package/import-export investigation, PDF, HTML and image export |

## Access Engine (ACC)

| ID | Capability group | Required inventory |
|---|---|---|
| ACC-001 | Database lifecycle | Create/open/compact/repair/backup and database properties |
| ACC-002 | Relational model | Tables, fields, types, indexes, primary/foreign keys and relationships |
| ACC-003 | Query engine | Query designer, SQL, joins, parameters, aggregates, crosstabs and saved queries |
| ACC-004 | Forms | Controls, events, subforms, validation, navigation and data entry |
| ACC-005 | Reports | Grouping, sorting, calculations, page layout and print/export |
| ACC-006 | Automation | Macros, VBA metadata, event procedures and safe execution boundaries |
| ACC-007 | Data connectivity | Import/export, linked tables, ODBC and external sources |
| ACC-008 | Multi-user behavior | Record/page locking, concurrency, transactions and split-database model |
| ACC-009 | Security | Roles, permissions, trusted locations, encryption and audit |
| ACC-010 | Interchange | ACCDB/MDB compatibility investigation, SQL/CSV/ODBC and schema migration |

## Ecosystem and extended product candidates

| Area | Current treatment |
|---|---|
| Microsoft 365 cloud storage / OneDrive / SharePoint | Optional connector and interoperability target; local/self-hosted storage must work without it |
| Microsoft Graph | Optional standards-based integration adapter subject to Microsoft API permissions and throttling |
| Office Add-ins interoperability | Research target for supported add-in contracts; does not make the suite a Microsoft Office host |
| Visio | Separate future diagramming product; not part of the first six engines |
| Project | Separate future scheduling/productivity product; not part of the first six engines |
| Publisher and other legacy applications | Assess import/rendering compatibility and lifecycle; do not assume a full legacy editor is in initial scope |

## No-silent-drop rule

New capabilities discovered in public documentation, authorized user workflows, format specifications, or REA evidence must be added to this catalog before a product scope decision. If a feature is deferred or unsupported, its reason and user-visible impact must be recorded. The catalog must be reviewed at every release.


## Verified implementation snapshot — Word Engine first slice

The following rows describe the exact subset delivered by the first Word Engine branch. They do not mark the full capability groups complete.

| Feature ID | Implemented subset | Status | Evidence |
|---|---|---|---|
| WRD-001 | Create a text-only DOCX; read paragraphs; append a paragraph; save via temporary file and replacement | VERIFIED for the controlled DOCX fixture | `PersonalOfficeSuite.Word.Tests` round-trip suite |
| WRD-002 | Paragraph text runs with Arial, 16pt bold title, 11pt body, optional bold/italic | VERIFIED for the controlled fixture | Open XML structure checks and visual test |
| WRD-003 | Letter page geometry, one-inch margins, paragraph spacing and automatic line spacing | VERIFIED for the controlled fixture | LibreOffice visual regression |
| WRD-015 | DOCX package create/open/append/read; legacy DOC, DOCM, RTF and ODT are not supported by this first API | VERIFIED for the tested DOCX path only | Package validator and round-trip tests |

All other capabilities within these groups remain unassessed, researched, specified, deferred, or unsupported only where their own evidence says so. In particular, these statuses do not establish Word version parity, Microsoft Word rendering parity, or arbitrary-document fidelity.


## Excel Engine implementation snapshot — first XLSX package slice

The first Excel code slice implements only the following bounded package operations. It is not a spreadsheet calculation engine and must not be described as Excel parity.

| Feature ID | Implemented subset | Status | Evidence |
|---|---|---|---|
| XLS-001 | Create a workbook with one named worksheet | VERIFIED for the bounded XLSX package slice | ExcelWorkbookService create contract |
| XLS-002 | Write/read inline text, numeric, boolean cells and store formula text | VERIFIED for the bounded XLSX package slice | XLSX round-trip contract checks |
| XLS-015 | Create/open/validate basic XLSX package | VERIFIED for the bounded XLSX package slice | OpenXmlValidator and round-trip tests |

Not implemented by this slice: formula parsing/evaluation/recalculation, dependency graphs, function library, shared strings, rich cell styles, number formats, tables, filters, conditional formatting, named ranges, charts, pivots, data connections, protection, macros, external links, ODS/CSV import-export, print layout, workbook UI, collaboration and arbitrary-workbook fidelity. Formula text is stored but no cached result is calculated. Existing workbooks with unsupported package features are not covered by a blanket preservation guarantee.

## Word Engine implementation snapshot — rich DOCX slice

The following subsets are verified only for controlled fixtures on the branch's exact CI head. They do not complete their parent capability groups.

| Feature ID | Verified subset | Status | Evidence boundary |
|---|---|---|---|
| WRD-001 | Rich DOCX create, inspect, append paragraph/table, page break, safe temporary-copy save and reopen | VERIFIED for controlled DOCX fixtures | Rich Word test executable; CLI basic workflows |
| WRD-002 | Runs, style IDs, paragraph alignment/spacing/outline, bold/italic/underline/strike, font/color/highlight, sub/superscript and links | VERIFIED for controlled fixture | Open XML validation and rendered fixture |
| WRD-003 | Page size, orientation, margins, page-break-before and update-page-layout | VERIFIED for controlled fixture | Reopen assertions and LibreOffice render smoke |
| WRD-004 | Default header/footer and PAGE field, plus replacement of default header/footer | VERIFIED for controlled fixture | Relationship inspection, OpenXmlValidator and PDF output |
| WRD-005 | Single-level bullet/number list definitions and outline level | VERIFIED for controlled fixture | Open XML structure and render smoke |
| WRD-006 | Bounded fixed-width table authoring and append table with first-row header formatting | VERIFIED for controlled fixture | Round-trip inspection and OpenXmlValidator |
| WRD-007 | Inline PNG/JPEG insertion with required alt text and size bound | VERIFIED for controlled fixture | Package image-part inspection |
| WRD-008 | TOC field insertion, bookmarks and one footnote/endnote fixture | VERIFIED for controlled fixture | Package inspection; TOC pagination/build is external |
| WRD-009 | Comment and tested tracked insert/delete accept/reject operations | VERIFIED for controlled fixture | Revision/comment counts and content assertions |
| WRD-010 | PAGE field and TOC field insertion, not full field recalculation | PARTIAL | Field codes verified; field result update belongs to office host |
| WRD-015 | DOCX-only create/open/append/validate rich package path | VERIFIED for controlled DOCX fixtures only | OpenXmlValidator and LibreOffice render smoke |

Unsupported features remain open, including all advanced capabilities not listed in these rows. Do not promote a parent group to complete based on a tested subfeature.
## Excel Engine implementation snapshot — first calculation-kernel slice

The initial formula-kernel branch passes its exact-head build and executable tests. The same implementation is being transplanted onto the post-Word-merge main base; the new branch remains `IMPLEMENTED` until its own exact-head CI completes.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| XLS-002 | Formula AST, typed values, cell/range references and cached-result persistence | IMPLEMENTED pending transplant CI | ExcelFormulaEngine and worksheet recalculation tests |
| XLS-003 | Recursive precedent evaluation, dependency extraction, circular detection, parser/dependency limits and bounded recalculation | IMPLEMENTED pending transplant CI | Formula engine workbook tests |
| XLS-004 | Initial aggregation/logical/math/text/information function subset in the formula-kernel specification | IMPLEMENTED pending transplant CI | Function subset tests; cross-application conformance remains open |

Not implemented: complete Excel coercion, dates/time systems/functions, external and cross-sheet references, defined names, structured references, dynamic arrays/spills, iterative/volatile calculation, complete Excel function catalogue, financial/statistical/engineering function families, incremental dependency invalidation, calculation chain, workbook-scale performance profile and Microsoft Excel differential conformance. Formula text calculation is not full Excel compatibility.

## Verified plugin package manager implementation snapshot

The bounded local plugin package lifecycle is implemented and verified on its current source branch. It does not include code execution or plugin activation.

| Capability | Verified behavior | Status |
|---|---|---|
| Package manifest and version contract | Strict JSON manifest, host API compatibility, bounded capability/permission/dependency lists | VERIFIED for manifest v1 |
| Package integrity | Canonical SHA-256 digest over uncompressed entries; RSA-PSS-SHA256 detached signature | VERIFIED for RSA 2048–8192-bit test keys |
| Trust | Administrator-provided public-key trust store; unknown signer rejected | VERIFIED for local trust-store fixture |
| Archive safety | Size, entry-count, compression-ratio, path traversal, duplicate and symlink checks; unexpected root entries rejected | VERIFIED for tested adversarial fixtures |
| Package build | Source-folder validation, normalized package paths, signing and verification before promotion | VERIFIED for CLI fixture |
| Local installation | Verified snapshot, staging extraction, atomic directory promotion, duplicate-install rejection | VERIFIED for local store fixture |
| Inventory and uninstall | Metadata path integrity, list and isolated package removal | VERIFIED for tested lifecycle |
| Activation/runtime | No payload execution; all packages remain disabled | NOT IMPLEMENTED — intentionally blocked pending sandbox and permission broker |

Feature mapping: SHR-010 (extensibility), SHR-012 (security and audit), SHR-013 (data portability) and SHR-011 (automation integration points). These are partial implementation records, not full group completion.


## Shared Storage Engine — Local Resource Store first slice

The initial local-first storage adapter provides immutable content-addressed blobs and a versioned resource manifest. It does not yet implement SQLite/PostgreSQL metadata repositories, object storage backends, backups, garbage collection, encryption-at-rest or retention policies.

| Feature ID | Implemented subset | Status | Evidence |
|---|---|---|---|
| SHR-003 | Create, inspect manifest, append immutable resource versions with expected-version checks, atomic metadata replacement and read-old-version support | VERIFIED for the bounded local resource-store profile |
| SHR-012 | Bounded content input, safe identifiers/file names, no-follow/reparse-point checks, SHA-256 verification, per-resource process lock | VERIFIED for the bounded local resource-store profile |
| SHR-013 | Content-addressed storage and metadata-based version history for local resource bytes | VERIFIED for the bounded local resource-store profile |

Limits and semantics are specified in `docs/product/local-resource-store-first-slice.md`. This store is a local file-backed prototype. It is not yet the authoritative multi-user/server metadata database and does not itself provide identity, workspace authorization, encryption, backup or remote object storage.

## Excel Engine implementation snapshot — worksheet, style, validation and native-table tranche

The bounded operations below passed the PR #22 exact-head Excel, .NET/API, repository-validation and Python test workflows. They are VERIFIED only for the controlled package-level contract exercised by the tests; this does not complete any parent Excel capability group or establish general workbook fidelity.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| XLS-001 | Add, rename, move, list, hide, very-hide, unhide and delete worksheets; relationship checks; active-tab recovery; final-visible-sheet protection; formula/defined-name guards; LocalSheetId scope maintenance across insert/move/delete | VERIFIED for the bounded PR #22 profile | ExcelWorkbookStructureService lifecycle, active-tab, scoped-name index and atomic-failure tests |
| XLS-002 | Apply and inspect reusable cell styles on A1 cells and bounded rectangular ranges, including font underline, border color and custom number formats | VERIFIED for the bounded PR #22 profile | ExcelCellStyleService round-trip, inspection, deduplication and invalid-style atomicity tests |
| XLS-005 | Create/list/remove native tables with bounded ranges, unique headers, AutoFilter relationships and overlap guards; add/list/remove list, whole, decimal, date/time, text-length and custom-formula validation rules with bounded operators and prompts | VERIFIED for the bounded PR #22 profile | ExcelTableService and ExcelDataValidationService positive, negative, round-trip and package-validation tests |
| XLS-006 | Font, solid fill, uniform borders, alignment, wrap and custom number formats with style-table deduplication | VERIFIED for the bounded PR #22 profile | Style deduplication, complete inspected snapshot fields, format ID and OpenXmlValidator tests |

Evidence: PR #22 (POS-EXCEL-0004) exact-head workflows; the Excel test executable reports successful XLSX creation/value/formula storage, worksheet lifecycle/active-tab recovery, style/number-format round-trip, data-validation round-trip and native-table creation/removal.

Limits: no conditional formatting, themes, data bars, icon sets, color scales, full style inheritance, user-entry-time validation UI, named-list resolution, calculated table columns, structured-reference rewriting, totals rows, table expansion or complete Excel-specific behavior. Native table creation rejects table/table and table/defined-name collisions rather than attempting implicit renaming. Worksheet rename/delete remain conservative and do not claim complete reference-graph rewriting.

## Excel Engine implementation snapshot — advanced tables, AutoFilter and native charts

The PR #23 tranche is VERIFIED for the bounded package-level contract on exact head c8ca7f81c56d73605bf29398a00590167a857a49. Its three exact-head workflows passed after review-driven hardening: Excel XLSX executable acceptance tests, .NET/API contracts and HTTP smoke test, and repository/documentation/isolation validation. The exact Excel test executable reported seven PASS groups. This does not complete any parent Excel capability group or establish general workbook fidelity.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| XLS-005 | Rename native tables; bounded final-data-row resize with table AutoFilter synchronization; built-in table-style flags; column/header rename with structured-reference guard; worksheet/table AutoFilter metadata with exact-value multi-column criteria, include-blanks, inventory and clear semantics | VERIFIED for the bounded PR #23 profile | Exact-head Excel executable: advanced table, AutoFilter, overlap and atomic-failure regression groups; OpenXmlValidator after mutations |
| XLS-008 | Native editable column and line charts; Worksheet Drawing/DrawingsPart/ChartPart relationships; series formulas linked to worksheet source cells; chart inventory and isolated removal; bounded source and overflow-safe drawing-anchor validation | VERIFIED for the bounded PR #23 profile | Exact-head Excel executable: chart relationship, source formula, multiple-chart, removal, invalid-input and source-byte-preservation checks |

Exact-head CI evidence:
- Excel Engine verification — [run 53131079426](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53131079426) — success; seven executable PASS groups.
- .NET/API verification — [run 53131079404](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53131079404) — success; API build, contract checks and HTTP smoke test.
- Repository/documentation validation — [run 53131079388](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53131079388) — success; 88 unique feature IDs and all 16 changed paths within the approved project boundary.

Review-hardening regressions in exact head c8ca7f81... cover retaining AutoFilter range metadata after clearing the final column criterion, rejecting table resize into worksheet-level AutoFilter ranges without changing source bytes, and rejecting chart anchor coordinates that would overflow integer arithmetic.

Compatibility boundary: AutoFilter stores exact-value criteria but does not evaluate row visibility or hide/unhide rows. Charts reference source cells but the engine does not build full cached chart point collections or render chart previews. Only column and line chart families are supported; Microsoft Excel rendering parity is not claimed. Table resize changes only the final data row; no totals-row, calculated-column, formula-autofill, structured-reference rewrite, table expansion, advanced filter, or pivot behavior is included.

PR #22 and PR #23 are both verified for their stated bounded scopes but remain open and unmerged. PR #23 is stacked on PR #22; merge order is #22 first, then retarget and revalidate #23 against main.

## PowerPoint Engine implementation snapshot — first native PPTX slice

PR #24 adds the first executable native PresentationML package service. This is a partial implementation of the PowerPoint feature groups, not completion of the overall PowerPoint engine.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| PPT-001 | Create a new PPTX package with bounded title and ordered slide definitions; create/open/inspect the package; append and remove slides; reject removal of the sole remaining slide | VERIFIED for the bounded PR #27 integration head | `PowerPointPresentationService`; executable acceptance suite passed on code head `e170c42e23faf7a765d1f920fe7dce9fd33d7553` |
| PPT-002 | Create one fixed 16:9 master and blank layout; create native title/body text shapes; preserve slide sequence and text through package close/reopen | IMPLEMENTED — exact-head release revalidation pending after the final documentation/core-registry commits | Open XML package creation, reopen inspection and OpenXmlValidator acceptance checks |

The acceptance executable has passed the controlled flow: create a two-slide presentation, validate, reopen and inspect title/text/order, append a slide, remove an interior slide, remove one of two remaining slides, reject removal of the sole remaining slide, reject invalid indexes and invalid definitions, reject overwriting without explicit permission, and verify byte-for-byte preservation after rejected operations.

Compatibility boundary: this slice does not edit arbitrary external decks; does not provide arbitrary shape geometry, tables, images, audio/video, native charts, notes, comments, transitions, animations, user-defined masters/layouts/themes, presenter view, rendering/export, legacy format conversion, application UI or Microsoft PowerPoint rendering parity. Do not mark PPT-001/PPT-002 complete beyond the specific sub-capabilities in the table. All other PPT feature IDs remain open until independently implemented and verified.

## Outlook Engine implementation snapshot — first RFC 5322 / MIME EML slice

PR #25 adds a bounded local EML message-file engine using pinned `MimeKit.Core 5.2.1` (MIT). This is a partial implementation of the Outlook message/transport feature groups, not an Outlook mailbox client or provider integration.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| OUT-002 | Create EML messages with one sender, bounded To/Cc/Bcc lists, Unicode subject/display names, plain-text and optional HTML body alternatives, bounded MIME attachments | VERIFIED for the bounded PR #27 integration head | `OutlookMessageService.CreateEml`; synthetic message fixtures |
| OUT-003 | Parse/inspect RFC 5322/MIME EML, read header/body/recipient/attachment metadata, decode a selected attachment and preserve attachment bytes on round-trip | VERIFIED for the bounded PR #27 integration head | `OutlookMessageService.Inspect` and `ReadAttachment`; bounded parser options and attachment limits |
| OUT-012 | EML creation/read path for the portable message-file subset only | PARTIAL | No MSG/PST, ICS/vCard, IMAP, SMTP, Exchange, Graph or Outlook mailbox interoperability yet |

Acceptance cases include Unicode subject round-trip, To/Cc/Bcc, multipart/alternative, attachment metadata and byte equality, no-overwrite and source hash preservation, invalid mailbox/header/filename rejection, attachment count and index limits, empty EML rejection and no partial output after invalid creates.

Security boundary: HTML is returned as inert data and must be sanitized before UI rendering. Attachments are not executed. The parser applies MIME nesting/header/address-group limits and the service bounds package/body/attachment sizes. No transport or live account credentials are included.

This slice does not complete OUT-001 through OUT-012. Outlook account/profile, mailbox folders/sync, search, threads, flags/categories/rules, calendar/meetings, contacts, tasks, provider adapters, OAuth consent/token lifecycle, S/MIME, phishing detection, malware scanning, UI, offline cache and collaboration remain open.

## Access Engine implementation snapshot — first native .posdb relational slice

PR #26 adds a bounded local relational database engine using Microsoft.Data.Sqlite 11.0.1 on .NET 10. The native format is .posdb; it is not an Access .accdb/.mdb file engine and does not claim ACE/Jet or Microsoft Access compatibility.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| ACC-001 | Create a native .posdb file with application identifier, format version, title metadata, same-directory temp staging and integrity check before promotion | IMPLEMENTED — exact-head verification pending | AccessDatabaseService.Create; bounded SQLite package and atomic overwrite guards |
| ACC-002 | Typed table/column definitions; single-column primary key, integer auto-increment, unique/nullability, column foreign keys and explicit delete actions; schema inspection | IMPLEMENTED — exact-head verification pending | AccessDatabaseService schema validation and Inspect; SQLite constraints |
| ACC-003 | Parameterized row insert, transactional batch rollback, bounded paged reads and database integrity/foreign-key checks | IMPLEMENTED — exact-head verification pending | AccessDatabaseService.InsertRowsTransactionally, ReadRows and CheckIntegrity; no arbitrary caller-supplied SQL |

Acceptance coverage includes SQL-injection-looking data preserved as a parameter value, related-table insert, foreign-key and unique-constraint rejection, all-or-nothing batch rollback, pagination, integrity/foreign-key checks, no-overwrite SHA-256 preservation, .accdb refusal and corrupt-file rejection.

Compatibility boundary: the service supports only its own SQLite-backed .posdb container. It does not parse or write .accdb/.mdb, ACE/Jet metadata, Access SQL, saved queries, composite keys, forms, reports, macros, ODBC, multi-user hosting or the Access UI. Microsoft.Data.Sqlite transactions follow SQLite semantics and do not imply Access parity.

The Access engine remains PARTIAL; do not mark ACC-001/ACC-002/ACC-003 fully complete based on this bounded subfeature.

## OneNote Engine implementation snapshot — first native .posnote notebook slice

PR #27 introduces an independently designed ZIP/JSON notebook format. This is not Microsoft OneNote .one/.onepkg compatibility and does not complete any full OneNote capability group.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| ONE-001 | Create and inspect a notebook with named sections, stable page IDs, ordered pages and a versioned package manifest | VERIFIED for the bounded PR #27 integration head | OneNoteNotebookService.Create/Inspect; .posnote package validation |
| ONE-002 | Page content model with Heading, Text and ToDo blocks; mutate ToDo state; append/remove pages; retain one page | VERIFIED for the bounded PR #27 integration head | OneNoteNotebookService.AppendPage/SetTodoChecked/RemovePage; executable acceptance tests |
| ONE-003 | Attach bounded binary payloads to pages, persist MIME/name/length/SHA-256 metadata and read attachment bytes back | VERIFIED for the bounded PR #27 integration head | Attachment round-trip and SHA-256/length validation |
| ONE-010 | Native .posnote create/open/inspect/edit lifecycle only | PARTIAL | No .one/.onepkg or PDF/HTML export/import; no third-party OneNote package preservation claim |

Security boundary: the ZIP reader rejects unsafe paths, duplicate/unknown entries, symlink entries, excessive expansion and invalid attachment hashes. Content and attachments remain inert. The v1 format explicitly rejects unknown package entries; it does not silently claim to preserve arbitrary external packages.

The OneNote Engine remains PARTIAL. Free-form canvas, ink, tags, search/OCR, audio/screen capture, sharing/sync, OneNote interoperability, UI and accessibility remain open.

### Stacked integration evidence — exact PR #27 head

Exact integration head: `6e84e5195a992da45a2f8849518049e9aab8eda1` (PR #27). The descendant branch includes PRs #22–#26 and reruns the applicable engine checks on the combined code state.

| Area | GitHub Actions run | Result |
|---|---:|---|
| OneNote .posnote | [53137954863](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53137954863) | PASS — build 0 warnings/0 errors, notebook lifecycle, attachments, ZIP safety and atomic rejection |
| Access .posdb | [53137954865](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53137954865) | PASS — schema, parameterized data, FK/unique constraints, transaction rollback, pagination and integrity |
| Outlook EML/MIME | [53137954912](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53137954912) | PASS — Unicode, recipient groups, multipart, attachment bytes and negative/security cases |
| PowerPoint PPTX | [53137954859](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53137954859) | PASS — PPTX round-trip and independent Impress PDF rendering |
| Word DOCX regression | [53137954881](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53137954881) | PASS — round-trip, preservation and visual/PDF regression |
| .NET/API + six-engine contracts | [53137955002](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53137955002) | PASS — API build, contract checks and HTTP smoke |
| Repository/doc boundary (push on same head) | [53137949833](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53137949833) | PASS — project-boundary/catalog validation |

These results establish the exact bounded slices in the PR stack on this integration head. They do not complete the full six applications, do not establish Microsoft Office parity, and do not replace human code review, security review, clean-machine deployment or the full release gates above.

## Web Workspace — first API-backed dashboard slice

PR #28 introduces the first React/Vite frontend foundation. It is a dashboard and capability catalog, not the complete suite UI.

| Feature ID | Implemented subset | Status | Evidence boundary |
|---|---|---|---|
| WEB-001 | Responsive application shell, six-engine navigation, overview cards and engine detail pages backed by API discovery | VERIFIED for bounded PR #28 head 7bf4a2ac9e3c08508025c4b5f35ea6f8602de1f0 | .NET run [53139883022](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53139883022) built and ran frontend tests/build and API contracts |
| WEB-002 | Persian default, English switch, RTL/LTR direction, responsive sidebar and keyboard-visible focus states | VERIFIED for the bounded PR #28 source/test profile | Frontend test and production build run [53139883022](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53139883022); full WCAG 2.2 AA audit remains open |
| WEB-003 | Read-only API client with JSON/content-type checks, same-origin credentials, no-store cache and explicit error/retry states | VERIFIED for the bounded PR #28 head | API HTTP/static-asset smoke test and frontend tests/build run [53139883022](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53139883022) |
| WEB-004 | Reduced-motion CSS, responsive breakpoints, labeled controls, semantic headings, live error announcement and tested core color pairs | PARTIAL — full WCAG 2.2 AA audit remains open | Static source review and contrast check only; assistive technology, keyboard, zoom and screen-reader audits remain pending |

The UI shows only the bounded capability slices in the feature catalog. It does not fabricate fallback data when the API is unavailable, and its editor actions remain disabled because document editing APIs, persistence and authorization are not yet implemented.

The current frontend has no committed npm lockfile; the CI uses `npm install` with exact direct dependency versions. Reproducible dependency locking and software-supply-chain review are release blockers.

Not implemented in this slice: authentication, account/workspace selection, document managers, real editors, upload/download, search indexing, recent files, version history, comments/collaboration, plugin permission/activation UI, background jobs, backup/restore and deployment wizard.

## Identity and Workspace API — secure first integration slice

PR #30 implements the first server-enforced account/session/workspace boundary on exact head \`75373dbe1bcb0b62d09d32efa21a5a0e452c6cd2\`. The bounded profile is **VERIFIED** against the test matrix below. This does not make the whole SHR-001, SHR-003 or SHR-012 capability groups complete.

| Feature ID | Verified subset | Status | Evidence boundary |
|---|---|---|---|
| SHR-001 | First-run-only administrator bootstrap with an out-of-band credential; ASP.NET Core Identity account creation; login/logout; authenticated-principal endpoint | VERIFIED for bounded PR #30 head | [.NET/API and integration run](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976240); no public registration, email verification, password reset or MFA |
| SHR-001 | Workspace create/list/read, Owner membership for creator, active membership filtering on every read, non-member ID disclosure prevention | VERIFIED for bounded PR #30 head | 12 executable integration PASS groups include second-user isolation; run [53143976240](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976240) |
| SHR-012 | Secure HttpOnly/Secure/SameSite=Strict host cookie, antiforgery request token on mutations, password rules, five-failure lockout, eight-per-minute IP rate limit and security response headers | VERIFIED for bounded PR #30 head | Cookie, CSRF, failed-login, logout and bootstrap tests in run [53143976240](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976240) |
| SHR-012 | Workspace audit event metadata with correlation ID and no document-content or credential fields | VERIFIED for schema and emitted workspace operations in bounded PR #30 profile | \`WorkspaceAuditEvent\`; retention/export, tamper-evidence and operational monitoring remain open |
| SHR-003 | Initial SQLite identity schema with schema-version marker, fail-closed unknown-schema behavior and UTC tick converters | VERIFIED for fresh-install schema bootstrap in bounded PR #30 profile | \`IdentityDatabaseInitializer\`; it is not a production schema-upgrade system |
| SHR-011 | Idempotent workspace creation using request hash, unique actor/operation/key index, replay and conflicting-request rejection | VERIFIED for bounded PR #30 head | Positive replay and changed-request conflict tests in run [53143976240](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976240) |

### Exact-head CI evidence

| Gate | Run | Result |
|---|---:|---|
| .NET API build, engine contracts, frontend tests/typecheck/build, 12 Identity/Workspace integration PASS groups and HTTP smoke | [53143976240](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976240) | PASS |
| Word DOCX round-trip, package preservation and visual/PDF regression | [53143976239](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143976239) | PASS |
| Repository docs/catalog/project-boundary validation | [53143970077](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143970077) | PASS |
| Push-triggered .NET verification on the same exact code head | [53143970058](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53143970058) | PASS |

The .NET build completed with zero warnings and zero errors. The integration executable logged 12 PASS groups. These checks establish the bounded behavior listed here; they are not a substitute for independent code/security review.

Detailed contract, bootstrap procedure, environment variables, cookie/CSRF model, data boundary and known limitations: [identity-workspace-first-slice.md](identity-workspace-first-slice.md).

**Not yet exposed:** document metadata/content, upload/download, editing, search, collaboration, connector credentials and plugin activation. The next delivery must connect immutable resource versions to this identity boundary and enforce membership/role checks for each document operation.

**Release blockers:** versioned EF schema migrations and backup/restore; encrypted Data Protection key storage; account recovery/email verification/MFA; session inventory/revocation; member invitations and role administration; PostgreSQL/server multi-tenant profile; enforced HTTPS deployment; independent security review.
