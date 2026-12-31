# File-Format Compatibility and Preservation Policy

## Principle

Format support is a matrix, not a single checkbox. For every format, the project must separately assess:
- open/read;
- edit in the native object model;
- save/write;
- round-trip preservation;
- rendering fidelity;
- feature-specific semantics;
- encryption/signature handling;
- active content and macro handling;
- cross-version interoperability.

A file that opens is not necessarily compatible. A file that saves is not necessarily round-trip safe.

## Initial format families

| Engine | Primary format family | Additional compatibility targets |
|---|---|---|
| Word | DOCX / OOXML | DOC, DOTX/DOTM, ODT, RTF, TXT, HTML, PDF |
| Excel | XLSX / OOXML | XLS, XLSM/XLTM, XLTX, ODS, CSV/TSV, PDF |
| PowerPoint | PPTX / OOXML | PPT, PPTM/POTX/POTM, ODP, PDF, images/video |
| Outlook | MIME-based messages and calendar/contact formats | EML, MSG, ICS, vCard, PST import/export investigation |
| OneNote | OneNote notebook/package formats | PDF, HTML, image and attachment export |
| Access | ACCDB / MDB database formats | SQL, CSV, ODBC and schema/data migration |

This table is a research target list. It does not declare that every listed format is currently implemented or supported.

## OOXML package preservation

For OOXML packages:
- Treat the package as a ZIP-based graph of parts and relationships, not as a single XML document.
- Preserve unknown parts and relationships when editing unrelated content.
- Preserve content types, namespace declarations and markup compatibility information.
- Preserve embedded media, charts, custom XML, metadata and extension parts where feasible.
- Do not strip signatures, encryption, macro projects, external data connections or unknown parts silently.
- Report any unsupported or lossy conversion before save/export.
- Use round-trip fixtures with both semantic and visual assertions.

The Open XML SDK and the ECMA-376 / ISO/IEC 29500 specifications are primary references for package-level processing. They do not remove the need for comparison against the intended reference application.

## Macro and active-content policy

- Never execute imported VBA, scripts, external links, OLE objects or formula-triggered side effects during default open/preview.
- Preserve macro-enabled package parts only when safe and legally permitted; do not claim macro execution compatibility unless a dedicated sandboxed runtime and test profile exist.
- Require explicit user consent and least-privilege permissions for any future active-content execution.
- Imported file parsers must enforce archive-expansion limits, file-size caps, path safety, type validation and timeouts.

## Compatibility reporting

Each test report must declare:
- format and file extension;
- product/reference version and platform;
- file origin or synthetic fixture ID;
- operations performed;
- features exercised;
- expected result and actual result;
- semantic/visual differences;
- preserved, changed, missing and unknown package parts;
- pass/fail/partial status and known limitations.
