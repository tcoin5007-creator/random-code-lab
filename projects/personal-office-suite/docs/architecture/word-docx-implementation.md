# Word DOCX Implementation Design

## 1. Component boundaries

- `PersonalOfficeSuite.Word` is an independently consumable class library.
- It references the shared engine contract package and the versioned Open XML SDK package.
- The first public service is `WordDocumentService`.
- The input model is `WordDocumentDefinition` plus `WordParagraph`.
- The Word Engine does not depend on the web UI, database, mailbox connectors or plugin host.

## 2. Operation flows

### Create

```text
Validate typed input
  -> Normalize .docx destination
  -> Refuse overwrite unless explicitly requested
  -> Create same-directory temporary package
  -> Write main document part and section properties
  -> Close package
  -> Check ZIP/OPC structure and resource limits
  -> Run OpenXmlValidator
  -> Move temporary package into destination
```

### Read

```text
Validate path, file size and package ZIP entries
  -> Open read-only with XML character limit
  -> Resolve main document part and body
  -> Enumerate paragraph descendants in document order
  -> Concatenate text nodes per paragraph
  -> Return immutable string list
```

### Append

```text
Validate source package and paragraph input
  -> Copy source to a same-directory temporary package
  -> Open temporary package editable with bounded XML reader settings
  -> Insert new paragraph before final section properties
  -> Save and close
  -> Re-check package boundaries and required DOCX parts
  -> Atomic same-filesystem replacement
```

## 3. Package preservation

A DOCX is an Open Packaging Conventions package consisting of parts and relationships. A Word document is identified through package relationships to its main document part; it is not simply a flat XML file.

The engine edits the main document part in-place through the SDK rather than rebuilding every package part from a simplified model. This reduces the chance of deleting unrelated embedded objects or document metadata during a narrow text append.

The first preservation test adds a separate custom XML part to the main document relationship graph, appends a paragraph, then checks the custom part payload hash after reopening.

This single preservation test is not a universal guarantee. Images, charts, comments, revisions, custom XML, SmartArt, OLE, digital signatures and external links need their own fixtures and relationship-preservation checks. Digital signatures in particular may become invalid after any package mutation; the current engine does not claim signature preservation.

## 4. Parser and resource boundaries

Before opening through the SDK, the service checks:
- compressed input byte size;
- ZIP entry count;
- expanded aggregate bytes;
- per-entry compression ratio;
- absolute and parent traversal path segments;
- presence of `[Content_Types].xml` and `word/document.xml`.

The Open XML SDK is configured with a maximum XML character count per part. These checks reduce common resource-exhaustion and archive-path risks but are not a complete malware scanner. Untrusted documents must still be processed in a constrained worker/container in production.

## 5. Persistence semantics

The current library uses filesystem paths and same-directory temporary copies. It does not yet integrate with the suite's immutable version store. Production API integration must:
- read from an immutable source blob;
- write a new output version;
- compare expected resource version / ETag;
- store the new blob and metadata transactionally (or through an outbox workflow);
- retain the original version for rollback;
- never expose arbitrary server filesystem paths to an API caller.

## 6. Rendering is separate

The Open XML SDK manipulates package structure and strongly typed markup. It does not itself reproduce the full Word pagination and rendering engine. The first visual regression uses LibreOffice Writer as a controlled renderer. It validates this known fixture only and must not be represented as Microsoft Word rendering equivalence.

## 7. Future extension points

- semantic document model and style inheritance;
- table and numbering model;
- section and header/footer editor;
- image/media relationship manager;
- field and reference engine;
- review/comment model;
- layout/rendering adapter;
- tracked changes and compare/merge;
- file-format adapters for ODT, RTF, HTML, PDF and legacy DOC;
- versioned document command/event contract.
