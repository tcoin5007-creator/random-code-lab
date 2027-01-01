# Excel AutoFilter — Bounded Implementation

**Status:** IMPLEMENTED pending exact-head CI.

## Implemented contract

The AutoFilter service stores native SpreadsheetML filter metadata for:

- Worksheet-level AutoFilter ranges.
- Native table AutoFilter ranges.
- Exact-value filters on one or more zero-based columns.
- Include-blanks flag for a value filter.
- Inventory of filter range, column indexes, allowed values and blank behavior.
- Clear one column's criterion or clear all filter metadata while retaining the table or worksheet data.
- Clearing the final column criterion retains the configured AutoFilter range with an empty filter definition; the explicit clear-all operations remove that definition.

The API distinguishes a worksheet AutoFilter from a table's own AutoFilter relationship. A worksheet AutoFilter range is rejected if it overlaps a native table; table-level filter methods target the table's filter metadata.

## Limits and semantics

- Value filters are exact string-value criteria only.
- Up to 1,000 values per column; each value is bounded to 255 characters.
- AutoFilter ranges are one rectangular A1 range, must include a header and at least one data row, and are limited to 100,000 cells.
- Filter columns use zero-based indexes relative to the left edge of the configured range.
- The service writes and reads filter criteria. It does **not** evaluate the criteria, hide/unhide worksheet rows, recalculate formulas, or claim the same interactive behavior as Excel's filtering UI.
- Custom filters, numeric/date comparison filters, dynamic date filters, top-10, color/icon filters, search trees, sort-state authoring and filter UI are not implemented.
- Table AutoFilter remains native table metadata; the filter service does not convert it into a worksheet-level AutoFilter.

## Package integrity

Every mutation validates the source XLSX, operates on a same-directory temporary copy, runs OpenXmlValidator, and only then replaces the original package. Failed requests preserve the original file bytes.

## Standards

- ECMA-376 / ISO/IEC 29500 SpreadsheetML AutoFilter, FilterColumn, Filters and Filter.
- OPC relationship and worksheet child-element ordering rules.
- .NET 10 / DocumentFormat.OpenXml 3.5.1.
- IEEE 29119-style round-trip, negative, overlap and atomic-failure tests.
