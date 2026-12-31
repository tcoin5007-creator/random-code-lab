# Engine and Service Module Contracts

## 1. Product engine contract

Every engine must expose a stable descriptor and a bounded command surface.

Conceptual contract:

```text
EngineDescriptor
  engineId
  displayName
  engineVersion
  contractVersion
  supportedPlatforms
  declaredCapabilities[]
  acceptedFormats[]
  emittedFormats[]
  requiredPermissions[]

EngineCommand
  commandId
  workspaceId
  actorId
  targetId?
  inputSchemaVersion
  input
  idempotencyKey
  correlationId

EngineResult
  status: success | partial | rejected | failed
  output
  warnings[]
  validationErrors[]
  affectedResourceVersions[]
  evidenceReferences[]
```

This is a design contract. It is not yet a generated code interface. The implementation must use typed DTOs/schemas and schema-validation tests.

## 2. Command requirements

- Every user-visible action has a stable command identifier.
- Every command validates workspace, actor, target, input schema, permission and resource version.
- Mutating commands support idempotency where retry is possible.
- Results distinguish validation rejection, partial success and unexpected failure.
- A failed command must not leave an untracked partial write.
- Long-running commands are submitted to a job and expose progress/cancellation where feasible.
- Error codes are stable, localized messages are presentation-layer concerns.

## 3. Resource and version model

Common resource metadata:

- Stable resource ID and workspace ID.
- Engine and resource type.
- Created/modified timestamps and actor IDs.
- Current version and immutable prior version references.
- ETag/content hash.
- Permission and retention metadata.
- Source format, encoding and conversion warnings.
- Parent/child relationships where applicable.

A mutation must include the expected version. On conflict, return a conflict result and preserve both versions; do not silently overwrite.

## 4. Format adapter contract

Each format adapter must expose:

- Format ID, MIME types, extensions and version profile.
- Detection and safe package inventory.
- Read/parse capability set.
- Write/serialize capability set.
- Unsupported and lossy feature reporting.
- Round-trip behavior and package-part preservation policy.
- Resource and execution limits.
- Parser/serializer version.

A format adapter must not invent defaults for information it cannot decode without recording the inference. Unknown parts should remain opaque and be preserved when the surrounding package remains valid.

## 5. Domain-specific contracts

### Word
Document model contains sections, paragraph/run structures, styles, relationships, fields, headers/footers, comments, revisions and object anchors. Pagination/rendering is a separate service from semantic document editing.

### Excel
Workbook model contains sheets, sparse cell storage, styles, names, formulas, calculation graph, tables, chart definitions, pivot metadata and external connection metadata. Calculation results must record the formula engine/version and locale/date-system context.

### PowerPoint
Presentation model contains masters, layouts, themes, slide tree, shapes, text, media references, notes and animation/transition timelines. Rendering must preserve shape order, transforms and text metrics.

### Outlook
Mail model separates MIME message representation from mailbox state and provider synchronization. Calendar recurrence and time-zone rules are first-class domain objects, not formatted strings. Provider tokens remain in the connector secret store.

### OneNote
Notebook structure separates hierarchy (notebook/section/page) from the free-form page content graph. Anchors, ordering and ink data must survive synchronization and serialization.

### Access
Database schema, records, query definitions, form definitions, report definitions, transactions and locking semantics are separate bounded contexts. SQL evaluation and legacy file adapters must not be conflated.

## 6. Domain events

Provisional event families:
- `workspace.created`
- `document.created`, `document.updated`, `document.versioned`
- `workbook.calculation.requested`, `workbook.calculation.completed`
- `presentation.export.requested`, `presentation.export.completed`
- `mail.sync.requested`, `mail.sync.completed`
- `notebook.page.updated`
- `database.schema.changed`
- `plugin.installed`, `plugin.permission.changed`, `plugin.disabled`
- `job.started`, `job.completed`, `job.failed`, `job.cancelled`

Event payloads must contain resource references and safe metadata, not full document or mail content by default.

## 7. API versioning

- Backward-compatible additive changes may remain in the current API version.
- Breaking changes require a versioned endpoint/contract and migration path.
- Plugin manifest version and host API version are separate.
- Deprecated fields require a published removal window.
- Contract tests run for every supported host/plugin compatibility pair.
