# Excel Workbook Structure and Cell Formatting — Slice 2

**Status:** VERIFIED for the bounded PR #22 package-level contract by exact-head CI and executable round-trip/negative tests. The scope remains deliberately bounded to worksheet lifecycle and reusable cell styles; it is not a complete Excel workbook editor.

## 1. Worksheet lifecycle contract

The service supports adding, renaming, moving, listing, hiding, unhiding, very-hiding and deleting worksheets in an existing non-macro-enabled XLSX package.

| Operation | Contract | Safety rule |
|---|---|---|
| Add | Creates a new empty worksheet at a specified zero-based tab position | Maximum 128 worksheets; names are case-insensitively unique; sheet IDs monotonically increase; worksheet-scoped defined-name indexes at/after the insertion point are incremented |
| Rename | Changes a sheet name while retaining its relationship ID and worksheet part | Rejected when formulas or defined names reference the existing name; no silent reference rewriting |
| Move | Reorders the workbook sheet collection | Updates ActiveTab and worksheet-scoped defined-name indexes so view and scope ownership follow the moved sheet |
| Visibility | Visible, Hidden, VeryHidden | At least one visible worksheet must remain; the active tab remains unchanged when another sheet is hidden; invalid/hidden active-tab indexes are repaired |
| Delete | Removes the sheet entry and worksheet part | Rejected for final/final-visible sheet, formula/defined-name references, local defined names owned by the target sheet, or worksheet-owned package/external relationships; later LocalSheetId values are decremented |
| List | Returns name, sheet ID, position, state and dimension | Resolves each relationship and rejects invalid relationship IDs |

Rename and delete are conservative because changing sheet names can affect formulas, defined names, charts, pivot caches, tables, validation rules, conditional formatting, print areas, external links and unsupported extension parts. The current guard scans formula and defined-name text and blocks deletion of a sheet that owns related parts or locally scoped defined names. For Add/Move/Delete it updates the defined-name LocalSheetId indexes so names remain attached to the same worksheet after tab-order changes; deleting the owner of a local name is rejected rather than orphaning or silently re-scoping it. This is still not a complete reference graph: chart/pivot/extension/structured references and other unsupported reference classes are not rewritten. A later reference-graph module must broaden this before general workbook compatibility can be claimed.

## 2. Atomic package mutation

Every structural operation works on a same-directory temporary copy. The source file is replaced only when mutation completes and OpenXmlValidator reports no errors. Invalid names, positions, unsupported references and failed validations leave the original package bytes unchanged.

## 3. Cell style model

The style service defines reusable workbook style records for:

- Font family, point size, bold, italic, underline and ARGB font color.
- Solid ARGB cell fill.
- Uniform thin/medium/dashed/dotted/double borders.
- Horizontal and vertical alignment and wrap text.
- Custom number format strings, assigned custom numFmtId values from the OOXML custom range.
- Style deduplication by canonical Open XML representation so repeated definitions reuse existing font/fill/border/cell-format records.

Style application accepts a single A1 cell or one rectangular A1 range and is bounded to 100,000 cells per operation. Cell references must fall within A1:XFD1048576. Custom format code is bounded to 256 characters. Font names are bounded to 128 characters; font size must be finite and between 1 and 409 points; colors must be six-digit RGB or eight-digit ARGB.

## 4. Package data preservation

Styles are added through the workbook Stylesheet part. Existing cell values and formulas are not overwritten by formatting. Existing style records are retained and reused where their XML matches. Existing unrelated workbook parts are left intact because the service mutates the package in a temporary copy rather than recreating the workbook.

The first style slice does not yet implement themes, differential/conditional formatting, named styles, rich text per run, row/column style inheritance, table styles, data bars, icon sets, color scales, style editor UI or all built-in/custom Excel number-format semantics.

## 5. Acceptance test matrix

- Add at beginning/end and list stable worksheet positions and IDs.
- Reject duplicate names case-insensitively and invalid names.
- Rename and move worksheets; reopen and verify tab order.
- Hide/VeryHide/unhide; preserve the active tab when hiding a different sheet and repair an invalid/hidden active tab.
- Reject hiding the final visible sheet.
- Add/move/delete sheets with locally scoped defined names; verify LocalSheetId follows the owner and deletion of a scoped-name owner is rejected atomically.
- Block rename/delete when another formula refers to the worksheet.
- Delete an unreferenced non-final worksheet and reopen.
- Reject deleting the last worksheet.
- Verify every failed operation leaves source file SHA-256 unchanged.
- Apply fonts, color, fill, border, alignment, wrapping and custom number formats.
- Apply styles to bounded ranges and verify style deduplication.
- Reject invalid color, font size, format code and oversized ranges.
- Run OpenXmlValidator after every mutation and round-trip reopen.

## 6. Standards

- ECMA-376 / ISO/IEC 29500 SpreadsheetML and OPC package model.
- .NET 10 and DocumentFormat.OpenXml 3.5.1.
- IEEE 29119-style positive, negative and regression acceptance cases.
- ISO/IEC 25010 maintainability, reliability and security requirements.

## 7. Source package preflight

Before any structural/style operation opens the workbook for mutation or inspection, the engine runs the shared XLSX package validator. This enforces compressed/expanded ZIP limits, path/duplicate-entry/compression-ratio rules, macro-content rejection and Open XML validation before the package is parsed. The modified temporary copy is validated again before atomic replacement.
