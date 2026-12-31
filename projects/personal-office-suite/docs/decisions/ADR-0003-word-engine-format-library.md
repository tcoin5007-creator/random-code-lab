# ADR-0003: Use Open XML SDK for the First DOCX Vertical Slice

- **Status:** Accepted for DOCX package authoring and editing; not accepted as the complete Word rendering engine
- **Date:** 2026-12-31

## Context

The first Word Engine capability must create and edit DOCX files, preserve unrelated package parts during narrow changes, and be independently testable in .NET 10.

## Decision

Use `DocumentFormat.OpenXml` version `3.5.1` for the first DOCX package manipulation layer. Keep the dependency inside `PersonalOfficeSuite.Word`; do not leak SDK object types into the suite's public engine contract.

## Rationale

- The SDK exposes strongly typed APIs for WordprocessingML parts and relationships.
- The official documentation models DOCX as an OPC package with multiple parts and relationships.
- The selected NuGet release targets .NET 8.0 and is compatible with later target frameworks, including this project's .NET 10 baseline.
- It enables package validation and targeted edits without writing a custom low-level OPC/WordprocessingML implementation for the first slice.

## Consequences and constraints

- The SDK is not a Microsoft Word rendering or pagination engine.
- It does not guarantee full fidelity for every feature or version.
- Package preservation must be tested feature-by-feature.
- Visual regression uses a separate deterministic renderer and explicit reference fixtures.
- License, dependency versions and transitive packages remain subject to CI dependency review.
- A later renderer or format library may be adopted only after a benchmark and migration ADR.

## References

- https://www.nuget.org/packages/DocumentFormat.OpenXml
- https://learn.microsoft.com/en-us/office/open-xml/general/how-to-search-and-replace-text-in-a-document-part
- https://learn.microsoft.com/en-us/office/open-xml/general/how-to-create-a-package
