# Local Resource Store — First Delivery Slice

**Module:** `PersonalOfficeSuite.Storage`  
**Runtime:** .NET 10, no external package dependency  
**Persistence profile:** local filesystem, content-addressed blobs and JSON resource manifests  
**Compatibility boundary:** local, single-host prototype; not a server-grade shared database or object-storage service.

## Implemented contract

- Store immutable binary blobs under a SHA-256-derived path.
- Partition resource manifests by workspace ID and resource ID.
- Assign monotonically increasing resource versions and preserve prior versions.
- Require `expectedVersion` for updates; stale or omitted preconditions fail without committing a new manifest version.
- Support idempotent retries using a bounded idempotency key. Reuse with different content or metadata is rejected.
- Replace the resource manifest through a temporary file and same-directory atomic promotion.
- Serialize concurrent updates to one resource using an exclusive lock file; independent resources have independent locks.
- Verify blob size and SHA-256 whenever an existing content-addressed blob is reused or a stored version is read.
- Apply path/identifier/file-name/type validation, configurable blob/history/metadata limits and reparse-point checks.
- Expose validated resource-manifest inspection, list-versions and read-specific-version operations; stored file bytes are not parsed or rewritten.

## API semantics

### PutVersionAsync

The caller supplies workspace ID, resource ID, resource type, source stream, file name, media type, actor ID and an expected version.

- Create: resource does not yet exist; `expectedVersion` may be omitted or set to `0`.
- Update: resource exists; `expectedVersion` must exactly equal `currentVersion`.
- Idempotent retry: an existing idempotency key with the exact same content hash, length, filename, media type and actor returns the earlier version.
- Idempotency conflict: the same key with different operation content/metadata is rejected.
- A resource's `resourceType` is immutable after the first version.
- A failed optimistic-concurrency check does not change the resource manifest. A successfully staged blob may remain orphaned if a later metadata commit fails; content-addressed orphan collection is a future maintenance task.

### ReadVersionAsync

Returns the immutable metadata for the selected version and the original bytes. It verifies the descriptor length and SHA-256 digest before returning content. Missing resources and missing versions are distinct errors.

## Resource layout

```text
store-root/
  blobs/sha256/<first-two-hex>/<sha256>
  workspaces/<workspace-id>/resources/<resource-id>/
    resource.json
    .resource.lock
  .staging/<random>.staging
```

Blobs are immutable and can be deduplicated across resources when content hashes match. Resource manifests preserve logical identity and version history. The lock is per resource, not global.

## Default safety limits

| Control | Default |
|---|---:|
| Maximum blob size | 64 MiB |
| Maximum versions per resource | 10,000 |
| Maximum serialized manifest | 4 MiB |
| Exclusive resource lock wait | 10 seconds |
| Workspace/resource/type/actor ID | 1–64 safe lowercase ASCII characters |
| File name | 1–255 characters; no path separators, control chars or portable invalid filename characters |
| Idempotency key | 1–128 safe ASCII characters |

## Tests

The executable test suite verifies create/read, immutable prior-version retrieval, SHA-256 path identity, idempotent retry, idempotency-key misuse, optimistic version conflict, workspace isolation, invalid path/name rejection, configurable size limits and two concurrent updates using the same expected version.

## Standards and engineering practices

- SHA-256 content addressing and integrity verification.
- Optimistic concurrency control with explicit expected-version preconditions.
- Idempotent command semantics for retryable write operations.
- Atomic same-filesystem file replacement and immutable version records.
- OWASP-style defense-in-depth for path traversal and symbolic-link/reparse-point hazards.
- .NET cancellation and asynchronous streaming to avoid unbounded buffering during writes.

## Not implemented / release blockers

- SQLite or PostgreSQL metadata repository; this version stores manifests as JSON files.
- S3-compatible object storage, remote replication or multi-host shared-volume semantics.
- Authentication, workspace/tenant authorization, ACLs and audit actor verification. Actor/workspace identifiers are validated but are not authenticated by this module.
- Encryption at rest, key management, backup, restore, retention, legal hold and secure deletion.
- Garbage collection for orphaned content-addressed blobs and historical version retention policy.
- File locking for arbitrary external editors; the resource lock only serializes this module's own writes.
- Durable API endpoints, OpenAPI contract, MCP tools, UI, autosave and recovery UI.
- Virus scanning, MIME/content signature inspection and engine-specific package safety; callers must run format adapters before interpreting stored bytes.

Do not expose this adapter as a multi-tenant production service until authentication/authorization, backup/restore, encryption/key management, metadata database, object storage and operational recovery are implemented and independently tested.