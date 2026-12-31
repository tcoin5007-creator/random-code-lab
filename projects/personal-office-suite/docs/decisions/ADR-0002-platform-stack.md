# ADR-0002: Provisional Platform Stack

- **Status:** Accepted for foundation prototypes; subject to benchmark and licensing gates
- **Date:** 2026-12-31

## Context

The project needs cross-platform UI delivery, reliable package/file processing, self-hosted services, plugin isolation, automation and long-term maintenance. The first technical choices must reduce lifecycle risk without pretending that one library supplies complete Office compatibility.

## Decision

| Layer | Provisional direction | Rationale / gate |
|---|---|---|
| Web UI | React + TypeScript | Rich application UI, typing and web deployment |
| Service/API runtime | ASP.NET Core on .NET 10 LTS | Cross-platform server runtime with a current LTS support track |
| OOXML package processing | Open XML SDK plus controlled package-preservation adapters | Public standard and schema-aware processing; not a full Office renderer |
| Metadata database | PostgreSQL server; SQLite for local/offline profile | Durable self-hosted relational store plus local-first storage |
| File blobs | Local durable storage first; S3-compatible object storage adapter | Pluggable self-hosted storage |
| Jobs | Durable database-backed job/outbox model initially | Avoid adding a distributed queue before throughput requires it |
| UI delivery | Web-first PWA | One deployable client for local and VPS profiles |
| Plugin execution | Separate process/container with host-mediated permissions | Avoid arbitrary in-process plugin execution |
| Automation | REST/OpenAPI + MCP host + durable scheduler | Supports user workflows and agent integration |
| Packaging | Docker Compose for self-hosted deployment | Reproducible installation and upgrades |

## Why .NET 10 LTS

The official .NET support policy, updated on December 8, 2026, lists .NET 10 as an active Long Term Support release through November 14, 2028. .NET 11 is also active but is Standard Term Support. This project prioritizes the LTS servicing window for the initial server baseline.

Reference: https://dotnet.microsoft.com/en-us/platform/support/policy

## Explicitly not decided yet

- Desktop wrapper technology (Tauri, Electron, or native shell). Decide after a user-workflow and OS integration spike.
- Excel formula engine source. Compare candidate libraries against the feature catalog, function coverage, dynamic arrays, locale/date behavior, licensing and test fidelity before selection.
- Word/PowerPoint rendering engine. Evaluate layout fidelity, font metrics, embedded objects and licensing.
- Real-time collaboration protocol. Do not select CRDT/OT until the editing model and conflict scenarios are tested.
- Legacy binary Office converters. Select only after legal/licensing review and a documented fidelity benchmark.
- Microsoft Graph permission scopes and connector rollout. These are opt-in integrations and are not required for local operation.

## Consequences

The initial build is a modular web application with .NET services. The most complex engines remain independent and can use specialized internal modules if a benchmark justifies them.

Before locking any package/version:
1. Review current support status.
2. Review license and transitive dependency tree.
3. Run a prototype against representative synthetic fixtures.
4. Record performance and correctness results.
5. Add an ADR update with a go/no-go decision.
