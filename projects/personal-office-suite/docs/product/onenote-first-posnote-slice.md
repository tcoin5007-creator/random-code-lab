# OneNote Engine — first native notebook package slice

## Status

**Lifecycle:** PARTIAL. The first notebook package slice is under review in PR #27.

**Native file format:** .posnote (Personal Office Suite notebook package)  
**Implementation:** src/PersonalOfficeSuite.OneNote/OneNoteNotebookService.cs  
**Acceptance tests:** tests/PersonalOfficeSuite.OneNote.Tests/Program.cs  
**Dependencies:** .NET 10 base class library only; ZIP, JSON and SHA-256 functionality use platform libraries.

## Important compatibility boundary

This is **not** a Microsoft OneNote file-format implementation. The engine does not read/write .one or .onepkg files, does not claim Microsoft OneNote canvas or ink interoperability and does not call Microsoft Graph/OneNote APIs. The .posnote container is an independently designed ZIP/JSON package for the Personal Office Suite notebook model.

## Delivered capability

- Create a notebook with a title, sections, pages and ordered content blocks.
- Store Heading, Text and ToDo blocks with stable IDs and checked state.
- Store multiple pages inside named sections and inspect them after close/reopen.
- Add a page to an existing section.
- Update the checked state of a ToDo block without changing ordinary text blocks.
- Remove a page while retaining at least one page in the notebook.
- Attach bounded binary payloads to a page with file name, media type, length and SHA-256 integrity metadata.
- Read back an attachment and verify the payload hash and length.
- Validate package version/application ID, ZIP entry names, duplicate entries, symlink entries, decompression ratio, entry count and expanded size.
- Validate notebook, section, page, block and attachment IDs and limits.
- Rewrite mutations to a same-directory temporary package, re-open/validate the package and replace the source only after success.
- Reject overwrites by default and preserve the original package bytes on failed operations.
- Treat HTML-like strings, URLs and attachment bytes as inert content; no script, macro, URL or attachment execution is implemented.

## Package layout

The v1 native container contains:

- manifest.json — application identifier, format version, creation and update timestamps.
- notebook.json — notebook title, sections, pages, text blocks, ToDo state and attachment descriptors.
- attachments/{id}.bin — raw attachment bytes, referenced by a validated descriptor and protected by SHA-256/length checks.

Version 1 rejects unknown package entries rather than silently discarding them. A future package version must add explicit unknown-part preservation or report conversion loss before modifying externally supplied packages.

## Acceptance coverage

The executable suite covers:

1. Create and reopen a notebook with multiple sections/pages.
2. Round-trip Unicode notebook/page titles and ordered heading/text/ToDo blocks.
3. Read an attachment and compare its exact bytes.
4. Mark a ToDo item checked and verify persisted state.
5. Reject changing an ordinary text block's checkbox state.
6. Append a new page to a selected section.
7. Remove a page and preserve remaining pages.
8. Reject removal of the last page and prove the file hash is unchanged.
9. Reject an overwrite by default and prove source bytes are unchanged.
10. Reject Microsoft .onepkg extension, unknown section, unsafe IDs/names and corrupt package.
11. Reject a ZIP path-traversal entry before parsing notebook content.

## Explicitly not supported

- Microsoft OneNote .one/.onepkg import/export or binary/package compatibility.
- Free-form canvas layout, floating content containers, anchors, spatial navigation or page background.
- Ink strokes, pressure, pen/highlighter/eraser, handwriting recognition or OCR.
- Rich text formatting beyond explicit Text/Heading/ToDo blocks.
- Audio notes, screen clipping, camera capture, printing and embedded object execution.
- Internal/external link preview or URL fetching.
- Search indexing, OCR, tags/custom tag model, templates and page version history.
- Notebook sharing, permissions, collaboration, sync, offline conflict resolution or restore.
- Graph/OneNote API, OneDrive/SharePoint connectors and account authorization.
- App UI, canvas zoom/pan, keyboard navigation, accessibility and localization.

## Security and preservation boundary

The package parser applies bounds before loading JSON and attachment payloads, rejects traversal/symlink/duplicate/unknown ZIP entries, and verifies attachment byte length and SHA-256. Attachments remain inert; future rendering must sanitize HTML, block external resources by default and apply content scanning before preview. No active content is executed.

This version has a defined native package format, not an arbitrary OneNote import path. It therefore rejects unknown package entries instead of claiming to preserve them. Any future importer must build golden fixtures and preservation tests for external content before it can save.

## Next OneNote delivery gates

- Add positioned canvas containers, stable anchors, geometry and resize/move operations.
- Add rich text runs, formatting, links and safe content sanitization.
- Add page tags, custom tags, templates, page history and restore.
- Add media capture/image/audio pipelines and attachment content scanning.
- Add local full-text search, OCR provider contract and index invalidation.
- Add ink stroke model, pressure samples and optional recognition integrations.
- Add offline sync, notebook version graph, conflict resolution, sharing and ACL checks.
- Add public OneNote interoperability research and a versioned .one/.onepkg compatibility matrix before building any importer/exporter.
- Add responsive notebook UI, drag/drop, accessibility, RTL and rendering tests.
- Add migration/backup/restore and clean-machine deployment tests.

The OneNote Engine remains PARTIAL until its full feature catalog and applicable release gates have evidence.
