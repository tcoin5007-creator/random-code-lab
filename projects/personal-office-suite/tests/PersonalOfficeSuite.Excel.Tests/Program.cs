using System.IO.Compression;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using PersonalOfficeSuite.Excel;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectExcelException(Action action, string message)
{
    try { action(); }
    catch (ExcelWorkbookException) { return; }
    throw new InvalidOperationException(message);
}

static void ExpectFormulaException(Action action, string message)
{
    try { action(); }
    catch (ExcelFormulaException) { return; }
    throw new InvalidOperationException(message);
}

var root = Path.Combine(Path.GetTempPath(), "pos-excel-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var path = Path.Combine(root, "roundtrip.xlsx");
    var service = new ExcelWorkbookService();
    service.Create(path, "Data");
    service.SetText(path, "Data", "A1", "Revenue");
    service.SetNumber(path, "Data", "B1", 1250.5);
    service.SetBoolean(path, "Data", "C1", true);
    service.SetFormula(path, "Data", "D1", "B1*2");
    var cells = service.ReadCells(path, "Data");
    Require(cells.Count == 4, "Four cells must round-trip.");
    Require(cells.Single(cell => cell.Reference == "A1").Value == "Revenue", "Inline text must round-trip.");
    Require(cells.Single(cell => cell.Reference == "B1").Value == "1250.5", "Numeric values must use invariant serialization.");
    Require(cells.Single(cell => cell.Reference == "C1").Value == "1", "Boolean values must round-trip.");
    Require(cells.Single(cell => cell.Reference == "D1").Formula == "B1*2", "Formula text must be stored and round-trip.");
    Require(service.Validate(path).Count == 0, "Workbook must pass OpenXmlValidator.");

    var sharedStringPath = Path.Combine(root, "shared-strings.xlsx");
    service.Create(sharedStringPath, "Imported");
    using (var document = SpreadsheetDocument.Open(sharedStringPath, true))
    {
        var workbookPart = document.WorkbookPart
            ?? throw new InvalidOperationException("Workbook part is missing from the shared-string fixture.");
        var sharedPart = workbookPart.AddNewPart<SharedStringTablePart>();
        var sharedStringTable = new SharedStringTable(
            new SharedStringItem(new Text("Shared text")),
            new SharedStringItem(
                new Run(new Text("Rich ")),
                new Run(new Text("text"))));
        sharedPart.SharedStringTable = sharedStringTable;
        sharedStringTable.Save();

        var workbook = workbookPart.Workbook
            ?? throw new InvalidOperationException("Workbook XML is missing from the shared-string fixture.");
        var sheet = workbook.Sheets?.Elements<Sheet>().Single()
            ?? throw new InvalidOperationException("The shared-string fixture worksheet is missing.");
        var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!);
        var sheetData = worksheetPart.Worksheet!.GetFirstChild<SheetData>()!;
        var row = new Row { RowIndex = 1U };
        row.Append(
            new Cell
            {
                CellReference = "A1",
                DataType = CellValues.SharedString,
                CellValue = new CellValue("0")
            },
            new Cell
            {
                CellReference = "A2",
                DataType = CellValues.SharedString,
                CellValue = new CellValue("1")
            },
            new Cell
            {
                CellReference = "A3",
                DataType = CellValues.SharedString,
                CellValue = new CellValue("99")
            },
            new Cell
            {
                CellReference = "A4",
                DataType = CellValues.SharedString,
                CellValue = new CellValue("not-an-index")
            },
            new Cell
            {
                CellReference = "A5",
                DataType = CellValues.Date,
                CellValue = new CellValue("2026-12-31T00:00:00Z")
            },
            new Cell
            {
                CellReference = "B1",
                CellFormula = new CellFormula("A1&\"!\"")
            });
        sheetData.Append(row);
        worksheetPart.Worksheet.Save();
    }

    var importedCells = service.ReadCells(sharedStringPath, "Imported");
    Require(
        importedCells.Single(cell => cell.Reference == "A1").Value == "Shared text",
        "Shared-string cells must resolve to their actual text rather than exposing the table index.");
    Require(
        importedCells.Single(cell => cell.Reference == "A2").Value == "Rich text",
        "Rich shared-string runs must be concatenated in order when read.");
    Require(
        importedCells.Single(cell => cell.Reference == "A3").Value == "#REF!",
        "A shared-string index outside the string table must be reported as #REF!.");
    Require(
        importedCells.Single(cell => cell.Reference == "A4").Value == "#VALUE!",
        "A malformed shared-string index must be reported as #VALUE!.");
    Require(
        importedCells.Single(cell => cell.Reference == "A5").Value == "2026-12-31T00:00:00Z",
        "ISO 8601 SpreadsheetML date cells must be preserved as text until date serial semantics are implemented.");
    var sharedRecalculation = service.RecalculateWorksheet(sharedStringPath, "Imported");
    Require(sharedRecalculation.FormulaCount == 1, "The shared-string fixture should contain one formula.");
    var afterSharedRecalculation = service.ReadCells(sharedStringPath, "Imported");
    Require(
        afterSharedRecalculation.Single(cell => cell.Reference == "B1").Value == "Shared text!",
        "Formula evaluation and cached-result reading must work when the precedent is a shared string.");

    service.SetFormula(path, "Data", "D2", "=B1*3");
    var summary = service.RecalculateWorksheet(path, "Data");
    Require(summary.FormulaCount == 2, "Both workbook formulas should be calculated.");
    var recalculatedCells = service.ReadCells(path, "Data");
    Require(
        recalculatedCells.Single(cell => cell.Reference == "D1").Value == "2501",
        "Formula cached value must be recalculated and persisted into the XLSX package.");
    Require(
        recalculatedCells.Single(cell => cell.Reference == "D2").Value == "3751.5",
        "The optional leading equals sign must be accepted and the formula result persisted.");

    var engine = new ExcelFormulaEngine();
    Require(
        engine.Calculate("=1+2*3", _ => ExcelValue.Blank).Number == 7,
        "Multiplication must have precedence over addition.");
    Require(
        engine.Calculate("=-2^2", _ => ExcelValue.Blank).Number == -4,
        "Exponentiation must bind more tightly than a leading unary sign.");
    Require(
        engine.Calculate("=2^3^2", _ => ExcelValue.Blank).Number == 512,
        "Exponentiation must be right-associative.");
    Require(
        engine.Calculate("=IF(1<2,\"yes\",\"no\")", _ => ExcelValue.Blank).Text == "yes",
        "IF must evaluate the selected branch and return the expected text.");
    Require(
        engine.Calculate("=SUM(A1:A2)", reference => reference == "A1"
            ? ExcelValue.FromNumber(2)
            : ExcelValue.FromNumber(3)).Number == 5,
        "SUM must aggregate a referenced cell range.");

    var coercionFixture = new Dictionary<string, ExcelValue>(StringComparer.OrdinalIgnoreCase)
    {
        ["A1"] = ExcelValue.FromText("5"),
        ["A2"] = ExcelValue.FromBoolean(true),
        ["A3"] = ExcelValue.FromNumber(3),
        ["A4"] = ExcelValue.Blank,
        ["A5"] = ExcelValue.FromText("not numeric"),
        ["A6"] = ExcelValue.Error("#N/A")
    };
    ExcelValue ResolveCoercionCell(string reference) =>
        coercionFixture.TryGetValue(reference, out var value) ? value : ExcelValue.Blank;

    Require(
        engine.Calculate("=SUM(\"5\",15,TRUE)", ResolveCoercionCell).Number == 21,
        "SUM must coerce numeric text and logical values supplied as direct scalar arguments.");
    Require(
        engine.Calculate("=SUM(A1:A4)", ResolveCoercionCell).Number == 3,
        "SUM must ignore text and logical values stored in a referenced range.");
    Require(
        engine.Calculate("=SUM(A1,A2,2)", ResolveCoercionCell).Number == 2,
        "SUM must ignore text and logical values supplied through individual cell references.");
    Require(
        engine.Calculate("=AVERAGE(\"5\",15,TRUE)", ResolveCoercionCell).Number == 15,
        "AVERAGE must not count direct text representations of numbers or direct logical values.");
    Require(
        engine.Calculate("=AVERAGE(A1:A4)", ResolveCoercionCell).Number == 3,
        "AVERAGE must ignore text, logical values and blanks in a referenced range.");
    Require(
        engine.Calculate("=MIN(\"5\",15,TRUE)", ResolveCoercionCell).Number == 1,
        "MIN must coerce numeric text and logical values supplied directly as arguments.");
    Require(
        engine.Calculate("=MIN(A1:A4)", ResolveCoercionCell).Number == 3,
        "MIN must ignore text and logical values supplied through a referenced range.");
    Require(
        engine.Calculate("=COUNT(\"5\",15,TRUE)", ResolveCoercionCell).Number == 3,
        "COUNT must count numeric text and logical values supplied directly as arguments.");
    Require(
        engine.Calculate("=COUNT(A1:A4)", ResolveCoercionCell).Number == 1,
        "COUNT must count only numeric cells in a referenced range.");
    Require(
        engine.Calculate("=COUNT(A1,A2,A3)", ResolveCoercionCell).Number == 1,
        "COUNT must ignore text and logical values supplied by individual cell references.");
    Require(
        engine.Calculate("=COUNT(A1:A6)", ResolveCoercionCell).Number == 1,
        "COUNT must ignore text, logical values and error values inside a referenced range.");
    Require(
        engine.Calculate("=COUNTA(A1:A6)", ResolveCoercionCell).Number == 5,
        "COUNTA must count every nonblank referenced value, including error values.");
    Require(
        engine.Calculate("=COUNTBLANK(A1:A4)", ResolveCoercionCell).Number == 1,
        "COUNTBLANK must count blank cells within a cell/range reference.");
    Require(
        engine.Calculate("=COUNTBLANK(A1:A6)", ResolveCoercionCell).Number == 1,
        "COUNTBLANK must count blanks and ignore error values in a referenced range.");
    Require(
        engine.Calculate("=COUNTBLANK(\"x\")", ResolveCoercionCell).ErrorCode == "#VALUE!",
        "COUNTBLANK must reject a direct scalar argument instead of treating it as a reference.");
    Require(
        engine.Calculate("=SUM(\"not numeric\")", ResolveCoercionCell).ErrorCode == "#VALUE!",
        "SUM must return #VALUE! for direct text that cannot be coerced to a number.");
    Require(
        engine.Calculate("=AVERAGE(\"not numeric\",2)", ResolveCoercionCell).ErrorCode == "#VALUE!",
        "AVERAGE must return #VALUE! when a direct text argument is not numeric.");
    Require(
        engine.Calculate("=MIN(\"not numeric\",2)", ResolveCoercionCell).ErrorCode == "#VALUE!",
        "MIN must return #VALUE! when a direct text argument cannot be coerced.");
    Require(
        engine.GetDependencies("=A1+B2").SetEquals(["A1", "B2"]),
        "Formula dependency extraction must return referenced cells.");

    var workbookCalculation = engine.CalculateWorkbook(
        new Dictionary<string, ExcelValue>
        {
            ["A1"] = ExcelValue.FromNumber(4),
            ["A2"] = ExcelValue.FromNumber(6)
        },
        new Dictionary<string, string>
        {
            ["B1"] = "=SUM(A1:A2)*2",
            ["B2"] = "=IF(B1>10,\"OK\",\"NO\")",
            ["C1"] = "=C2+1",
            ["C2"] = "=C1+1"
        });
    Require(workbookCalculation.Values["B1"].Number == 20, "Workbook recalculation must resolve formula dependencies.");
    Require(workbookCalculation.Values["B2"].Text == "OK", "Dependent IF formula must see the calculated precedent.");
    Require(
        workbookCalculation.CircularReferences.Contains("C1")
            && workbookCalculation.CircularReferences.Contains("C2"),
        "Circular references must be detected and reported.");
    Require(
        engine.Calculate("=IF(TRUE,5,1/0)", _ => ExcelValue.Blank).Number == 5,
        "IF must not evaluate the unused branch.");
    Require(
        engine.Calculate("=IFERROR(1/0,42)", _ => ExcelValue.Blank).Number == 42,
        "IFERROR must return the fallback when the first expression is an error.");
    Require(
        engine.Calculate("=#DIV/0!", _ => ExcelValue.Blank).ErrorCode == "#DIV/0!",
        "Spreadsheet error literals must be tokenized as a single error value.");
    Require(
        engine.Calculate("=MOD(-3,2)", _ => ExcelValue.Blank).Number == 1,
        "MOD must return a remainder with the divisor's sign.");
    Require(
        engine.Calculate("=MOD(3,-2)", _ => ExcelValue.Blank).Number == -1,
        "MOD must preserve a negative divisor's sign.");
    Require(
        engine.Calculate("=MOD(2,0)", _ => ExcelValue.Blank).ErrorCode == "#DIV/0!",
        "MOD with a zero divisor must return #DIV/0!.");
    Require(
        engine.Calculate("=ROUND(2.5,0)", _ => ExcelValue.Blank).Number == 3,
        "ROUND must use midpoint-away-from-zero semantics.");
    Require(
        engine.Calculate("=ROUND(-2.5,0)", _ => ExcelValue.Blank).Number == -3,
        "ROUND must handle negative midpoint values consistently.");

    var deepFormula = "=" + new string('(', 140) + "1" + new string(')', 140);
    ExpectFormulaException(
        () => engine.Calculate(deepFormula, _ => ExcelValue.Blank),
        "Excessive parser nesting must be rejected before stack exhaustion.");
    ExpectFormulaException(
        () => engine.GetDependencies("=SUM(A1:A100001)"),
        "Range dependency expansion must honor its bounded cell-count limit.");

    var maximumArgumentFormula = "=SUM(" + string.Join(",", Enumerable.Repeat("1", 255)) + ")";
    Require(
        engine.Calculate(maximumArgumentFormula, _ => ExcelValue.Blank).Number == 255,
        "The formula parser must accept the documented 255-argument function limit.");

    var tooManyArgumentFormula = "=SUM(" + string.Join(",", Enumerable.Repeat("1", 256)) + ")";
    ExpectFormulaException(
        () => engine.GetDependencies(tooManyArgumentFormula),
        "Function calls above the 255-argument compatibility limit must be rejected during parsing.");

    var nestedFunctions64 = "=" + string.Concat(Enumerable.Repeat("IF(TRUE,", 64))
        + "7"
        + new string(')', 64);
    Require(
        engine.Calculate(nestedFunctions64, _ => ExcelValue.Blank).Number == 7,
        "The parser must accept 64 nested function calls.");

    var nestedFunctions65 = "=" + string.Concat(Enumerable.Repeat("IF(TRUE,", 65))
        + "7"
        + new string(')', 65);
    ExpectFormulaException(
        () => engine.GetDependencies(nestedFunctions65),
        "The parser must reject more than 64 nested function calls.");

    var longDependencyChain = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var row = 1; row < 129; row++)
        longDependencyChain["A" + row] = "=A" + (row + 1);
    longDependencyChain["A129"] = "=1";
    var chainResult = engine.CalculateWorkbook(
        new Dictionary<string, ExcelValue>(),
        longDependencyChain);
    Require(
        chainResult.Values["A1"].ErrorCode == "#VALUE!",
        "Dependency chains beyond the configured recursion budget must fail safely.");


    Require(
        engine.Calculate("=NOT_A_SUPPORTED_FUNCTION(1)", _ => ExcelValue.Blank).ErrorCode == "#NAME?",
        "Unknown formula functions must return the explicit #NAME? error.");

    var traversalPath = Path.Combine(root, "traversal.xlsx");
    File.Copy(path, traversalPath);
    using (var archive = ZipFile.Open(traversalPath, ZipArchiveMode.Update))
    {
        var entry = archive.CreateEntry("../outside.txt");
        using var stream = entry.Open();
        await stream.WriteAsync("unsafe"u8.ToArray());
    }
    ExpectExcelException(() => service.Validate(traversalPath), "XLSX ZIP path traversal must be rejected.");

    var compressionPath = Path.Combine(root, "compression-ratio.xlsx");
    File.Copy(path, compressionPath);
    using (var archive = ZipFile.Open(compressionPath, ZipArchiveMode.Update))
    {
        var entry = archive.CreateEntry("xl/high-ratio.bin", CompressionLevel.Optimal);
        using var stream = entry.Open();
        await stream.WriteAsync(new byte[128 * 1024]);
    }
    ExpectExcelException(() => service.Validate(compressionPath), "Excessive XLSX ZIP compression ratios must be rejected.");

    var macroPath = Path.Combine(root, "macro-renamed.xlsx");
    File.Copy(path, macroPath);
    using (var archive = ZipFile.Open(macroPath, ZipArchiveMode.Update))
    {
        var entry = archive.CreateEntry("xl/vbaProject.bin");
        using var stream = entry.Open();
        await stream.WriteAsync("macro"u8.ToArray());
    }
    ExpectExcelException(() => service.Validate(macroPath), "VBA project parts must be rejected even when the file uses an .xlsx extension.");

    ExpectExcelException(() => service.SetFormula(path, "Data", "XFE1", "1+1"), "Columns beyond XFD must be rejected.");
    ExpectExcelException(() => service.SetText(path, "Data", "A0", "invalid"), "Row zero must be rejected.");
    ExpectExcelException(() => service.Create(Path.Combine(root, "bad.xlsx"), "Bad/Name"), "Invalid worksheet name must be rejected.");
    Console.WriteLine("PASS: XLSX create, literal cell round-trip, formula storage, validation and bounds.");
}
finally
{
    try { Directory.Delete(root, true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
