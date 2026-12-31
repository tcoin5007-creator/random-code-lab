# Excel Data Validation — Bounded XLSX Capability

**Status:** VERIFIED for the bounded PR #22 package-level contract by exact-head CI and executable round-trip/negative tests. The service stores SpreadsheetML validation definitions; it does not provide a worksheet UI that enforces user entry at edit time.

## Supported validation types
- List: formula/reference-backed drop-down validation.
- Whole and Decimal numeric constraints.
- Date and Time constraints.
- TextLength constraints.
- Custom formula validation.

## Operators
Between, NotBetween, Equal, NotEqual, GreaterThan, LessThan, GreaterThanOrEqual, LessThanOrEqual.

## Rule fields
- Formula1 and optional Formula2 (formula expressions are stored without an initial equals sign).
- AllowBlank.
- Stop, Warning and Information error styles.
- Error title/message and input title/message with Excel text-length bounds.
- ShowErrorMessage and ShowInputMessage flags.

## Operations
- Set or replace one validation rule for a specific range.
- List the validation rules on a worksheet.
- Remove an exact range rule.
- A1 and one rectangular A1 range are accepted; reversed endpoints are canonicalized.
- A rule may target up to 100,000 cells.
- Overlapping validation ranges are rejected instead of silently stacking conflicting rules.
- Between/NotBetween numeric/date/time/text-length validation requires Formula2; List/Custom does not accept an operator or Formula2.

## Safety and file integrity
- Validate source XLSX package before opening it, including ZIP path, duplicate entry, compression ratio, expanded size, macro content and Open XML checks.
- Mutate on a same-directory temporary copy.
- Validate modified package with OpenXmlValidator before replacing original.
- Invalid rule, overlap, oversized range or validation failure must leave source bytes unchanged.

## Known boundaries
- Does not execute or evaluate validation formulas.
- Does not currently guarantee preservation or reference rewriting for every unsupported package extension or named-range dependency.
- Does not implement UI drop-down rendering, error prompt interaction, entry-time validation, table structured references or locale-aware formula parsing.
- Does not establish complete Microsoft Excel validation semantics.

## Standards
- ECMA-376 / ISO/IEC 29500 SpreadsheetML dataValidation element.
- OPC package safety and .NET 10 / DocumentFormat.OpenXml 3.5.1.
- IEEE 29119-style positive, negative and regression tests.