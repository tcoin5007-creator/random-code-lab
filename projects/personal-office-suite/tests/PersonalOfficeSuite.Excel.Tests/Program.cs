using System.IO.Compression;
using System.Security.Cryptography;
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
static byte[] HashFile(string path) => SHA256.HashData(File.ReadAllBytes(path));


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

    var structurePath = Path.Combine(root, "worksheet-structure.xlsx");
    service.Create(structurePath, "Data");
    var structure = new ExcelWorkbookStructureService();

    structure.AddWorksheet(structurePath, "Forecast", position: 0);
    var orderedSheets = structure.ListWorksheets(structurePath);
    Require(
        orderedSheets.Select(sheet => sheet.Name).SequenceEqual(["Forecast", "Data"]),
        "Adding a worksheet at position zero must preserve the requested sheet order.");
    Require(
        orderedSheets[0].Position == 0 && orderedSheets[1].Position == 1,
        "Worksheet inventory must return zero-based positions.");
    ExpectExcelException(
        () => structure.AddWorksheet(structurePath, "forecast"),
        "Worksheet names must be unique case-insensitively.");
    ExpectExcelException(
        () => structure.AddWorksheet(structurePath, "Bad:Name"),
        "Invalid Excel worksheet characters must be rejected.");

    structure.RenameWorksheet(structurePath, "Forecast", "Projection");
    Require(
        structure.ListWorksheets(structurePath)[0].Name == "Projection",
        "Worksheet rename must persist after package close and reopen.");

    structure.MoveWorksheet(structurePath, "Data", newPosition: 0);
    orderedSheets = structure.ListWorksheets(structurePath);
    Require(
        orderedSheets.Select(sheet => sheet.Name).SequenceEqual(["Data", "Projection"]),
        "Worksheet reorder must persist the new workbook tab order.");

    structure.SetWorksheetVisibility(structurePath, "Data", ExcelWorksheetVisibility.Hidden);
    var hiddenSheets = structure.ListWorksheets(structurePath);
    Require(
        hiddenSheets.Single(sheet => sheet.Name == "Data").State == "Hidden",
        "Hidden worksheet state must persist.");
    using (var document = SpreadsheetDocument.Open(structurePath, false))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        var activeTab = workbook.BookViews!.Elements<WorkbookView>().First().ActiveTab!.Value;
        Require(activeTab == 1U, "Hiding the active worksheet must select the remaining visible worksheet.");
    }

    structure.SetWorksheetVisibility(structurePath, "Data", ExcelWorksheetVisibility.Visible);
    structure.SetWorksheetVisibility(structurePath, "Projection", ExcelWorksheetVisibility.VeryHidden);
    Require(
        structure.ListWorksheets(structurePath).Single(sheet => sheet.Name == "Projection").State == "VeryHidden",
        "VeryHidden worksheet state must persist.");
    structure.SetWorksheetVisibility(structurePath, "Projection", ExcelWorksheetVisibility.Visible);

    service.SetText(structurePath, "Projection", "A1", "Referenced Sheet");
    service.SetFormula(structurePath, "Data", "B1", "'Projection'!A1");
    var beforeBlockedRename = HashFile(structurePath);
    ExpectExcelException(
        () => structure.RenameWorksheet(structurePath, "Projection", "Forecast2027"),
        "Renaming a worksheet referenced by a formula must be blocked until formula references can be rewritten safely.");
    Require(
        HashFile(structurePath).SequenceEqual(beforeBlockedRename),
        "A rejected worksheet rename must leave the original workbook bytes unchanged.");

    var beforeBlockedDelete = HashFile(structurePath);
    ExpectExcelException(
        () => structure.DeleteWorksheet(structurePath, "Projection"),
        "Deleting a worksheet referenced by another worksheet formula must be blocked.");
    Require(
        HashFile(structurePath).SequenceEqual(beforeBlockedDelete),
        "A rejected worksheet deletion must leave the original workbook bytes unchanged.");

    service.SetText(structurePath, "Data", "B1", "No longer a reference");
    structure.DeleteWorksheet(structurePath, "Projection");
    Require(
        structure.ListWorksheets(structurePath).Select(sheet => sheet.Name).SequenceEqual(["Data"]),
        "Deleting an unreferenced worksheet must remove its workbook sheet entry and part.");

    ExpectExcelException(
        () => structure.SetWorksheetVisibility(structurePath, "Data", ExcelWorksheetVisibility.Hidden),
        "The final visible worksheet must not be hidden.");
    var beforeInvalidMove = HashFile(structurePath);
    ExpectExcelException(
        () => structure.MoveWorksheet(structurePath, "Data", newPosition: 1),
        "Moving a worksheet outside the workbook range must be rejected.");
    Require(
        HashFile(structurePath).SequenceEqual(beforeInvalidMove),
        "An invalid worksheet move must leave the original workbook bytes unchanged.");

    ExpectExcelException(
        () => structure.DeleteWorksheet(structurePath, "Data"),
        "The final worksheet must not be deleted.");
    Require(service.Validate(structurePath).Count == 0,
        "Workbook structure lifecycle operations must preserve Open XML validity.");

    var activeDeletePath = Path.Combine(root, "active-worksheet-delete.xlsx");
    service.Create(activeDeletePath, "VisibleA");
    structure.AddWorksheet(activeDeletePath, "HiddenB", position: 1);
    structure.AddWorksheet(activeDeletePath, "ActiveC", position: 1);
    using (var document = SpreadsheetDocument.Open(activeDeletePath, true))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        workbook.BookViews!.Elements<WorkbookView>().First().ActiveTab = 1U;
        workbook.Save();
    }

    structure.SetWorksheetVisibility(activeDeletePath, "HiddenB", ExcelWorksheetVisibility.Hidden);
    using (var document = SpreadsheetDocument.Open(activeDeletePath, false))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        var sheets = workbook.Sheets!.Elements<Sheet>().ToArray();
        var activeTab = checked((int)workbook.BookViews!.Elements<WorkbookView>().First().ActiveTab!.Value);
        Require(
            sheets[activeTab].Name?.Value == "ActiveC",
            "Hiding a non-active worksheet must preserve the user's active worksheet.");
    }

    using (var document = SpreadsheetDocument.Open(activeDeletePath, true))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        workbook.BookViews!.Elements<WorkbookView>().First().ActiveTab = 2U;
        workbook.Save();
    }
    structure.SetWorksheetVisibility(activeDeletePath, "HiddenB", ExcelWorksheetVisibility.Hidden);
    using (var document = SpreadsheetDocument.Open(activeDeletePath, false))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        var sheets = workbook.Sheets!.Elements<Sheet>().ToArray();
        var activeTab = checked((int)workbook.BookViews!.Elements<WorkbookView>().First().ActiveTab!.Value);
        Require(
            sheets[activeTab].Name?.Value == "ActiveC",
            "Visibility updates must repair an ActiveTab that points to an already hidden worksheet.");
    }

    structure.DeleteWorksheet(activeDeletePath, "ActiveC");
    var afterActiveDelete = structure.ListWorksheets(activeDeletePath);
    Require(
        afterActiveDelete.Select(sheet => sheet.Name).SequenceEqual(["VisibleA", "HiddenB"]),
        "Deleting the active worksheet must retain the remaining tab order.");
    using (var document = SpreadsheetDocument.Open(activeDeletePath, false))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        var sheets = workbook.Sheets!.Elements<Sheet>().ToArray();
        var activeTab = checked((int)workbook.BookViews!.Elements<WorkbookView>().First().ActiveTab!.Value);
        Require(activeTab < sheets.Length, "ActiveTab must remain inside the worksheet collection after deletion.");
        Require(
            sheets[activeTab].State?.Value != SheetStateValues.Hidden
                && sheets[activeTab].State?.Value != SheetStateValues.VeryHidden,
            "Deleting an active worksheet must never select a hidden remaining worksheet.");
        Require(
            sheets[activeTab].Name?.Value == "VisibleA",
            "Deleting an active worksheet must select the nearest eligible visible worksheet.");
    }

    var beforeLastVisibleDelete = HashFile(activeDeletePath);
    ExpectExcelException(
        () => structure.DeleteWorksheet(activeDeletePath, "VisibleA"),
        "Deleting the last visible worksheet must be rejected even when hidden worksheets remain.");
    Require(
        HashFile(activeDeletePath).SequenceEqual(beforeLastVisibleDelete),
        "Rejecting deletion of the final visible worksheet must preserve the original workbook bytes.");

    structure.SetWorksheetVisibility(activeDeletePath, "HiddenB", ExcelWorksheetVisibility.Visible);
    structure.DeleteWorksheet(activeDeletePath, "VisibleA");
    var finalVisibleSheets = structure.ListWorksheets(activeDeletePath);
    Require(
        finalVisibleSheets.Count == 1 && finalVisibleSheets[0].Name == "HiddenB"
            && finalVisibleSheets[0].State == "Visible",
        "Deleting a visible worksheet must be allowed when another visible worksheet remains.");
    Require(service.Validate(activeDeletePath).Count == 0,
        "Active-tab recovery after worksheet deletion must preserve Open XML validity.");

    var scopedNamesPath = Path.Combine(root, "worksheet-scoped-names.xlsx");
    service.Create(scopedNamesPath, "Alpha");
    structure.AddWorksheet(scopedNamesPath, "Beta");
    structure.AddWorksheet(scopedNamesPath, "Gamma");
    using (var document = SpreadsheetDocument.Open(scopedNamesPath, true))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        var definedNames = workbook.DefinedNames ?? workbook.AppendChild(new DefinedNames());
        definedNames.Append(new DefinedName { Name = "AlphaLocal", LocalSheetId = 0U, Text = "$A$1" });
        definedNames.Append(new DefinedName { Name = "BetaLocal", LocalSheetId = 1U, Text = "$A$1" });
        definedNames.Append(new DefinedName { Name = "GammaLocal", LocalSheetId = 2U, Text = "$A$1" });
        workbook.Save();
    }
    Require(service.Validate(scopedNamesPath).Count == 0,
        "Worksheet-scoped defined-name fixtures must remain valid before structural changes.");

    structure.AddWorksheet(scopedNamesPath, "Inserted", position: 1);
    using (var document = SpreadsheetDocument.Open(scopedNamesPath, false))
    {
        var names = document.WorkbookPart!.Workbook!.DefinedNames!.Elements<DefinedName>()
            .ToDictionary(item => item.Name!.Value!, item => item.LocalSheetId!.Value, StringComparer.Ordinal);
        Require(names["AlphaLocal"] == 0U, "Inserting a worksheet must not move scopes before the insertion point.");
        Require(names["BetaLocal"] == 2U, "Inserting a worksheet must increment later worksheet-scoped name indexes.");
        Require(names["GammaLocal"] == 3U, "Inserting a worksheet must preserve the owner of every later scoped name.");
    }

    structure.MoveWorksheet(scopedNamesPath, "Gamma", newPosition: 1);
    using (var document = SpreadsheetDocument.Open(scopedNamesPath, false))
    {
        var names = document.WorkbookPart!.Workbook!.DefinedNames!.Elements<DefinedName>()
            .ToDictionary(item => item.Name!.Value!, item => item.LocalSheetId!.Value, StringComparer.Ordinal);
        Require(names["GammaLocal"] == 1U, "Moving a worksheet must move its local defined-name scope with it.");
        Require(names["BetaLocal"] == 3U, "Moving a worksheet must shift the scopes of intervening worksheets.");
        Require(names["AlphaLocal"] == 0U, "Moving a later worksheet must not change earlier worksheet scopes.");
    }

    structure.DeleteWorksheet(scopedNamesPath, "Inserted");
    using (var document = SpreadsheetDocument.Open(scopedNamesPath, false))
    {
        var names = document.WorkbookPart!.Workbook!.DefinedNames!.Elements<DefinedName>()
            .ToDictionary(item => item.Name!.Value!, item => item.LocalSheetId!.Value, StringComparer.Ordinal);
        Require(names["BetaLocal"] == 2U, "Deleting a worksheet must decrement later local defined-name indexes.");
        Require(names["GammaLocal"] == 1U, "Deleting a worksheet must preserve the moved worksheet's local scope.");
    }

    var beforeScopedNameDelete = HashFile(scopedNamesPath);
    ExpectExcelException(
        () => structure.DeleteWorksheet(scopedNamesPath, "Alpha"),
        "Deleting a worksheet that owns locally scoped defined names must be rejected.");
    Require(
        HashFile(scopedNamesPath).SequenceEqual(beforeScopedNameDelete),
        "Rejecting deletion of a worksheet with local defined names must preserve the original workbook bytes.");
    Require(service.Validate(scopedNamesPath).Count == 0,
        "Worksheet-scoped defined-name index maintenance must preserve Open XML validity.");

    Console.WriteLine("PASS: worksheet lifecycle, formula and scoped-name guards, active-tab recovery and atomic failure preservation.");

    var stylePath = Path.Combine(root, "styles.xlsx");
    service.Create(stylePath, "Report");
    service.SetNumber(stylePath, "Report", "B1", 1234.5);
    service.SetNumber(stylePath, "Report", "B2", 2000);
    service.SetNumber(stylePath, "Report", "B3", 3000);
    var styleService = new ExcelCellStyleService();
    var styleDefinition = new ExcelCellStyleDefinition(
        FontName: "Arial",
        FontSizePoints: 12,
        Bold: true,
        Underline: true,
        FontColorArgb: "FF112233",
        FillColorArgb: "FFFFCC00",
        BorderStyle: ExcelBorderStyle.Thin,
        BorderColorArgb: "FF445566",
        HorizontalAlignment: ExcelCellHorizontalAlignment.Center,
        VerticalAlignment: ExcelCellVerticalAlignment.Center,
        WrapText: true,
        NumberFormatCode: "#,##0.00");
    var styled = styleService.ApplyStyle(stylePath, "Report", "B1:B3", styleDefinition);
    Require(styled.CellsUpdated == 3, "Style range operation must assign a style to exactly three cells.");
    Require(styled.NumberFormatId >= 164, "Custom number format must use a custom format ID.");
    var styleInfo = styleService.InspectStyles(stylePath, "Report", "B1").Single();
    Require(styleInfo.Bold, "Cell style must preserve bold font.");
    Require(styleInfo.Underline, "Cell style must preserve underline font.");
    Require(styleInfo.FontName == "Arial", "Cell style must preserve font name.");
    Require(styleInfo.FontSize == "12", "Cell style must preserve font size.");
    Require(styleInfo.FontColorArgb == "FF112233", "Cell style must preserve font color.");
    Require(styleInfo.FillColorArgb == "FFFFCC00", "Cell style must preserve solid fill color.");
    Require(styleInfo.LeftBorderStyle == "Thin", "Cell style must preserve border style.");
    Require(styleInfo.BorderColorArgb == "FF445566", "Cell style must preserve border color.");
    Require(styleInfo.NumberFormatId == styled.NumberFormatId, "Cell style must retain custom number format.");
    Require(styleInfo.HorizontalAlignment == "Center", "Cell style must preserve horizontal alignment.");
    Require(styleInfo.VerticalAlignment == "Center", "Cell style must preserve vertical alignment.");
    Require(styleInfo.WrapText, "Cell style must enable text wrapping.");

    using (var document = SpreadsheetDocument.Open(stylePath, true))
    {
        var workbookPart = document.WorkbookPart!;
        var stylesheet = workbookPart.WorkbookStylesPart!.Stylesheet!;
        var baseFont = stylesheet.Fonts!.Elements<Font>().First();
        var firstBaseFontChild = baseFont.FirstChild
            ?? throw new InvalidOperationException("The base font fixture must contain schema-ordered children.");
        baseFont.InsertBefore(new Bold { Val = false }, firstBaseFontChild);
        var fontSize = baseFont.GetFirstChild<FontSize>()
            ?? throw new InvalidOperationException("The base font fixture must include a size element.");
        baseFont.InsertBefore(new Underline { Val = UnderlineValues.None }, fontSize);

        var cellFormats = stylesheet.CellFormats!;
        var disabledFontStyle = new CellFormat { FontId = 0U, ApplyFont = true };
        cellFormats.Append(disabledFontStyle);
        cellFormats.Count = (uint)cellFormats.Elements<CellFormat>().Count();
        var disabledFontStyleIndex = (uint)(cellFormats.Elements<CellFormat>().Count() - 1);

        var sheet = workbookPart.Workbook!.Sheets!.Elements<Sheet>()
            .Single(item => item.Name?.Value == "Report");
        var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!);
        var sheetData = worksheetPart.Worksheet!.GetFirstChild<SheetData>()
            ?? throw new InvalidOperationException("The style inspection fixture requires SheetData.");
        sheetData.Append(new Row(
            new Cell { CellReference = "B4", StyleIndex = disabledFontStyleIndex })
        { RowIndex = 4U });

        stylesheet.Save();
        worksheetPart.Worksheet.Save();
    }
    var disabledFontInfo = styleService.InspectStyles(stylePath, "Report", "B4").Single();
    Require(!disabledFontInfo.Bold, "An explicit OOXML bold=false flag must be inspected as false.");
    Require(!disabledFontInfo.Underline, "An explicit OOXML underline=none flag must be inspected as false.");
    Require(service.Validate(stylePath).Count == 0,
        "Explicitly disabled font flags must remain a valid OOXML styles part.");

    var duplicateStyle = styleService.ApplyStyle(stylePath, "Report", "B2", styleDefinition);
    Require(
        duplicateStyle.StyleIndex == styled.StyleIndex,
        "Identical cell style definitions must reuse the existing style index.");
    Require(service.Validate(stylePath).Count == 0, "Styled XLSX workbook must pass OpenXmlValidator.");

    var beforeInvalidStyle = HashFile(stylePath);
    ExpectExcelException(
        () => styleService.ApplyStyle(stylePath, "Report", "A1:XFD1048576", styleDefinition),
        "Cell style operations must reject ranges exceeding the configured 100,000-cell limit.");
    ExpectExcelException(
        () => styleService.ApplyStyle(
            stylePath,
            "Report",
            "A1",
            new ExcelCellStyleDefinition(FillColorArgb: "NOT-A-COLOR")),
        "Invalid style colors must be rejected.");
    ExpectExcelException(
        () => styleService.ApplyStyle(
            stylePath,
            "Report",
            "A1",
            new ExcelCellStyleDefinition(BorderColorArgb: "FF112233")),
        "A border color without a border style must be rejected instead of silently ignored.");
    ExpectExcelException(
        () => styleService.ApplyStyle(
            stylePath,
            "Report",
            "A1",
            new ExcelCellStyleDefinition(NumberFormatCode: "   ")),
        "A whitespace-only custom number format must be rejected instead of silently ignored.");
    ExpectExcelException(
        () => styleService.ApplyStyle(
            stylePath,
            "Report",
            "A1",
            new ExcelCellStyleDefinition(FontName: "   ")),
        "A whitespace-only font name must be rejected instead of silently ignored.");
    Require(
        HashFile(stylePath).SequenceEqual(beforeInvalidStyle),
        "Rejected style operations must leave the original workbook unchanged.");
    Console.WriteLine("PASS: cell style/number format deduplication, range formatting and invalid-style atomicity.");

    var validationPath = Path.Combine(root, "data-validation.xlsx");
    service.Create(validationPath, "Input");
    service.SetNumber(validationPath, "Input", "A1", 50);
    var validationService = new ExcelDataValidationService();
    validationService.SetValidation(
        validationPath,
        "Input",
        "B2:B20",
        new ExcelDataValidationDefinition(
            ExcelDataValidationType.List,
            "\"Open,Closed,Pending\"",
            AllowBlank: false,
            ShowErrorMessage: true,
            ErrorTitle: "Invalid status",
            ErrorMessage: "Choose a listed status.",
            ErrorStyle: ExcelDataValidationErrorStyle.Stop,
            ShowInputMessage: true,
            InputTitle: "Status",
            InputMessage: "Select the current processing status."));
    validationService.SetValidation(
        validationPath,
        "Input",
        "C2:C20",
        new ExcelDataValidationDefinition(
            ExcelDataValidationType.Decimal,
            "0",
            "100",
            Operator: ExcelDataValidationOperator.Between,
            AllowBlank: true,
            ErrorTitle: "Out of range",
            ErrorMessage: "Enter a value from 0 to 100."));

    validationService.SetValidation(
        validationPath,
        "Input",
        "D2:D20",
        new ExcelDataValidationDefinition(
            ExcelDataValidationType.Custom,
            "LEN(D2)<=10"));

    var validationRules = validationService.ListValidations(validationPath, "Input");
    Require(validationRules.Count == 3, "Three separate data validation rules must be stored.");
    var listRule = validationRules.Single(rule => rule.Range == "B2:B20");
    Require(listRule.Type == "List", "List validation type must persist.");
    Require(listRule.AllowBlank == false, "AllowBlank=false must persist.");
    Require(listRule.ErrorTitle == "Invalid status", "Data validation error title must persist.");
    Require(listRule.ErrorMessage == "Choose a listed status.", "Data validation error message must persist.");
    Require(listRule.ErrorStyle == "Stop", "Data validation error style must persist.");
    Require(listRule.ShowInputMessage, "Data validation input prompt visibility must persist.");
    Require(listRule.InputTitle == "Status", "Data validation input prompt title must persist.");
    Require(listRule.InputMessage == "Select the current processing status.",
        "Data validation input prompt text must persist.");

    var decimalRule = validationRules.Single(rule => rule.Range == "C2:C20");
    Require(decimalRule.Type == "Decimal", "Decimal validation type must persist.");
    Require(decimalRule.Operator == "Between", "Between operator must persist.");
    Require(decimalRule.Formula1 == "0" && decimalRule.Formula2 == "100",
        "Both numeric bounds must persist in SpreadsheetML.");

    var customRule = validationRules.Single(rule => rule.Range == "D2:D20");
    Require(customRule.Type == "Custom", "Custom formula validation must persist.");
    Require(customRule.Formula1 == "LEN(D2)<=10", "Custom validation formula must persist without a leading equals sign.");

    var validationBeforeRejectedOverlap = HashFile(validationPath);
    ExpectExcelException(
        () => validationService.SetValidation(
            validationPath,
            "Input",
            "B10:B30",
            new ExcelDataValidationDefinition(ExcelDataValidationType.List, "\"Y,N\"")),
        "Overlapping validation ranges must be rejected.");
    Require(
        HashFile(validationPath).SequenceEqual(validationBeforeRejectedOverlap),
        "Rejected overlapping validation must leave source bytes unchanged.");

    ExpectExcelException(
        () => validationService.SetValidation(
            validationPath,
            "Input",
            "E2:E20",
            new ExcelDataValidationDefinition(
                ExcelDataValidationType.Decimal,
                "1",
                Operator: ExcelDataValidationOperator.Between)),
        "Between validation requires Formula2.");
    ExpectExcelException(
        () => validationService.SetValidation(
            validationPath,
            "Input",
            "F2:F20",
            new ExcelDataValidationDefinition(ExcelDataValidationType.Custom, "")),
        "Validation formula cannot be empty.");
    ExpectExcelException(
        () => validationService.SetValidation(
            validationPath,
            "Input",
            "F2:F20",
            new ExcelDataValidationDefinition(ExcelDataValidationType.Custom, "=")),
        "Formula consisting only of an equals sign must be rejected after normalization.");
    ExpectExcelException(
        () => validationService.SetValidation(
            validationPath,
            "Input",
            "F2:F20",
            new ExcelDataValidationDefinition(
                ExcelDataValidationType.List,
                "\"A,B\"",
                Formula2: "C2")),
        "List validation must reject an unexpected Formula2.");
    ExpectExcelException(
        () => validationService.SetValidation(
            validationPath,
            "Input",
            "G2:G200000",
            new ExcelDataValidationDefinition(ExcelDataValidationType.List, "\"A,B\"")),
        "Data validation ranges must respect the 100,000-cell operation limit.");
    ExpectExcelException(
        () => validationService.SetValidation(
            validationPath,
            "Input",
            "H2:H20",
            new ExcelDataValidationDefinition(
                ExcelDataValidationType.List,
                "\"A,B\"",
                ErrorMessage: new string('X', 226))),
        "Data validation error messages must respect Excel's 225-character limit.");

    var removedValidations = validationService.RemoveValidation(validationPath, "Input", "B2:B20");
    Require(removedValidations == 1, "Removing a validation range must report the removed rule count.");
    Require(
        validationService.ListValidations(validationPath, "Input").All(rule => rule.Range != "B2:B20"),
        "Removed validation rule must not remain in the worksheet.");
    Require(service.Validate(validationPath).Count == 0,
        "Workbook containing list, decimal and custom data validations must pass OpenXmlValidator.");
    Console.WriteLine("PASS: list/decimal/custom validation, prompts, overlap protection, limits and removal.");

    var tablePath = Path.Combine(root, "native-tables.xlsx");
    service.Create(tablePath, "Data");
    service.SetText(tablePath, "Data", "A1", "Region");
    service.SetText(tablePath, "Data", "B1", "Revenue");
    service.SetText(tablePath, "Data", "C1", "Revenue");
    service.SetText(tablePath, "Data", "A2", "North");
    service.SetNumber(tablePath, "Data", "B2", 100);
    service.SetNumber(tablePath, "Data", "C2", 150);
    service.SetText(tablePath, "Data", "A3", "South");
    service.SetNumber(tablePath, "Data", "B3", 200);
    service.SetNumber(tablePath, "Data", "C3", 250);

    var tableService = new ExcelTableService();
    var createdTable = tableService.CreateTable(
        tablePath,
        "Data",
        "RevenueTable",
        "A1:C3",
        "TableStyleMedium2");
    Require(createdTable.ColumnCount == 3, "Native table must expose three table columns.");
    Require(
        createdTable.Columns.SequenceEqual(["Region", "Revenue", "Revenue_2"]),
        "Duplicate table headers must be made unique deterministically.");
    var listedTables = tableService.ListTables(tablePath);
    Require(listedTables.Count == 1, "Workbook table inventory must list the new table.");
    Require(listedTables[0].Name == "RevenueTable", "Native table name must round-trip.");
    Require(listedTables[0].Range == "A1:C3", "Native table reference must round-trip.");
    Require(listedTables[0].TableStyle == "TableStyleMedium2", "Built-in table style must round-trip.");
    Require(listedTables[0].ColumnDetails?.Count == 3,
        "Native table inventory must expose complete column metadata.");

    tableService.UpdateTableStyle(
        tablePath,
        "Data",
        "RevenueTable",
        "TableStyleDark3",
        showFirstColumn: true,
        showLastColumn: false,
        showRowStripes: false,
        showColumnStripes: true);
    var styledTable = tableService.ListTables(tablePath).Single();
    Require(styledTable.TableStyle == "TableStyleDark3", "Advanced table style update must persist.");
    Require(styledTable.ShowFirstColumn && !styledTable.ShowLastColumn,
        "First/last column emphasis flags must round-trip.");
    Require(!styledTable.ShowRowStripes && styledTable.ShowColumnStripes,
        "Row/column stripe flags must round-trip.");

    tableService.RenameTableColumn(tablePath, "Data", "RevenueTable", 1, "Sales");
    var renamedColumnTable = tableService.ListTables(tablePath).Single();
    Require(renamedColumnTable.Columns.SequenceEqual(["Region", "Sales", "Revenue_2"]),
        "Renaming a table column must update the table-column metadata.");
    Require(renamedColumnTable.ColumnDetails?.Single(column => column.Index == 1).Name == "Sales",
        "Renamed table column metadata must expose the new name.");
    using (var document = SpreadsheetDocument.Open(tablePath, false))
    {
        var workbook = document.WorkbookPart!;
        var sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().Single();
        var worksheetPart = (WorksheetPart)workbook.GetPartById(sheet.Id!);
        var headerCell = worksheetPart.Worksheet!.Descendants<Cell>()
            .Single(cell => cell.CellReference?.Value == "B1");
        Require(headerCell.InlineString?.InnerText == "Sales",
            "Renaming a table column must update its worksheet header cell.");
    }

    tableService.ResizeTable(tablePath, "Data", "RevenueTable", "A1:C4");
    Require(tableService.ListTables(tablePath).Single().Range == "A1:C4",
        "Table expansion must update the native table reference.");
    using (var document = SpreadsheetDocument.Open(tablePath, false))
    {
        var workbook = document.WorkbookPart!;
        var sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().Single();
        var worksheetPart = (WorksheetPart)workbook.GetPartById(sheet.Id!);
        var table = worksheetPart.TableDefinitionParts.Single().Table!;
        Require(table.AutoFilter?.Reference?.Value == "A1:C4",
            "Resizing a table must keep its AutoFilter reference synchronized.");
    }
    tableService.ResizeTable(tablePath, "Data", "RevenueTable", "A1:C3");
    Require(tableService.ListTables(tablePath).Single().Range == "A1:C3",
        "Table shrinking must persist the normalized reference.");

    var beforeInvalidResize = HashFile(tablePath);
    ExpectExcelException(
        () => tableService.ResizeTable(tablePath, "Data", "RevenueTable", "B1:D3"),
        "Table resize must reject changes to the header row or column set.");
    Require(HashFile(tablePath).SequenceEqual(beforeInvalidResize),
        "Rejected table resize must preserve source workbook bytes.");
    ExpectExcelException(
        () => tableService.RenameTableColumn(tablePath, "Data", "RevenueTable", 1, "Region"),
        "Duplicate table column names must be rejected.");
    Require(HashFile(tablePath).SequenceEqual(beforeInvalidResize),
        "Rejected table-column rename must preserve source workbook bytes.");

    tableService.RenameTable(tablePath, "Data", "RevenueTable", "SalesTable");
    Require(tableService.ListTables(tablePath).Single().Name == "SalesTable",
        "Table rename must update Name and DisplayName metadata.");

    using (var document = SpreadsheetDocument.Open(tablePath, false))
    {
        var workbook = document.WorkbookPart!;
        var sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().Single();
        var worksheetPart = (WorksheetPart)workbook.GetPartById(sheet.Id!);
        var table = worksheetPart.TableDefinitionParts.Single().Table!;
        Require(table.Name?.Value == "SalesTable" && table.DisplayName?.Value == "SalesTable",
            "Table rename must synchronize Name and DisplayName.");
    }

    using (var document = SpreadsheetDocument.Open(tablePath, false))
    {
        var workbook = document.WorkbookPart!;
        var sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().Single();
        var worksheetPart = (WorksheetPart)workbook.GetPartById(sheet.Id!);
        var tablePart = worksheetPart.TableDefinitionParts.Single();
        Require(tablePart.Table!.AutoFilter is not null, "Native table must include AutoFilter metadata.");
        Require(tablePart.Table.TableColumns!.Elements<TableColumn>().Count() == 3,
            "Native table must persist all three TableColumn definitions.");
        var worksheetTableParts = worksheetPart.Worksheet!.Elements<TableParts>().FirstOrDefault();
        Require(worksheetTableParts?.Elements<TablePart>().Count() == 1,
            "Worksheet must own a table relationship via TableParts.");
    }

    ExpectExcelException(
        () => tableService.CreateTable(tablePath, "Data", "SalesTable", "E1:F3"),
        "Duplicate table names must be rejected workbook-wide.");
    ExpectExcelException(
        () => tableService.CreateTable(tablePath, "Data", "SecondTable", "B2:C3"),
        "Overlapping native table ranges must be rejected.");
    ExpectExcelException(
        () => tableService.CreateTable(tablePath, "Data", "Bad Table Name", "E1:F3"),
        "Table names cannot contain spaces.");
    ExpectExcelException(
        () => tableService.CreateTable(tablePath, "Data", "InvalidStyleTable", "E1:F3", "TableStyleMedium99"),
        "Unsupported built-in table style identifiers must be rejected.");

    using (var document = SpreadsheetDocument.Open(tablePath, true))
    {
        var workbook = document.WorkbookPart!.Workbook!;
        var definedNames = workbook.DefinedNames ?? workbook.AppendChild(new DefinedNames());
        definedNames.Append(new DefinedName { Name = "ReservedTable", Text = "Data!$A$1" });
        workbook.Save();
    }
    Require(service.Validate(tablePath).Count == 0,
        "The workbook-scoped defined-name collision fixture must remain a valid XLSX package.");
    var beforeDefinedNameConflict = HashFile(tablePath);
    ExpectExcelException(
        () => tableService.CreateTable(tablePath, "Data", "ReservedTable", "E1:F3"),
        "Native table names must not collide with existing defined names.");
    Require(
        HashFile(tablePath).SequenceEqual(beforeDefinedNameConflict),
        "Rejecting a table/defined-name collision must preserve the original workbook bytes.");

    var beforeTableNameConflict = HashFile(tablePath);
    ExpectExcelException(
        () => tableService.RenameTable(tablePath, "Data", "SalesTable", "ReservedTable"),
        "Renaming a table to an existing defined name must be rejected.");
    Require(HashFile(tablePath).SequenceEqual(beforeTableNameConflict),
        "Rejected table rename due to a defined-name collision must preserve source bytes.");

    service.SetFormula(tablePath, "Data", "D1", "SUM(SalesTable[Sales])");
    var beforeReferencedTableRename = HashFile(tablePath);
    ExpectExcelException(
        () => tableService.RenameTable(tablePath, "Data", "SalesTable", "ArchivedSales"),
        "Renaming a table referenced by a structured formula must be rejected.");
    Require(HashFile(tablePath).SequenceEqual(beforeReferencedTableRename),
        "Rejected structured-reference table rename must preserve source bytes.");

    var filterService = new ExcelAutoFilterService();
    filterService.ApplyTableValueFilter(tablePath, "Data", "SalesTable", 0, ["North"]);
    filterService.ApplyTableValueFilter(tablePath, "Data", "SalesTable", 1, ["100", "200"]);
    var tableFilters = filterService.ListTableFilters(tablePath, "Data", "SalesTable").Single();
    Require(tableFilters.Range == "A1:C3", "Table AutoFilter must retain the native table range.");
    Require(tableFilters.Columns.Count == 2, "Multiple table column filters must coexist.");
    Require(tableFilters.Columns.Single(item => item.ColumnIndex == 0).Values.SequenceEqual(["North"]),
        "Table exact-value filter criteria must round-trip.");
    Require(tableFilters.Columns.Single(item => item.ColumnIndex == 1).Values.SequenceEqual(["100", "200"]),
        "Table filter values must be stored in the selected column.");
    filterService.ClearTableColumnFilter(tablePath, "Data", "SalesTable", 0);
    Require(filterService.ListTableFilters(tablePath, "Data", "SalesTable").Single().Columns.Count == 1,
        "Clearing one table column filter must preserve other column filters.");
    filterService.ClearTableColumnFilter(tablePath, "Data", "SalesTable", 1);
    var clearedTableFilters = filterService.ListTableFilters(tablePath, "Data", "SalesTable").Single();
    Require(clearedTableFilters.Columns.Count == 0 && clearedTableFilters.Range == "A1:C3",
        "Clearing the final table criterion must retain the native AutoFilter range and its empty definition.");
    filterService.ApplyTableValueFilter(tablePath, "Data", "SalesTable", 1, ["100"]);
    filterService.ClearTableAutoFilter(tablePath, "Data", "SalesTable");
    Require(filterService.ListTableFilters(tablePath, "Data", "SalesTable").Count == 0,
        "Clearing table AutoFilter must remove only filter metadata.");

    filterService.SetWorksheetAutoFilter(tablePath, "Data", "A5:C7");
    var beforeFilterOverlapResize = HashFile(tablePath);
    ExpectExcelException(
        () => tableService.ResizeTable(tablePath, "Data", "SalesTable", "A1:C6"),
        "A table resize must not overlap a worksheet-level AutoFilter.");
    Require(HashFile(tablePath).SequenceEqual(beforeFilterOverlapResize),
        "Rejecting a table/worksheet AutoFilter overlap must preserve source bytes.");
    filterService.ClearWorksheetAutoFilter(tablePath, "Data");

    service.SetText(tablePath, "Data", "E1", "Status");
    service.SetText(tablePath, "Data", "F1", "Desk");
    service.SetText(tablePath, "Data", "E2", "Open");
    service.SetText(tablePath, "Data", "F2", "North");
    service.SetText(tablePath, "Data", "E3", "Closed");
    service.SetText(tablePath, "Data", "F3", "South");
    var beforeOverlappingWorksheetFilter = HashFile(tablePath);
    ExpectExcelException(
        () => filterService.SetWorksheetAutoFilter(tablePath, "Data", "A1:C3"),
        "Worksheet AutoFilter must not overlap an existing native table.");
    Require(HashFile(tablePath).SequenceEqual(beforeOverlappingWorksheetFilter),
        "Rejecting a worksheet AutoFilter/table overlap must preserve source bytes.");

    filterService.SetWorksheetAutoFilter(tablePath, "Data", "E1:F3");
    filterService.ApplyWorksheetValueFilter(tablePath, "Data", 0, ["Open"]);
    filterService.ApplyWorksheetValueFilter(tablePath, "Data", 1, ["North", "South"], includeBlanks: true);
    var worksheetFilters = filterService.ListWorksheetFilters(tablePath, "Data").Single();
    Require(worksheetFilters.Range == "E1:F3", "Worksheet AutoFilter range must round-trip.");
    Require(worksheetFilters.Columns.Count == 2, "Worksheet filters must support multiple columns.");
    Require(worksheetFilters.Columns.Single(item => item.ColumnIndex == 1).IncludesBlanks,
        "Worksheet filter must preserve the include-blanks flag.");
    var beforeInvalidFilter = HashFile(tablePath);
    ExpectExcelException(
        () => filterService.ApplyWorksheetValueFilter(tablePath, "Data", 3, ["x"]),
        "Filter column indexes outside the AutoFilter range must be rejected.");
    Require(HashFile(tablePath).SequenceEqual(beforeInvalidFilter),
        "Rejected filter criteria must preserve the original workbook bytes.");
    filterService.ClearWorksheetColumnFilter(tablePath, "Data", 0);
    Require(filterService.ListWorksheetFilters(tablePath, "Data").Single().Columns.Count == 1,
        "Clearing a worksheet column filter must retain other filter criteria.");
    filterService.ClearWorksheetColumnFilter(tablePath, "Data", 1);
    var clearedWorksheetFilters = filterService.ListWorksheetFilters(tablePath, "Data").Single();
    Require(clearedWorksheetFilters.Columns.Count == 0 && clearedWorksheetFilters.Range == "E1:F3",
        "Clearing the final worksheet criterion must retain the configured AutoFilter range.");
    filterService.ApplyWorksheetValueFilter(tablePath, "Data", 0, ["Open"]);
    filterService.ClearWorksheetAutoFilter(tablePath, "Data");
    Require(filterService.ListWorksheetFilters(tablePath, "Data").Count == 0,
        "Clearing worksheet AutoFilter must remove only filter metadata.");

    var chartService = new ExcelChartService();
    var columnChart = chartService.CreateChart(
        tablePath,
        "Data",
        "RevenueByRegion",
        "A1:C3",
        ExcelChartType.Column,
        anchorColumn: 7,
        anchorRow: 0);
    Require(columnChart.SeriesCount == 2, "Column chart must create one series per numeric data column.");
    var lineChart = chartService.CreateChart(
        tablePath,
        "Data",
        "RevenueTrend",
        "A1:C3",
        ExcelChartType.Line,
        anchorColumn: 16,
        anchorRow: 0);
    Require(lineChart.Type == ExcelChartType.Line, "Line chart type must be retained.");

    var charts = chartService.ListCharts(tablePath, "Data");
    Require(charts.Count == 2, "Worksheet chart inventory must list both native charts.");
    Require(charts.Single(item => item.Name == "RevenueByRegion").Type == ExcelChartType.Column,
        "Column chart type must round-trip.");
    Require(charts.Single(item => item.Name == "RevenueTrend").Type == ExcelChartType.Line,
        "Line chart type must round-trip.");
    Require(charts.All(item => item.SeriesCount == 2),
        "Each native chart must persist both data series.");
    Require(charts.All(item => item.DataRange.Contains("$B$2:$B$3", StringComparison.Ordinal)),
        "Chart series must reference worksheet source cells instead of embedding static images.");

    using (var document = SpreadsheetDocument.Open(tablePath, false))
    {
        var workbook = document.WorkbookPart!;
        var sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().Single();
        var worksheetPart = (WorksheetPart)workbook.GetPartById(sheet.Id!);
        var drawingsPart = worksheetPart.DrawingsPart
            ?? throw new InvalidOperationException("Chart worksheet must have a DrawingsPart.");
        Require(drawingsPart.ChartParts.Count() == 2,
            "Worksheet drawing relationships must own both native chart parts.");
        Require(drawingsPart.WorksheetDrawing!.Descendants<DocumentFormat.OpenXml.Drawing.Spreadsheet.GraphicFrame>().Count() == 2,
            "Chart anchors must contain two graphic frames.");
    }

    var beforeInvalidChart = HashFile(tablePath);
    ExpectExcelException(
        () => chartService.CreateChart(
            tablePath, "Data", "BadChart", "A1:A3", ExcelChartType.Column),
        "Chart source must include a category column and at least one numeric series.");
    ExpectExcelException(
        () => chartService.CreateChart(
            tablePath, "Data", "BadChart", "A1:C3", (ExcelChartType)99),
        "Unsupported chart types must be rejected.");
    ExpectExcelException(
        () => chartService.CreateChart(
            tablePath, "Data", "OverflowColumn", "A1:C3", ExcelChartType.Column,
            anchorColumn: int.MaxValue),
        "Chart anchor column arithmetic must reject integer overflow.");
    ExpectExcelException(
        () => chartService.CreateChart(
            tablePath, "Data", "OverflowRow", "A1:C3", ExcelChartType.Column,
            anchorRow: int.MaxValue),
        "Chart anchor row arithmetic must reject integer overflow.");
    Require(HashFile(tablePath).SequenceEqual(beforeInvalidChart),
        "Rejected chart creation must preserve the original workbook bytes.");

    chartService.RemoveChart(tablePath, "Data", "RevenueByRegion");
    Require(chartService.ListCharts(tablePath, "Data").Count == 1,
        "Removing one chart must retain other worksheet charts.");
    chartService.RemoveChart(tablePath, "Data", "RevenueTrend");
    Require(chartService.ListCharts(tablePath, "Data").Count == 0,
        "Removing the final chart must clear its chart inventory.");
    Require(service.Validate(tablePath).Count == 0,
        "Native charts, worksheet filters and advanced tables must pass OpenXmlValidator.");

    tableService.RemoveTable(tablePath, "Data", "SalesTable");
    Require(tableService.ListTables(tablePath).Count == 0, "Removed table must not remain in the table inventory.");
    Require(service.Validate(tablePath).Count == 0, "Workbook after table removal and AutoFilter operations must pass OpenXmlValidator.");
    Console.WriteLine("PASS: advanced native tables — rename, resize, style flags, column metadata, structured-reference guards and atomic rejection.");
    Console.WriteLine("PASS: worksheet/table AutoFilter — exact-value multi-column criteria, include-blanks, inventory, clear operations and overlap rejection.");
    Console.WriteLine("PASS: native column/line charts — series-to-cell formulas, DrawingsPart/ChartPart relationships, inventory, isolated removal and invalid-input atomicity.");


}
finally
{
    try { Directory.Delete(root, true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
