# Excel Advanced Native Tables — Bounded Implementation

**Status:** IMPLEMENTED pending exact-head CI. This slice extends the PR #22 native SpreadsheetML table contract; it is not full Microsoft Excel ListObject compatibility.

## Implemented operations

- Create, inventory and remove native tables through TableDefinitionPart, Worksheet TableParts and OPC relationships.
- Rename a table by updating both Name and DisplayName.
- Resize the final data row while preserving the header row and existing column set.
- Update one of the supported built-in TableStyleLight, TableStyleMedium or TableStyleDark identifiers and the first/last-column and row/column-stripe flags.
- Rename one table column and its corresponding worksheet header cell.
- Inspect table Name, DisplayName, worksheet, range, columns, column IDs, totals metadata and style flags.

## Safety and integrity rules

- Table names remain unique across tables and workbook/worksheet defined names.
- Rename is rejected when workbook formulas or defined names contain structured references to the old table name.
- Column rename is rejected when formulas or defined names contain a reference to the old structured column token.
- Resize may only change the final data row. The header row and number/identity of columns cannot be changed by this API.
- Resize rejects totals-row tables, merged-cell overlap, overlap with another table or a worksheet-level AutoFilter, and ranges exceeding the 100,000-cell bound.
- Table/column mutation uses a same-directory temporary copy, preflight validation and OpenXmlValidator before replacing the original file. Rejected operations preserve source bytes.

## Current limits

- Totals-row creation/update, calculated columns, structured-reference rewriting, formula autofill, custom filters/sorts, table expansion based on data entry, query connections and Power Query are not implemented.
- Table resize changes the table reference and its AutoFilter range; it does not invent or fill new cell values.
- The table style setter accepts built-in style names only. Custom table styles, theme authoring and visual rendering fidelity are not implemented.
- Rename is deliberately conservative: structured references are detected and block rename; this is not a full formula/reference graph for every Excel extension.

## Acceptance evidence required

- Rename updates Name and DisplayName and rejects collisions.
- Rename is blocked when a structured table reference exists; failed rename leaves original bytes unchanged.
- Column rename updates TableColumn and the worksheet header, rejects duplicate names and protected structured references.
- Resize grows and shrinks the final data row, keeps AutoFilter synchronized and rejects column/header changes, totals rows and overlap.
- Style flags round-trip through table inventory.
- OpenXmlValidator passes after successful operations and rejected operations preserve source hashes.

## Standards

- ECMA-376 / ISO/IEC 29500 SpreadsheetML Table, TableColumn, AutoFilter, TableStyleInfo and OPC relationships.
- .NET 10 / DocumentFormat.OpenXml 3.5.1.
- IEEE 29119-style positive, negative, round-trip and regression tests.
