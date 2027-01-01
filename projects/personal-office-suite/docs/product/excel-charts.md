# Excel Native Charts — Bounded Implementation

**Status:** IMPLEMENTED pending exact-head CI.

## Implemented chart model

The chart service creates editable native Open XML chart parts, not screenshots or raster images.

Supported chart families:
- Column charts using clustered vertical columns.
- Line charts using standard line series and circular markers.

Source contract:
- One rectangular A1 source range.
- First row contains series names.
- First column contains category labels.
- Remaining columns contain numeric literals or formula cells.
- Each data column becomes one chart series whose categories and values reference worksheet cells through SpreadsheetML chart formulas.
- Up to 16 series, 1,000 data points per series and 10,000 cells in the overall source range.
- The drawing anchor is bounded to the worksheet grid using overflow-safe coordinate arithmetic; charts are connected through Worksheet Drawing, DrawingsPart and ChartPart relationships.

Operations:
- Create chart with a stable worksheet-scoped name and a two-cell drawing anchor.
- List charts with name, worksheet, type, first series range and series count.
- Remove one chart and its chart-part relationship without deleting the source data or unrelated charts.

## Fidelity and behavior boundaries

- Chart formulas reference source cells. The engine does not calculate formulas or generate a full cached point collection; the consuming Office application may rebuild cached display data from the referenced workbook cells.
- Chart creation does not change or copy source cell values.
- Axis styling, titles, data labels, custom colors, chart templates, combo charts, secondary axes, stacked/100% charts, pie/bar/area/scatter/radar/bubble/surface/stock charts, sparklines, pivot charts and chart editing/update operations are not implemented.
- Visual rendering has not been validated against Microsoft Excel. OpenXmlValidator and package relationship/round-trip tests do not establish Microsoft Excel rendering parity.
- Chart data import, formula calculation, external data connections and refresh semantics are outside this slice.

## Integrity and acceptance

- Source workbook is validated before mutation.
- Chart parts and drawing anchors are created on a temporary copy.
- The resulting package must pass OpenXmlValidator before atomic replacement.
- Tests verify native ChartPart/DrawingsPart relationships, source formulas, column/line inventory, multiple charts, isolated removal, invalid source rejection and byte preservation after rejected operations.

## Standards

- ECMA-376 / ISO/IEC 29500 DrawingML Charts and SpreadsheetDrawing.
- OPC package relationships between Worksheet, DrawingsPart and ChartPart.
- .NET 10 / DocumentFormat.OpenXml 3.5.1.
- IEEE 29119-style positive, negative, round-trip and regression tests.
