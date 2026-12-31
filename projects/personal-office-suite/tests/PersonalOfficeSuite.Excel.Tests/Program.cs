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

    var summary = service.RecalculateWorksheet(path, "Data");
    Require(summary.FormulaCount == 1, "Exactly one workbook formula should be calculated.");
    var recalculatedCells = service.ReadCells(path, "Data");
    Require(
        recalculatedCells.Single(cell => cell.Reference == "D1").Value == "2501",
        "Formula cached value must be recalculated and persisted into the XLSX package.");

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
        engine.Calculate("=IF(1<2,\\"yes\\",\\"no\\")", _ => ExcelValue.Blank).Text == "yes",
        "IF must evaluate the selected branch and return the expected text.");
    Require(
        engine.Calculate("=SUM(A1:A2)", reference => reference == "A1"
            ? ExcelValue.FromNumber(2)
            : ExcelValue.FromNumber(3)).Number == 5,
        "SUM must aggregate a referenced cell range.");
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
            ["B2"] = "=IF(B1>10,\\"OK\\",\\"NO\\")",
            ["C1"] = "=C2+1",
            ["C2"] = "=C1+1"
        });
    Require(workbookCalculation.Values["B1"].Number == 20, "Workbook recalculation must resolve formula dependencies.");
    Require(workbookCalculation.Values["B2"].Text == "OK", "Dependent IF formula must see the calculated precedent.");
    Require(
        workbookCalculation.CircularReferences.Contains("C1")
            && workbookCalculation.CircularReferences.Contains("C2"),
        "Circular references must be detected and reported.");

    ExpectExcelException(
        () => engine.Calculate("=NOT_A_SUPPORTED_FUNCTION(1)", _ => ExcelValue.Blank),
        "Unknown formula functions must be rejected at the public parse boundary.");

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
