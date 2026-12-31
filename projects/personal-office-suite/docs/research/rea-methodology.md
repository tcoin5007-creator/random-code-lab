# REA Research and Reverse-Engineering Method

**Reference repository:** [morluto/rea](https://github.com/morluto/rea)  
**Primary skill:** `reverse-engineer-anything`  
**Skill file:** [`.agents/skills/reverse-engineer-anything/SKILL.md`](https://github.com/morluto/rea/blob/main/.agents/skills/reverse-engineer-anything/SKILL.md)  
**Skill version observed during initial research:** `64`  
**License reported by upstream README:** MIT; review upstream license before redistributing any upstream code or bundled material.

## 1. Purpose and boundary

REA is a research instrument for examining a shipped application, package, binary, browser session, or recorded runtime behavior. It is not a replacement for ordinary source-repository inspection and is not a runtime dependency of Personal Office Suite.

The REA skill explicitly distinguishes:
- ordinary analysis of a complete source repository, for which normal repository tools should be used; and
- claims that depend on a shipped binary/package, decompilation, runtime evidence, or behavior not established by available source, for which REA may be appropriate.

REA must only be used on software artifacts, sessions, or recordings the project owner is authorized to inspect. Do not bypass authentication, licensing, access controls, anti-tamper controls, encryption, or service restrictions. Do not collect credentials or unrelated private data.

## 2. Target selection

The analyst must first identify an actual target and its artifact type. Never assume that every Office component uses the same runtime or packaging format.

| Target evidence | REA route to evaluate | Guardrail |
|---|---|---|
| Windows native executable or DLL | Native binary workflow: open the authorized binary, inspect metadata and only then use compatible provider tools | Do not infer behavior from static code alone |
| Managed .NET assembly | Managed artifact inspection and focused metadata/IL analysis | Route only after the artifact is identified as managed |
| JavaScript/Electron package or ASAR | JavaScript application analysis; inspect package inventory before focused module tracing | Use only if the supplied artifact is actually JavaScript/Electron |
| Office on the web / browser-hosted workflow | Browser target discovery and declared scenario capture; passive network evidence only where authorized | Use an approved account and allowlisted origins; exclude secrets and unrelated traffic |
| Recorded HAR/SAZ or network trace | Network-capture inspection and scoped evidence views | Do not fetch captured URLs or claim live network attribution from a passive recording |
| Local desktop runtime | The relevant runtime-observation route for the identified process and OS | Do not launch, attach, mutate, or instrument a target beyond explicit scope |
| DOCX/XLSX/PPTX package | Prefer Open XML/ZIP/XML format tooling and published schemas; REA is not the default document-format parser | Preserve unknown package parts and treat embedded active content as untrusted |

## 3. Investigation protocol

1. **Frame the question.** Define one observable behavior, input, expected output, application/version, OS, and user workflow.
2. **Identify the target.** Record source of the artifact, product build/version, hashes, OS, architecture, and authorization scope.
3. **Choose the minimum appropriate route.** Use the REA skill's target-routing instructions and the actual tools/schemas available from the connected REA server.
4. **Start summary-first.** For large packages or graphs, request a summary and then page only relevant evidence. Avoid repeating unchanged calls.
5. **Trace the behavior.** Follow the actual data/control path from user action to state change, persistence or output. Use runtime observation only when static or specification evidence cannot answer the question and runtime access is authorized.
6. **Corroborate.** Compare static observations, runtime observations, public API/file specifications, and controlled test outputs.
7. **Record gaps.** Preserve incomplete coverage, unknowns, failure classifications, and the limits of the selected analysis.
8. **Reconstruct independently.** Convert verified behavior into a clean specification and independently authored implementation with no proprietary source copying.
9. **Build regression fixtures.** Turn valid observations into tests using synthetic or authorized data.
10. **Review licensing and privacy.** Ensure the analysis and resulting artifacts may be retained and shared in this public repository.

## 4. Evidence ledger schema

Every material finding must be entered in the research ledger with:

- Finding ID and title.
- Application, product version/build, OS and architecture.
- Artifact type, source, size, SHA-256 and acquisition date.
- REA version, skill version, provider and relevant tool names.
- Evidence IDs and exact evidence locations.
- Question investigated and declared scope.
- Observation (what the evidence directly shows).
- Inference (reasoned interpretation, with assumptions).
- Unknowns and untested scenarios.
- Confidence: high / medium / low, with justification.
- Reproduction steps and fixture reference.
- Legal/privacy review and sharing classification.
- Feature-catalog IDs affected.
- Status: open / corroborated / contradicted / superseded.

A screenshot, string, function name, decompiled pseudocode, or network endpoint alone does not prove complete application behavior.

## 5. Office-specific investigation plan

### Word
Investigate document model and editing behaviors such as pagination, section inheritance, styles, fields, tracked changes, comments, tables, and object anchoring. Pair application observations with OOXML package inspection and repeatable documents.

### Excel
Investigate formula semantics, dependency recalculation, dynamic arrays, workbook/sheet state, pivot behavior, data validation, charts, import/refresh workflows, and macro/add-in boundaries. Build a versioned function compatibility suite and compare calculated values, displayed values, errors, and serialized formulas.

### PowerPoint
Investigate slide/master/layout inheritance, shape transforms, themes, text overflow, embedded media, transition/animation timing, presenter workflow, and export fidelity. Compare both package structure and rendered output.

### Outlook
Investigate message composition, MIME interpretation, mailbox/folder state, rules, search, recurrence, time-zone handling, invitations, delegated access, and synchronization. Only use synthetic test mailboxes or a specifically authorized test account.

### OneNote
Investigate notebook hierarchy, page/canvas positioning, free-form containers, ink, attachments, tags, search, OCR and synchronization. Preserve ordering, anchors and embedded resources.

### Access
Investigate schema, data types, keys, relationships, query semantics, form/report behavior, transaction/locking semantics and import/export. Use synthetic databases; do not inspect third-party or business databases without explicit authorization.

## 6. Safety and evidence handling

- Imported Office documents and archives are untrusted inputs. Do not execute macros, scripts, embedded OLE content, external links, or formulas with side effects during analysis.
- Use isolated test VMs and disposable profiles for executable application analysis.
- Do not store live mailbox captures, private documents, tokens, cookies, or user identifiers in this public repository.
- Keep complete evidence in the authorized local research workspace; commit only sanitized summaries, synthetic fixtures, hashes, and reproducible procedures.
- Static analysis does not establish runtime behavior. Passive captures do not establish current live behavior. Negative findings must be bounded by the observed scope.
- Never describe a broad investigation as complete while requested questions remain unresolved.

## 7. Current execution status

The upstream REA repository and its primary skill instructions have been reviewed for this baseline. A REA MCP server, local REA CLI, Office installation, and authorized Office target artifacts were not available in this execution environment. Therefore no Office binary, browser session, live process, or network traffic has been analyzed with REA yet. This is an explicit prerequisite for the artifact-level investigation phase, not a completed reverse-engineering result.

Setup instructions from upstream should be followed on a dedicated authorized analysis workstation, after reviewing the setup plan and dependencies. The skill describes `npx rea-agents setup` for supported clients and the `rea-agents` CLI for analysis; installing a skill alone does not register an MCP server or install binary-analysis providers.
