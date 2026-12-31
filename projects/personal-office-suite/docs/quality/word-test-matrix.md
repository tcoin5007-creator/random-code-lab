# Word Engine Test Matrix — First DOCX Slice

## Required tests

| ID | Test | Expected result |
|---|---|---|
| WTEST-001 | Create minimal DOCX | File is a valid WordprocessingML package |
| WTEST-002 | Read-after-create | Title and paragraph text match exactly |
| WTEST-003 | Title formatting | Bold and 16pt run properties exist |
| WTEST-004 | Append paragraph | New paragraph is inserted before final section properties |
| WTEST-005 | Close/reopen after append | All original and appended text remains |
| WTEST-006 | Custom XML preservation | Existing custom XML relationship and payload hash are unchanged |
| WTEST-007 | SDK validation | Baseline generated DOCX has zero validator errors |
| WTEST-008 | Overwrite protection | Existing destination remains byte-identical unless overwrite is requested |
| WTEST-009 | Invalid package | Non-ZIP input is rejected without byte changes |
| WTEST-010 | Unsupported extension | DOC/other formats are rejected by this DOCX-only API |
| WTEST-011 | Invalid text | Control characters are rejected |
| WTEST-012 | Visual reference render | LibreOffice output has exactly one page |
| WTEST-013 | Visual page geometry | Rendered dimensions equal independent reference dimensions |
| WTEST-014 | Raster comparison | MAE <= 0.90 and changed-pixel ratio <= 0.70%, with text-content bounding-box edge delta <= 4 px |
| WTEST-015 | ZIP path traversal | Parent-directory and absolute package entry paths are rejected without modifying source bytes | 
| WTEST-016 | ZIP compression bomb guard | Excessive per-entry compression ratio and expanded-size limit are rejected |
| WTEST-017 | Duplicate package parts | Duplicate ZIP entry names are rejected before parsing |
| WTEST-018 | DOCM renamed as DOCX | Macro-enabled main-part content type is rejected even when the file extension is .docx |
| WTEST-019 | OPC main-part resolution | Main document is resolved through the package officeDocument relationship, not a hard-coded part name |

## Visual regression method

The visual oracle is authored independently with python-docx, not by the Word Engine itself. Since different valid OOXML producers can produce slightly different glyph-edge antialiasing, raster tolerances are bounded while the foreground-content bounding box is checked separately. It contains:
- the same three text paragraphs;
- Letter page size;
- one-inch page margins;
- Liberation Sans;
- 16pt bold title;
- 11pt body text;
- 1.15 line spacing and 8pt paragraph spacing.

Both DOCX files are rendered with LibreOffice Writer in isolated profiles. PDF metadata is inspected with `pdfinfo`; page one is rasterized at 110 DPI using Poppler `pdftoppm`. Pillow compares RGB pixels and calculates mean absolute error and the fraction of pixels whose grayscale difference exceeds 12.

Current thresholds are calibrated against the observed one-page sample: MAE <= 0.90, changed-pixel ratio <= 0.70%, and content-bounding-box edge movement <= 4 pixels. The observed first sample had a small antialiasing-only difference with matching page dimensions and near-identical content geometry. If the renderer or font stack changes, do not raise thresholds automatically. Review the rendered reference/actual/difference images, record the toolchain version, and update the visual baseline only through a reviewed change.

## Environment record

The CI job installs LibreOffice Writer, Poppler utilities and Liberation fonts on Ubuntu 26.04. The Python image comparison dependencies are pinned in `requirements-visual.txt`.

The report artifact includes:
- independent reference DOCX;
- actual DOCX output;
- reference rendered page;
- actual rendered page;
- JSON comparison metrics.

## Limits

The visual suite currently covers one controlled one-page document. It does not prove pagination fidelity for long documents, tables, mixed scripts, embedded media, section breaks, footnotes, or arbitrary user documents. Separate golden fixtures are required as features are implemented.
