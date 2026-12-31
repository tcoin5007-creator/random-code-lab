# Word Engine Research Record

- **Investigation date:** 2026-12-31
- **Scope:** first text-only DOCX authoring and safe paragraph-append slice
- **Feature catalog:** WRD-001, WRD-002, WRD-003, WRD-015
- **REA status:** skill/source reviewed; no Microsoft Office binary or live target analyzed

## Evidence sources

1. Microsoft Open XML documentation describes WordprocessingML packages as OPC packages containing multiple parts connected through relationships and demonstrates opening a WordprocessingDocument for editing. The package's relationship graph determines the document type.
2. The NuGet Gallery lists `DocumentFormat.OpenXml` version 3.5.1 and identifies it as the core SDK for working with Word, Excel and PowerPoint files; it targets .NET 8.0 and is compatible with later frameworks.
3. The REA repository's current primary skill states that REA is intended for claims requiring shipped artifact, package, decompilation or runtime evidence; ordinary analysis of an available source repository should use normal repository tools. It also states that installing the skill does not register the REA MCP server or install analysis providers.

## Engineering conclusions

- A part-and-relationship-aware DOCX library is more appropriate than treating a document as a single XML string.
- The initial implementation uses the Open XML SDK package version recorded in the project file.
- Narrow paragraph edits should operate on the existing package instead of rebuilding all parts from a lossy document model.
- The initial API does not expose raw XML editing, unrestricted file paths through a network API, macros, or external content execution.
- Visual rendering is handled by a separate renderer; package SDK validation is not a layout engine.

## REA evidence boundary

No authorized Microsoft Word binary, installed target application, browser session, or REA MCP/CLI instance was present in this development environment. No binary, runtime, process-memory or live network evidence was collected. No claim about undocumented Microsoft Word behavior is made.

REA will be used for a specific question only after the exact Office target/build and authorized artifact/runtime are made available and an appropriate REA provider is installed and registered. The target will be analyzed within the agreed scope; findings will be linked to Evidence IDs and the limits of the search.

## Unresolved research questions

- Word-specific preservation behavior for revisions, comments, signatures, custom XML, content controls, fields, charts, SmartArt and OLE parts.
- Word desktop vs Word web rendering differences.
- Pagination differences across Microsoft Word and LibreOffice.
- Font fallback and international typography, including RTL, CJK and complex scripts.
- Existing document behavior when appending content across section boundaries.
- Macro-enabled and legacy binary document import/export.
