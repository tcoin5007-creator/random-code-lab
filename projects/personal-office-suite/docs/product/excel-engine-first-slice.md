# Excel Engine — XLSX Package Slice

## Scope and implementation boundary

This first slice is a file-format package adapter, not a spreadsheet application and not a calculation engine. It uses the Open XML SDK 3.5.1 and .NET 10.

### Supported operations
- Create a new .xlsx workbook containing one worksheet.
- Write and read inline text, finite numeric values, and Boolean values.
- Store formula expressions in worksheet cells without evaluating them.
- Validate worksheet names and A1 cell references against Excel's grid bounds.
- Validate the package using OpenXmlValidator.
- Apply cell edits to a same-directory temporary copy and replace the original only after validation succeeds.
- Reject oversized workbooks and invalid input values.

### Current hard limits
- Input workbook maximum: 32 MiB.
- Worksheet count: 1–128.
- Grid bounds: 1,048,576 rows × 16,384 columns (A–XFD).
- Worksheet name: 1–31 characters, Excel-invalid characters rejected.
- Cell text: 32,767 characters.
- Formula text: 8,192 characters.

### Formula semantics — important
A formula string is persisted as an OOXML f element. This code does not parse, calculate, cache, or recalculate it. A workbook consumer such as Excel or LibreOffice may calculate it on open, but the engine itself makes no result claim. The next calculation milestone requires:
1. A versioned formula grammar and AST.
2. A dependency graph with cycle detection and incremental invalidation.
3. Explicit coercion rules for blank/text/number/Boolean/error/date values.
4. A versioned function registry and per-function conformance fixtures.
5. Excel 1900/1904 date-system support and locale-independent serialization.
6. Deterministic floating-point and error propagation semantics.
7. Dynamic arrays/spill behavior and structured references only after core semantics stabilize.
8. Differential tests against a declared reference spreadsheet application/version using synthetic workbooks.

### Not yet supported
Shared strings, styles, number formats, merged cells, comments, hyperlinks, tables, autofilters, conditional formatting, data validation, named ranges, charts, pivot tables, external data connections, Power Query/Data Model, protection, macros, VBA, Office Scripts, external links, CSV/TSV/ODS/XLS legacy formats, printing, UI, collaboration and arbitrary workbook preservation.

## Acceptance criteria for this slice
- Create/open/save/reopen a minimal workbook.
- Literal cell values round-trip with invariant numeric serialization.
- Formula text round-trips without being misrepresented as calculated output.
- Invalid worksheet names, invalid A1 references and out-of-grid coordinates are rejected.
- Failed edits do not replace the original workbook.
- OpenXmlValidator reports no package errors.
- Build and executable tests pass on the exact pull-request head.

## Standards and technical references
- ECMA-376 / ISO/IEC 29500 — Office Open XML spreadsheet package and SpreadsheetML.
- Open Packaging Conventions (OPC) — package parts and relationships.
- .NET 10 SDK and DocumentFormat.OpenXml 3.5.1.
- GitHub Actions CI for reproducible build and test execution.

## Compatibility statement
This slice is a controlled XLSX authoring/inspection capability only. It is not compatible with arbitrary Excel workbooks by implication, and it does not establish Microsoft Excel rendering or calculation parity. Unsupported package parts and features require explicit fixtures before preservation is claimed.