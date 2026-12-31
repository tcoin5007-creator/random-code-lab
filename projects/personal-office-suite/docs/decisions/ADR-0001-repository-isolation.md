# ADR-0001: Isolate Personal Office Suite in the Existing Repository

- **Status:** Accepted
- **Date:** 2026-12-31
- **Decision owners:** Project owner and implementation team

## Context

The selected GitHub destination is the existing repository `tcoin5007-creator/random-code-lab`. Inspection found that it already contains a working Random Code Lab project on `main` and five existing feature branches. The repository is public.

Using the repository root for a second product would create avoidable risks: unrelated files could be overwritten, existing CI could be broken, and the two projects could become coupled.

## Decision

1. Keep the existing Random Code Lab files, branches and behavior unchanged.
2. Place all Personal Office Suite code and documentation under `projects/personal-office-suite/`.
3. Use project branches prefixed with `pos/`.
4. Put any project-specific GitHub Actions workflow in a uniquely named root-level workflow file, with path filters limited to this project.
5. Do not add secrets, credentials, private captures, or private user data to this public repository.
6. Keep `main` unchanged until a reviewed pull request is approved.

## Consequences

- Both projects share one Git repository but have separate directories, branches, release notes and CI workflows.
- Repository-wide tooling may be shared only when it does not change the behavior or dependency surface of Random Code Lab.
- A future move to a dedicated private repository remains possible, but is not required for the initial foundation.
- Public visibility is an explicit operational risk and must be considered before adding proprietary source or internal research artifacts.

## Verification

Before each commit and pull request, inspect the changed paths and confirm that no existing Random Code Lab source or tests were altered.
