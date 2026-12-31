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
