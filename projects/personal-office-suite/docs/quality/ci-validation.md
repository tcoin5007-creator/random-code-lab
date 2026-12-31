# Personal Office Suite CI Validation

## Workflow

The project uses `.github/workflows/personal-office-suite-validation.yml`. Its path filters run the Personal Office Suite validator only when relevant project files or this dedicated workflow change.

The workflow:
1. Checks out complete Git history for path-diff validation.
2. Uses Python 3.12.
3. Verifies required project documentation exists and is non-empty.
4. Verifies feature IDs are unique and all six engine prefixes plus the shared-services prefix exist.
5. Verifies baseline Random Code Lab files still exist.
6. Compares changed paths with `origin/main` and fails if a branch changes anything outside `projects/personal-office-suite/` and this dedicated workflow file.

The workflow uses versioned GitHub Actions releases. Action updates must be reviewed for provenance, permissions, compatibility, and supply-chain risk.

## Local execution

From the repository root:

```bash
python projects/personal-office-suite/scripts/validate_project_docs.py
```

To include the same Git path-boundary check used by CI:

```bash
git fetch origin main
python projects/personal-office-suite/scripts/validate_project_docs.py --base-ref origin/main --require-git-diff
```

## Current limits

This is a Phase 0 documentation and repository-isolation check. It is not a build pipeline for the six engines and does not claim application functionality, format fidelity, accessibility conformance, or security certification. Product-specific build, unit, integration, compatibility, UI, fuzz, and security jobs must be added with the first executable implementation.


## Phase 1 shared-core checks

The initial .NET shared-core slice adds a second workflow, `.github/workflows/personal-office-suite-dotnet.yml`, which pins the .NET 10 SDK and runs API/core restore, build, engine-registry contract checks, and an HTTP smoke test. The first recorded run completed successfully: [GitHub Actions run 53000468680](https://github.com/tcoin5007-creator/random-code-lab/actions/runs/53000468680).

Passing this bootstrap suite verifies only the shared-core API scaffold and its discovery contracts. It does not verify any Office product engine or file-format compatibility.
