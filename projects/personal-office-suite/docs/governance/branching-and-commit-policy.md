# Branching and Commit Policy

## Branch map

The project uses an isolated branch family. Existing repository branches remain untouched.

```text
main
└── pos/foundation
    └── pos/research
        └── pos/architecture
            └── pos/quality
                └── pos/shared-core
                    ├── pos/word-engine
                    ├── pos/excel-engine
                    ├── pos/powerpoint-engine
                    ├── pos/outlook-engine
                    ├── pos/onenote-engine
                    └── pos/access-engine
```

Git branch names do not enforce a permanent parent-child relationship. The tree above describes the intended integration lineage: each later branch starts from the latest reviewed project integration point. Parallel engine branches must be rebased or merged through pull requests against the agreed integration branch, not by copying files manually.

## Branch classes

| Prefix | Purpose | Examples |
|---|---|---|
| `pos/` | Project foundation and integration branches | `pos/foundation`, `pos/architecture` |
| `feat/` | Not used for this project; use `pos/<engine>` for engine branches | `pos/word-engine` |
| `fix/` | Isolated defect correction | `pos/fix-word-pagination-123` |
| `test/` | Test-only work | `pos/test-xlsx-roundtrip` |
| `release/` | Release candidate preparation | `pos/release-0.1.0` |

## Commit requirements

- One logical concern per commit.
- Commit messages follow Conventional Commits and name the affected domain.
- Do not combine unrelated product engines in a single feature commit.
- Include test and documentation changes with the behavior they verify.
- Record compatibility-affecting changes and migrations.
- Never commit generated credentials, local environment files, build artifacts, or licensed Office binaries.

## Pull-request requirements

Every pull request must include:
1. Scope and affected feature IDs.
2. Architecture contracts and ADR links.
3. Evidence or specification references.
4. Tests executed and results.
5. Format compatibility impact.
6. Security and privacy impact.
7. Known gaps and rollback strategy.

## Protection policy

The target state for `main` is: pull-request-only changes, required CI checks, no force pushes, and at least one independent review. Repository protection settings must be configured in GitHub and verified; documentation alone does not enforce them.
