# Excel Formula Calculation Kernel — First Functional Subset

**Implementation status:** code and executable tests added in the Excel calculation development branch; exact-head CI and reference-application conformance still gate promotion.
**Runtime:** .NET 10. **Package model:** SpreadsheetML via DocumentFormat.OpenXml 3.5.1.

## Design boundary

This is a deterministic calculation kernel for a documented subset of spreadsheet formulas. It is not an implementation of the complete Excel calculation engine. Unsupported functions return #NAME?; unsupported syntax is rejected through ExcelFormulaException; malformed values produce explicit spreadsheet errors. No unsupported formula is silently treated as successful.

## Grammar in this slice

- Optional leading equals sign.
- Numeric literals with decimal/scientific notation.
- Text literals with doubled quote escaping.
- Boolean literals TRUE and FALSE.
- Cell references A1 through XFD1048576, including absolute `$A$1` marker normalization.
- Rectangular A1 ranges `A1:B10` within the current worksheet.
- Parentheses, unary plus/minus and postfix percent.
- Operators: exponentiation, multiplication/division, addition/subtraction, text concatenation, comparisons.
- Function calls with comma-separated arguments.
- Known error literals including #NULL!, #DIV/0!, #VALUE!, #REF!, #NAME?, #NUM!, #N/A and newer error tokens.

Cross-sheet and external references, defined names, structured references, union/intersection operators, array constants, dynamic arrays/spills and locale-specific argument delimiters are not implemented in this slice.

## Function subset

| Category | Functions |
|---|---|
| Aggregation | SUM, AVERAGE, MIN, MAX, COUNT, COUNTA, COUNTBLANK |
| Logical | IF, IFERROR, IFNA, AND, OR, NOT |
| Math | ABS, SQRT, INT, ROUND, ROUNDUP, ROUNDDOWN, MOD, POWER |
| Text | LEN, LEFT, RIGHT, MID, UPPER, LOWER, TRIM, CONCAT, CONCATENATE |
| Information | ISNUMBER, ISTEXT, ISBLANK, ISLOGICAL |

Function recognition does not imply full Excel coercion compatibility. Argument behavior, range-vs-scalar coercion, errors, date handling and locale semantics remain differential-test obligations.

## Calculation and dependency semantics

- The parser creates an expression tree and extracts explicit cell dependencies.
- Workbook calculation evaluates formula cells recursively, resolving precedent formula cells before dependent cells.
- A visiting-state marker detects circular dependencies; circular cells return #VALUE! and are listed in CircularReferences.
- Parser depth and dependency-chain depth are bounded. Rectangular range enumeration is limited to 100,000 cells.
- IF and IFERROR/IFNA evaluate the selected/fallback branch lazily; other functions in this subset are eager.
- Formula results are written back as cached `<v>` values while preserving the `<f>` formula element.
- Recalculation mutates a same-directory temporary copy, validates the resulting package, then replaces the original.

## Value/error model

Values are explicitly typed as Blank, Number, Text, Boolean or Error. Numbers must be finite and serialize with invariant culture. The current kernel returns standard errors including #DIV/0!, #VALUE!, #REF!, #NAME?, #NUM! and #N/A. The current circular-reference diagnostic maps to #VALUE! and records the cells separately in calculation diagnostics.

## Resource limits

- Maximum formula expression length: 8,192 characters.
- Maximum parser/evaluation nesting depth: 128.
- Maximum expanded range: 100,000 cells.
- Maximum recursive dependency depth: 128.
- The package adapter continues to enforce the 32 MiB workbook size bound.

## Current test suite

- Arithmetic precedence and right-associative exponentiation.
- Unary sign vs exponentiation precedence.
- Comparisons, IF branch selection and IFERROR fallback.
- Range aggregation and dependency extraction.
- Workbook dependency ordering and cached-value persistence.
- Circular dependency detection.
- Error literal tokenization.
- Parser nesting, range expansion and dependency recursion bounds.
- Leading equals sign handling at the workbook API boundary.
- OpenXmlValidator and close/reopen round-trip.

## Required next calculation milestones

1. Differential corpus against a named Microsoft Excel release and LibreOffice release for every supported function and operator.
2. Full Excel coercion model: blank/text/Boolean/error/date behavior for direct arguments vs range elements.
3. Date systems 1900/1904, serial-60 compatibility, time fractions, date/time functions and locale/time-zone boundaries.
4. Named ranges and workbook/sheet scopes.
5. Sheet-qualified references and external-link policy.
6. More function families (lookup/reference, statistical, information, financial, engineering, dynamic arrays) with function-by-function evidence.
7. Incremental invalidation and dependency DAG cycle algorithms beyond recursive evaluation.
8. Calculation modes, volatile functions, iterative calculation and circular reference policy.
9. Structured references, tables and array/spill semantics.
10. Performance benchmarks on large dependency graphs and 100k+ cells, cancellation and memory profiles.

## Compatibility statement

This kernel is a limited, independently written expression evaluator and cached-value writer. It must not be described as Excel formula parity, even for functions with familiar names, until the differential conformance corpus passes for a versioned compatibility profile.