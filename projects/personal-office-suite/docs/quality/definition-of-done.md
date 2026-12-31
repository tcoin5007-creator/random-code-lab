# Quality Gates and Definition of Done

## Quality model

The project adopts the following reference standards and practices, applying the relevant parts to the product and its lifecycle:

- **ISO/IEC 25010** — product quality model.
- **ISO/IEC/IEEE 12207** — software life-cycle processes.
- **ISO/IEC/IEEE 29119** — software testing.
- **ISO/IEC 27001** — information-security management principles.
- **OWASP ASVS** — application security verification.
- **WCAG 2.2** — web accessibility.
- **OpenAPI 3.1** — HTTP API contracts.
- **Model Context Protocol (MCP) specification** — agent/tool integration contracts.
- **Semantic Versioning** — release versioning.
- **Conventional Commits** — commit message convention.

These references are engineering baselines, not a claim of certification or conformance. Each release must identify the exact requirements and test profiles that were applied.

## Required gates

| Gate | Required evidence | Failure behavior |
|---|---|---|
| Static quality | Type checking, linting, formatting, dependency audit | Block merge |
| Unit tests | Domain-level tests and coverage report | Block merge |
| Contract tests | API, event, plugin and persistence contract tests | Block merge |
| File-format tests | Parse, serialize, reopen, round-trip and package-part preservation | Block affected release |
| Regression | Reproduction test for every fixed defect | Block merge |
| Security | Threat model, dependency/license scan, parser and permission tests | Block merge for unresolved critical/high findings |
| Accessibility | Keyboard-only and screen-reader checks; WCAG 2.2 AA target | Block release for critical user barriers |
| Reliability | Cancellation, interruption, recovery, retries and data-integrity tests | Block release |
| Performance | Reproducible dataset, hardware profile and latency/memory measurements | Block release when agreed budgets are exceeded |
| Documentation | User behavior, API contracts, known gaps and migration notes | Block merge |

## File compatibility policy

The system must not equate a successful ZIP/XML parse with successful Office compatibility.

For DOCX, XLSX and PPTX, tests must cover:
- Package relationships, content types, part names and unknown-part preservation.
- Namespaces, extensions and markup-compatibility declarations.
- Styles, themes, numbering, fonts, language and locale behavior.
- Embedded images, media, charts, objects and external references.
- Comments, revisions, metadata and custom XML where applicable.
- Reopen in the supported reference application/version.
- Open/save round trips without unreported semantic or visual loss.

Legacy binary Office formats, macro-enabled formats and encrypted/protected files require separate test suites and explicit support levels.

## Acceptance states

A feature progresses through:
1. `UNASSESSED` — not yet inventoried.
2. `RESEARCHED` — supported by evidence or a documented specification.
3. `SPECIFIED` — acceptance criteria and edge cases approved.
4. `IMPLEMENTED` — source and tests exist.
5. `VERIFIED` — all required tests pass on the declared compatibility profile.
6. `DEFERRED` — intentionally postponed with a reason and impact.
7. `UNSUPPORTED_WITH_REASON` — not supported, with a documented safety, licensing, technical, or product reason.

No release may describe a catalog as complete while required items remain `UNASSESSED`.
