# Plugin Package Contract — Version 1

**Implementation status:** package builder, verifier, signer, local store and administrative CLI are implemented. The plugin package workflow has passed on the source code head, including full keygen/pack/inspect/install/list/uninstall E2E. The current-main transplant must pass the same workflows before merge. Installed packages are deliberately disabled; this is not yet a plugin execution runtime.

## 1. Archive layout

A `.posplug` package is a ZIP archive with these root entries:

```text
manifest.json
signature.json
payload/
  <entrypoint and plugin-owned files>
```

Directory entries are optional. The manifest and signature descriptor must appear exactly once at the archive root. All payload files are package-relative and must be under `payload/` for the entrypoint.

## 2. Manifest v1

The JSON schema is strict: camelCase names, case-sensitive matching, unknown fields rejected, maximum nesting depth 16.

| Field | Contract |
|---|---|
| manifestVersion | Integer; exactly 1 |
| pluginId | Lowercase ID matching `^[a-z0-9][a-z0-9.-]{2,127}$` |
| name | Required, 1–128 characters |
| version | Semantic version `major.minor.patch`, optional prerelease/build metadata |
| publisher | Required, 1–128 characters |
| minimumHostApiVersion / maximumHostApiVersion | Stable semantic versions; host API must fall inside inclusive bounds |
| runtimeType | `wasm`, `dotnet-process`, or `static-assets`; declaration only, no execution in this release |
| entrypoint | Relative file path under `payload/`; must exist in package |
| capabilities | Up to 32 unique allowlisted capability IDs |
| permissions | Up to 64 unique, explicitly declared host permission requests |
| dependencies | Up to 64 plugin ID/version requirements; exact version or `*`, already installed before install |

Permission names in v1 are `filesystem.read`, `filesystem.write`, `network.connect`, `clipboard.read`, `clipboard.write`, `notifications.send`, `engine.word.read`, `engine.word.write`, `engine.excel.read`, and `engine.excel.write`. Unknown permissions are rejected. The installer records requests but does not grant them or provide a brokered API in v1.

Network permission scopes must be exact hostnames (no URL path, scheme, credentials or custom port). Filesystem scopes must be relative, bounded and contain no traversal, absolute path or backslash.

## 3. Package signature

`signature.json` has these fields:

```json
{
  "keyId": "release-key-2026-01",
  "algorithm": "RSA-PSS-SHA256",
  "signatureBase64": "<base64 detached RSA-PSS signature>"
}
```

The signed message is a SHA-256 digest over canonical uncompressed package contents. Non-signature entries are sorted by full package path using ordinal comparison. Each entry contributes: 4-byte big-endian UTF-8 path length, UTF-8 path bytes, 8-byte big-endian uncompressed content length, then the uncompressed bytes. `signature.json` is excluded. The signature is RSA-PSS with SHA-256 and trusted RSA public keys must be 2,048–8,192 bits.

Private signing keys belong only to the offline package build/release environment. The host receives public SubjectPublicKeyInfo PEM trust anchors via an administrator-managed trust-store JSON file. No private key may be stored in the application plugin directory, source repository or plugin package.

## 4. Package safety limits

| Control | Limit / rule |
|---|---|
| Compressed package | 64 MiB maximum |
| Expanded archive | 256 MiB maximum |
| Entry count | 2–2,048 entries |
| Individual entry | 64 MiB maximum |
| Compression ratio | Reject above 200:1 for entries over 4 KiB |
| Manifest | 128 KiB maximum |
| Signature descriptor | 16 KiB maximum |
| Paths | Reject absolute paths, drive prefixes, backslashes, `.`/`..`, empty path segments, controls and duplicate paths (case-insensitive) |
| Links | Reject Unix symbolic-link entries |
| Trust | Signature required; unknown key or invalid signature rejected |

Package verification completes before extraction. Installation snapshots the input package into the private store, verifies that exact snapshot, extracts into a unique staging directory, writes installation metadata and promotes the directory with a same-filesystem atomic rename. A failed or cancelled installation removes staging data and never activates the plugin.

