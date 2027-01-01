#!/usr/bin/env python3
"""Validate the Personal Office Suite documentation boundary and catalog."""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path

PROJECT_ROOT = Path("projects/personal-office-suite")
REQUIRED_FILES = (
    "README.md",
    "AGENTS.md",
    "docs/decisions/ADR-0001-repository-isolation.md",
    "docs/decisions/ADR-0002-platform-stack.md",
    "docs/governance/branching-and-commit-policy.md",
    "docs/quality/definition-of-done.md",
    "docs/product/feature-catalog.md",
    "docs/product/format-compatibility-policy.md",
    "docs/research/rea-methodology.md",
    "docs/research/source-register.md",
    "docs/architecture/reference-architecture.md",
    "docs/architecture/engine-module-contracts.md",
    "docs/architecture/plugin-runtime-and-self-hosting.md",
)
ALLOWED_CHANGE_PREFIXES = (
    "projects/personal-office-suite/",
)
ALLOWED_CHANGE_FILES = {
    ".github/workflows/personal-office-suite-validation.yml",
    ".github/workflows/personal-office-suite-dotnet.yml",
    ".github/workflows/personal-office-suite-word.yml",
    ".github/workflows/personal-office-suite-excel.yml",
    ".github/workflows/personal-office-suite-plugins.yml",
    ".github/workflows/personal-office-suite-storage.yml",
    ".github/workflows/personal-office-suite-powerpoint.yml",
    ".github/workflows/personal-office-suite-outlook.yml",
    ".github/workflows/personal-office-suite-access.yml",
    ".github/workflows/personal-office-suite-onenote.yml",
}
FEATURE_ID_PATTERN = re.compile(r"^\|\s*((?:SHR|WRD|XLS|PPT|OUT|ONE|ACC)-\d{3})\s*\|", re.MULTILINE)


def fail(message: str) -> None:
    print(f"ERROR: {message}", file=sys.stderr)
    raise SystemExit(1)


def validate_required_files() -> None:
    missing: list[str] = []
    empty: list[str] = []
    for relative in REQUIRED_FILES:
        path = PROJECT_ROOT / relative
        if not path.is_file():
            missing.append(str(path))
        elif path.stat().st_size == 0:
            empty.append(str(path))
    if missing:
        fail("Required project files are missing: " + ", ".join(missing))
    if empty:
        fail("Required project files are empty: " + ", ".join(empty))
    print(f"PASS: {len(REQUIRED_FILES)} required project files exist and are non-empty.")


def validate_catalog() -> None:
    catalog_path = PROJECT_ROOT / "docs/product/feature-catalog.md"
    catalog = catalog_path.read_text(encoding="utf-8")
    # Later status tables may reference an existing feature ID more than once.
    # Only the canonical inventory section defines IDs; references are not redefinitions.
    inventory = catalog.split("## Verified implementation snapshot", maxsplit=1)[0]
    feature_ids = FEATURE_ID_PATTERN.findall(inventory)
    if not feature_ids:
        fail("No feature IDs were found in the feature catalog.")
    duplicates = sorted({item for item in feature_ids if feature_ids.count(item) > 1})
    if duplicates:
        fail("Duplicate feature IDs: " + ", ".join(duplicates))
    required_prefixes = {"SHR", "WRD", "XLS", "PPT", "OUT", "ONE", "ACC"}
    found_prefixes = {item.split("-", 1)[0] for item in feature_ids}
    missing_prefixes = sorted(required_prefixes - found_prefixes)
    if missing_prefixes:
        fail("Catalog is missing engine prefixes: " + ", ".join(missing_prefixes))
    print(f"PASS: {len(feature_ids)} unique feature IDs across all required engines.")


def validate_parent_project_files() -> None:
    # These files belong to the pre-existing Random Code Lab product.
    for relative in ("README.md", "random_number_generator.py"):
        if not Path(relative).is_file():
            fail(f"Parent project baseline file is missing: {relative}")
    print("PASS: Parent Random Code Lab baseline files are present.")


def validate_changed_paths(base_ref: str | None, required: bool) -> None:
    if not base_ref:
        return
    check = subprocess.run(
        ["git", "rev-parse", "--verify", base_ref],
        text=True,
        capture_output=True,
        check=False,
    )
    if check.returncode != 0:
        if required:
            fail(f"Git base ref is unavailable: {base_ref}")
        print(f"SKIP: Git path-boundary check; base ref not found: {base_ref}")
        return

    diff = subprocess.run(
        ["git", "diff", "--name-only", f"{base_ref}...HEAD"],
        text=True,
        capture_output=True,
        check=False,
    )
    if diff.returncode != 0:
        fail(f"Unable to inspect changed paths: {diff.stderr.strip()}")

    changed = [line.strip() for line in diff.stdout.splitlines() if line.strip()]
    violations = [
        path for path in changed
        if path not in ALLOWED_CHANGE_FILES
        and not any(path.startswith(prefix) for prefix in ALLOWED_CHANGE_PREFIXES)
    ]
    if violations:
        fail("Changes outside the Personal Office Suite boundary: " + ", ".join(violations))
    print(f"PASS: all {len(changed)} changed paths stay within the approved project boundary.")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-ref", default=None, help="Git ref used for changed-path validation.")
    parser.add_argument("--require-git-diff", action="store_true", help="Fail if --base-ref is unavailable.")
    args = parser.parse_args()

    validate_required_files()
    validate_catalog()
    validate_parent_project_files()
    validate_changed_paths(args.base_ref, args.require_git_diff)
    print("Personal Office Suite repository validation passed.")


if __name__ == "__main__":
    main()
