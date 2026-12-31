# Word Engine — First DOCX Capability

- **Engine:** Word
- **Feature IDs:** WRD-001, WRD-002, WRD-003, WRD-015
- **Implementation branch:** `pos/word-engine`
- **Delivery status:** executable first slice; full Word feature groups remain incomplete

## User-visible contract

The first independently usable capability supports:

1. Create a new `.docx` WordprocessingML document from a typed title/paragraph model.
2. Write title and paragraph runs with explicit font family, font size, bold and italic formatting.
3. Write a Letter-sized page section with one-inch margins.
4. Open an existing DOCX package and extract paragraph text in document order.
5. Append one paragraph without recreating the whole package.
6. Save through a same-directory temporary file and replace the original only after the edit succeeds.
7. Preserve unrelated package parts and relationships not intentionally modified by the engine.
8. Validate newly generated packages with the Open XML SDK validator.

## Explicit boundary

This is a controlled DOCX vertical slice, not a full Microsoft Word implementation.

The current public API does not yet implement tables, headers/footers, section editing, page numbers, images in the document body, charts, fields, citations, footnotes, endnotes, cross-references, tracked changes, comments, mail merge, advanced layout, fonts embedding, macros, protection, co-authoring, or legacy DOC/RTF/ODT conversion.

Existing documents containing unsupported features may be opened for paragraph extraction or a narrowly scoped paragraph append, but preservation is not a blanket guarantee for every feature or package type. Each advanced feature needs a preservation fixture and reference-application test before it is marked compatible.

## File safety profile

- Input extension: `.docx` only; macro-enabled and legacy formats are not accepted by this first capability.
- Maximum compressed input size: 32 MiB.
- Maximum expanded package size: 128 MiB.
- Maximum ZIP entries: 4,096.
- Maximum XML characters per part: 8,000,000.
- Maximum paragraph count on new documents: 5,000.
- Maximum paragraph characters: 100,000.
- Maximum total authored text characters: 1,000,000.
- ZIP paths are checked for absolute and parent-traversal segments.
- Excessive compression ratios are rejected.
- Imported macros and active external content are not executed.
- A failed append leaves the original file unchanged because edits are performed on a temporary copy before replacement.

These are initial defensive limits. They must be revised only with documented threat-model and performance evidence.

## Public API

```csharp
var word = new WordDocumentService();

word.Create(
    "example.docx",
    new WordDocumentDefinition(
        "Example document",
        [
            new WordParagraph("First paragraph."),
            new WordParagraph("Important text.", Bold: true)
        ]));

var paragraphs = word.ReadParagraphs("example.docx");
word.AppendParagraph("example.docx", new WordParagraph("A new paragraph."));
var errors = word.ValidatePackage("example.docx");
```

## Acceptance criteria

- Newly created DOCX opens as a WordprocessingML document.
- Read-after-create returns exactly the authored paragraphs.
- Title formatting is encoded as expected in WordprocessingML.
- Appending a paragraph survives close/reopen.
- An unrelated custom XML part and its payload survive the paragraph append.
- The Open XML SDK validator reports no errors for the generated baseline fixture.
- Existing destination is not overwritten by default.
- Invalid ZIP/DOCX input is rejected without changing original bytes.
- Unsupported extension and control characters are rejected.
- Visual output matches the independent DOCX fixture within the documented bounded raster threshold and four-pixel content-geometry tolerance using the pinned CI rendering toolchain.

## Status transition

Only the controlled create/read/append/save slice may be marked `IMPLEMENTED` after the tests pass. It must not mark all of WRD-001, WRD-002, WRD-003, or WRD-015 as complete. The broader feature groups remain partially implemented or unassessed as appropriate.

## Package and version profile

- Target runtime: .NET 10.
- Open XML package adapter: `DocumentFormat.OpenXml` 3.5.1.
- Primary output type: Transitional DOCX package created by the SDK.
- Visual profile: LibreOffice Writer in the Ubuntu 26.04 CI job, rendered to PDF and rasterized at 110 DPI.
- Compatibility target for this initial release: valid DOCX package with the explicitly tested text, run formatting, section geometry, paragraph append and custom XML preservation cases.

The engine uses Open XML parts rather than text-wide XML string replacement. The SDK's package/part model is required because DOCX content is distributed across parts connected by relationships. See ADR-0003 and the Microsoft Open XML package documentation for the design basis.

## Versioning policy

A public API change to `WordDocumentDefinition`, `WordParagraph`, `WordDocumentService`, file-size limits, or save semantics must be reflected in the engine contract version and test matrix. A package update requires a full package-preservation and visual regression run; do not update the SDK version solely to silence a warning.