## 5. Package build and administrative CLI

A developer package source folder uses this structure:

```text
plugin-source/
├── manifest.json
└── payload/
    └── <entrypoint and assets>
```

The package builder rejects symbolic links/reparse points, unknown top-level files, duplicate paths, unsafe names, oversized files and missing entrypoints. It creates a ZIP archive with normalized relative paths, signs the canonical package digest and verifies the result against the supplied trust store and host API version before atomically promoting the output package.

CLI commands:

- `pos-plugin keygen <private.pem> <public.pem> <trust.json> --key-id <id>` creates a local RSA-3072 key pair and trust-store file; the private key is owner-only on Unix. Keep private keys offline and out of Git.
- `pos-plugin pack <plugin-directory> <output.posplug> --private-key <private.pem> --key-id <id> --trust-store <trust.json> --host-api-version <version>` builds and verifies a signed package.
- `pos-plugin inspect <package.posplug> --trust-store <trust.json> --host-api-version <version>` verifies it without installing.
- `pos-plugin install <package.posplug> --store <directory> --trust-store <trust.json> --host-api-version <version>` installs it disabled.
- `pos-plugin list --store <directory>` lists installed package records.
- `pos-plugin uninstall <plugin-id> <version> --store <directory>` removes the isolated package folder.

The CLI emits JSON for successful operations and uses stable exit codes: 0 success, 2 usage, 3 package/security failure, 4 IO/crypto/unexpected command failure, 130 cancellation. Installed packages remain disabled, and no command activates or executes plugin payloads.

## 5. Store lifecycle implemented in v1

- Inspect a package and return manifest, digest, signer ID and payload list.
- Verify trusted RSA-PSS signature and package integrity.
- Validate manifest, host API compatibility, capability/permission vocabulary and dependencies.
- Install into `<plugin-store>/<pluginId>/<version>/`.
- List installed packages.
- Uninstall one isolated package version.
- Every package is recorded as `InstalledDisabled`.

Uninstall removes only the isolated package directory. It does not delete user documents, host data, user-created content, schedules or external subscriptions.

## 6. Explicit security and functionality limits

- No plugin code is executed, loaded into the host process or activated in a worker.
- `wasm` and `dotnet-process` are manifest runtime declarations only. No WASM runtime, process supervisor, container sandbox or IPC protocol is included yet.
- Permission requests are validated and recorded but not granted; no permission broker, consent UI or runtime capability enforcement exists yet.
- No remote plugin repository, catalog signature, automatic update, dependency download, key rotation/revocation workflow or rollback UI exists yet.
- Dependency versions are exact or `*`; the resolver only checks that a required plugin is already installed. It does not download or upgrade dependencies.
- There is no desktop UI or API endpoint for plugin administration in this slice. The package manager is a .NET library intended for an administrative CLI/API wrapper.
- Installation does not imply trust for execution. A subsequent runtime PR must implement sandboxing, resource limits, capability checks, health checks, audit and kill-switch controls before any activation command is enabled.

## 7. Acceptance tests

- Valid signed package inspection, trusted key lookup and digest reporting.
- Successful install with payload/manifest retained and disabled state.
- Installed inventory and uninstall behavior.
- Reject tampered payload, unknown signer, invalid permission, incompatible host API and missing dependency.
- Reject traversal path and unsafe archive metadata before extraction.
- Verify cancellation does not leave an installed package.
- Build and tests execute on the exact pull-request head with nullable/warnings-as-errors enabled.

## 8. Standards and references

- RFC 8017 — RSA Cryptography Specifications (RSA-PSS signature scheme).
- SHA-256 from the .NET cryptographic API for canonical content digests.
- Semantic Versioning 2.0.0 for plugin and host API version strings.
- ZIP/OPC threat-model controls: path traversal, duplicate names, symlinks, decompression limits and atomic staging.
- OWASP Secure Software Development and least-privilege/capability-security principles.