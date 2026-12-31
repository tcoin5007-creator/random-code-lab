# Word Engine — Rich DOCX Authoring Slice

**Status:** CI-verified on the rich Word development branch; this implementation is being transplanted onto current `main` and must pass CI again on its new head before merge.
**Runtime:** .NET 10. **File adapter:** DocumentFormat.OpenXml 3.5.1. **Primary format:** non-macro-enabled DOCX.

## Implemented and tested contract

- Structured document model with title, paragraphs, runs, document metadata and page geometry.
- Run-level bold, italic, underline, strike, superscript/subscript, font family/size, color, highlight and HTTP/HTTPS/mailto hyperlinks.
- Paragraph alignment, style ID, spacing, outline level, keep-with-next, page-break-before, bullet and numbered list metadata.
- One-level bullet and numbered list definitions; multilevel numbering, restart/continue and custom list semantics are not claimed.
- Tables with bounded rows/columns, header row formatting and optional fixed widths.
- Page size, portrait/landscape orientation and margins.
- Default header and footer text, PAGE fields and a TOC field code. TOC entries are placeholders until recalculated by a compatible office application; the engine does not build a pagination-accurate TOC itself.
- Document subject, author, keywords and description metadata.
- Append paragraph/table, insert page break, update page layout and replace default header/footer.
- Inspect package metadata including paragraphs, tables, hyperlinks, bookmarks, comments, footnotes, endnotes, images, header/footer counts and tracked revision counts.
- PNG/JPEG image insertion after signature checks; inline image only in this slice, bounded at 20 MiB with required alt text.
- Bookmarks, comments, footnotes/endnotes and external hyperlinks with URI scheme allowlist.
- Cross-run text replacement and tracked insertion/deletion, accept/reject operations covered by the controlled fixture.
- Safe mutation uses a temporary copy; package validation occurs before the source replacement.

## Bounded safety profile

- DOCX only. Macro-enabled packages and legacy DOC/RTF/ODT are not supported by this engine.
- Existing unknown parts/features are not guaranteed to survive arbitrary edits. Only explicit fixture cases may be claimed preserved.
- Image size limit: 20 MiB. Rich document blocks: 5,000. Runs per paragraph: 1,000. Table rows: 2,000; columns: 64; rich document tables: 200.
- Paragraph text and cell limits inherit the core Word limits. Header/footer content is bounded.
- Active macros and active external content are not executed.
- Hyperlink schemes are limited to HTTP, HTTPS and mailto. Script/data/file schemes are rejected.
- All edits are performed on a temporary copy and committed only after Open XML validation succeeds.

## Test coverage on CI

1. .NET library, CLI and contract project build with warnings-as-errors.
2. CLI create/read/append/read/validate end-to-end.
3. Basic DOCX create/read/append/save/reopen, title formatting, custom XML part/relationship preservation, package validation and malformed/malicious ZIP rejection.
4. Rich DOCX create and inspect: styled runs, heading, lists, hyperlinks, table, header/footer, page number, TOC field, metadata and landscape layout.
5. Mutations: image, bookmark, comment, footnote, endnote, external link, cross-run replace, track insertion/deletion, accept/reject, append paragraph/table, page break, page layout and header/footer update.
6. Negative hyperlink scheme rejection.
7. OpenXmlValidator on final advanced DOCX.
8. LibreOffice Writer PDF render smoke: page count, page geometry and non-white content are checked; this does not establish Microsoft Word visual parity.

## Explicit non-claims / backlog

- No arbitrary DOCX compatibility guarantee or complete Word parity.
- No Word GUI, rich text editor, selection, clipboard, keyboard shortcuts, undo/redo or autosave UI.
- No multilevel list editing; full section-linking/first/even/odd header/footer behavior; tables with merged/split/nested cells; column layout; page borders; page background; advanced pagination or layout engine.
- No shape/text-box/chart/SmartArt/OLE editing, embedded objects, advanced image cropping, SVG/WMF/EMF media, media transcoding or anchored floating object layout.
- No index, citation manager, bibliography database, automated TOC pagination, caption numbering/cross-reference field recalculation, protected forms or mail merge.
- Review support is limited to the tested comment/revision operations; no full reviewing UI, author identity/presence service or conflict-resolution workflow.
- No spelling/grammar engine, proofing dictionaries, accessibility audit UI, collaboration or coauthoring.
- No ODT/RTF/HTML/legacy DOC conversion, PDF import or Microsoft Word renderer parity.

## Compatibility evidence

The rich fixture passes OpenXmlValidator and LibreOffice Writer export to PDF. The CI artifact contains the generated DOCX, PDF, first-page raster image and JSON rendering report. This verifies package validity and that the fixture can be rendered by the pinned LibreOffice toolchain; it is not a differential comparison with Microsoft Word.

## Standards and references used

- ECMA-376 / ISO/IEC 29500 WordprocessingML and OPC package model.
- DocumentFormat.OpenXml SDK 3.5.1 validation and part/relationship model.
- GitHub Actions .NET 10 build, executable tests, LibreOffice Writer/Poppler render smoke.