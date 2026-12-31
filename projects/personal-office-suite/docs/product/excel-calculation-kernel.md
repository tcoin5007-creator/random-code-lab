# Excel Formula Calculation Kernel — First Functional Subset

**Implementation status:** bounded parser/function subset merged in PR #11; direct-argument versus cell/range coercion correction and regression tests are under review in PR #21. The subset's internal tests pass; broader reference-application conformance remains open.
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

## Aggregate argument provenance and coercion — verified subset

The evaluator now preserves whether a function argument came from a direct scalar expression, one cell reference, or a rectangular range. This provenance is required because Excel does not treat values passed directly to a function the same way it treats text/logical values stored in referenced cells.

| Function | Direct scalar argument | Cell/range reference | Current tested behavior |
|---|---|---|---|
| SUM | Numeric text is parsed; TRUE/FALSE become 1/0; nonnumeric direct text returns #VALUE! | Only numeric cells are summed; text/logical/blank cells are ignored | Verified for numeric text, Boolean, text and blank fixtures |
| AVERAGE | Direct numeric text and logical values are not included; nonnumeric text returns #VALUE! | Only numeric cells contribute; referenced text/logical/blank values are ignored | Verified for scalar and range fixtures |
| MIN/MAX | Numeric text and logical values are coerced to numbers; invalid direct text returns #VALUE! | Only numeric cells contribute; referenced text/logical/blank values are ignored | MIN verified; MAX follows the same shared implementation |
| COUNT | Numbers, numeric text and direct logical values are counted; invalid text and errors are not counted | Only numeric cells are counted; text/logical/blank/error values are ignored | Verified for scalar, single-cell, and range fixtures |
| COUNTA | Every nonblank value is counted | Every nonblank referenced value is counted, including errors and text | Existing typed-value behavior retained |
| COUNTBLANK | A direct scalar is rejected; the function requires one reference argument | Blank cells are counted; nonblank values and error cells are not counted | Verified for range, error-containing range and invalid scalar input |

The direct-argument/range rules above are based on the Microsoft function references and examples linked below. They are implemented as a deliberately bounded profile; they do not cover every coercion rule for arrays, dates, dynamic arrays, error types or locale-specific values.

**Primary reference material:**
- [Microsoft: SUM examples, including direct arguments versus cell references](https://support.microsoft.com/en-us/excel/use-the-sum-function-to-sum-numbers-in-a-range)
- [Microsoft: AVERAGE argument and range handling](https://support.microsoft.com/en-us/excel/functions/average-function)
- [Microsoft: MIN argument and range handling](https://support.microsoft.com/en-us/excel/functions/min-function)
- [Microsoft: COUNT argument and range handling](https://support.microsoft.com/en-us/excel/functions/count-function)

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
- Direct-scalar versus single-cell-reference versus range coercion for SUM, AVERAGE, MIN, MAX and COUNT.
- COUNTBLANK range argument validation and blank counting when error values are present.
- Workbook dependency ordering and cached-value persistence.
- Circular dependency detection.
- Error literal tokenization.
- Parser nesting, range expansion and dependency recursion bounds.
- Leading equals sign handling at the workbook API boundary.
- OpenXmlValidator and close/reopen round-trip.

## Required next calculation milestones

1. Differential corpus against a named Microsoft Excel release and LibreOffice release for every supported function and operator.
2. Complete coercion model beyond the currently tested aggregate subset: unary/binary operators, logical functions, lookup functions, array values, errors and date/time types.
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