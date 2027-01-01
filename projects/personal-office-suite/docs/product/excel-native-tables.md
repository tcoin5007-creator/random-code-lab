# Excel Native Tables — Bounded Capability

**Status:** VERIFIED for the bounded PR #22 package-level contract by exact-head CI and executable round-trip/negative tests. This does not establish complete Microsoft Excel table behavior.

## Supported operations
- Create a native Excel Table (ListObject) on one existing worksheet using a single rectangular A1 range.
- Set the native table name/display name, table reference, table-column definitions, table style and AutoFilter package relationship.
- Read table inventory by worksheet, name, range, columns and built-in style.
- Remove one table by name from its worksheet while retaining the underlying cell contents.

## Constraints
- A table must span at least one header row and one data row.
- Maximum 64 columns and 100,000 total cells for this implementation slice.
- Table name is 1–255 ASCII identifier characters, starts with a letter/underscore, contains no spaces, cannot look like an A1 or R1C1 reference and must be unique workbook-wide. Names that collide case-insensitively with an existing table or workbook/worksheet defined name are rejected.
- Built-in table styles are restricted to TableStyleLight1–21, TableStyleMedium1–28 and TableStyleDark1–11.
- Header formula cells are rejected. Empty headers are filled with deterministic ColumnN labels; duplicate headers are suffixed (`_2`, `_3`, …) to satisfy table-column uniqueness.
- A new table must not overlap a merged cell range or an existing table on the same worksheet.
- Native table ranges are stored through TableDefinitionPart relationships and Worksheet TableParts; they are not merely cell formatting.

## Data integrity
- Source package validation is run before parsing.
- Operations execute on a same-directory temporary copy.
- OpenXmlValidator runs before atomic replacement.
- Removing a table removes table metadata and its relationship; cell values remain untouched.

## Not yet supported
- Totals-row creation/update, calculated columns, structured formula rewriting/autofill, custom filter criteria, sort state, query connections and Power Query.
- Column rename is supported only when no structured formulas or defined names refer to the old column token; it does not rewrite those formulas.
- Resize currently changes only the final data row and rejects totals-row tables; it does not add cell data or change table width/header columns.
- See `excel-advanced-tables.md` for the extended operation contract and `excel-filters.md` for bounded AutoFilter criteria.
- Pivot tables and pivot caches.
- Complete parity with Microsoft Excel table behavior.

## Standards
- ECMA-376 / ISO/IEC 29500 SpreadsheetML table, tableColumn, autoFilter, tableStyleInfo and OPC relationship definitions.
- .NET 10 / DocumentFormat.OpenXml 3.5.1.
- IEEE 29119-style round-trip, negative and package validation tests.