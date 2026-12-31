using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace PersonalOfficeSuite.Excel;

public sealed record ExcelWorksheetInfo(
    string Name,
    uint SheetId,
    int Position,
    string State,
    string? Dimension);

public enum ExcelWorksheetVisibility
{
    Visible,
    Hidden,
    VeryHidden
}

/// <summary>
/// Workbook and worksheet structure operations for the XLSX engine.
/// Deletion is intentionally conservative: it refuses to remove a worksheet while
/// formulas, defined names or related package parts may still depend on it.
/// </summary>
public sealed class ExcelWorkbookStructureService
{
    private const long MaximumXmlCharacters = 8_000_000;
    private const int MaximumWorksheetCount = 128;

    private readonly ExcelWorkbookService workbookService = new();

    public void AddWorksheet(
        string workbookPath,
        string worksheetName,
        int? position = null)
    {
        ValidateWorksheetName(worksheetName);
        Mutate(workbookPath, workbook =>
        {
            var workbookPart = GetWorkbookPart(workbook);
            var workbookXml = GetWorkbook(workbookPart);
            var sheets = workbookXml.Sheets
                ?? workbookXml.AppendChild(new Sheets());
            var current = sheets.Elements<Sheet>().ToArray();
            if (current.Length >= MaximumWorksheetCount)
                throw new ExcelWorkbookException("A workbook may contain at most 128 worksheets.");
            EnsureNameIsUnique(current, worksheetName);

            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            worksheetPart.Worksheet = new Worksheet(new SheetData());
            worksheetPart.Worksheet.Save();

            var nextSheetId = current.Select(sheet => sheet.SheetId?.Value ?? 0U)
                .DefaultIfEmpty(0U)
                .Max();
            if (nextSheetId == uint.MaxValue)
                throw new ExcelWorkbookException("No worksheet identifiers remain available.");
            var newSheet = new Sheet
            {
                Name = worksheetName,
                SheetId = nextSheetId + 1,
                Id = workbookPart.GetIdOfPart(worksheetPart),
                State = SheetStateValues.Visible
            };

            var insertPosition = position ?? current.Length;
            if (insertPosition < 0 || insertPosition > current.Length)
                throw new ExcelWorkbookException("Worksheet insertion position is outside the existing worksheet range.");
            sheets.InsertAt(newSheet, insertPosition);
            workbookXml.Save();
        });
    }

    public void RenameWorksheet(
        string workbookPath,
        string currentName,
        string newName)
    {
        ValidateWorksheetName(newName);
        Mutate(workbookPath, workbook =>
        {
            var workbookPart = GetWorkbookPart(workbook);
            var workbookXml = GetWorkbook(workbookPart);
            var sheets = workbookXml.Sheets?.Elements<Sheet>().ToArray()
                ?? throw new ExcelWorkbookException("Workbook has no worksheet collection.");
            var target = FindSheet(sheets, currentName);
            EnsureNameIsUnique(sheets.Where(sheet => !ReferenceEquals(sheet, target)), newName);
            target.Name = newName;
            workbookXml.Save();
        });
    }

    public void MoveWorksheet(
        string workbookPath,
        string worksheetName,
        int newPosition)
    {
        Mutate(workbookPath, workbook =>
        {
            var workbookPart = GetWorkbookPart(workbook);
            var workbookXml = GetWorkbook(workbookPart);
            var sheets = workbookXml.Sheets
                ?? throw new ExcelWorkbookException("Workbook has no worksheet collection.");
            var ordered = sheets.Elements<Sheet>().ToList();
            var sheet = FindSheet(ordered, worksheetName);
            if (newPosition < 0 || newPosition >= ordered.Count)
                throw new ExcelWorkbookException("Worksheet destination position is outside the workbook.");
            ordered.Remove(sheet);
            ordered.Insert(newPosition, sheet);

            foreach (var existing in sheets.Elements<Sheet>().ToArray())
                existing.Remove();

            for (var index = 0; index < ordered.Count; index++)
                sheets.InsertAt(ordered[index], index);

            workbookXml.Save();
        });
    }

    public void SetWorksheetVisibility(
        string workbookPath,
        string worksheetName,
        ExcelWorksheetVisibility visibility)
    {
        Mutate(workbookPath, workbook =>
        {
            var workbookPart = GetWorkbookPart(workbook);
            var workbookXml = GetWorkbook(workbookPart);
            var sheets = workbookXml.Sheets?.Elements<Sheet>().ToArray()
                ?? throw new ExcelWorkbookException("Workbook has no worksheets.");
            var target = FindSheet(sheets, worksheetName);

            if (visibility == ExcelWorksheetVisibility.Visible)
            {
                target.State = SheetStateValues.Visible;
            }
            else
            {
                if (sheets.Count(sheet => sheet.State?.Value is not SheetStateValues.Hidden and not SheetStateValues.VeryHidden) <= 1
                    && target.State?.Value is not SheetStateValues.Hidden and not SheetStateValues.VeryHidden)
                    throw new ExcelWorkbookException("A workbook must retain at least one visible worksheet.");

                target.State = visibility switch
                {
                    ExcelWorksheetVisibility.Hidden => SheetStateValues.Hidden,
                    ExcelWorksheetVisibility.VeryHidden => SheetStateValues.VeryHidden,
                    _ => throw new ExcelWorkbookException("Worksheet visibility value is unsupported.")
                };
            }

            workbookPart.Workbook.Save();
        });
    }

    public void DeleteWorksheet(string workbookPath, string worksheetName)
    {
        Mutate(workbookPath, workbook =>
        {
            var workbookPart = GetWorkbookPart(workbook);
            var workbookXml = GetWorkbook(workbookPart);
            var sheets = workbookXml.Sheets?.Elements<Sheet>().ToArray()
                ?? throw new ExcelWorkbookException("Workbook has no worksheets.");
            if (sheets.Length <= 1)
                throw new ExcelWorkbookException("The final worksheet cannot be deleted.");

            var target = FindSheet(sheets, worksheetName);
            var relationshipId = target.Id?.Value
                ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.");
            var targetPart = workbookPart.GetPartById(relationshipId) as WorksheetPart
                ?? throw new ExcelWorkbookException("Worksheet relationship does not resolve to a worksheet part.");

            EnsureNoFormulaReferences(workbookPart, worksheetName, targetPart);
            if (targetPart.Parts.Any() || targetPart.ExternalRelationships.Any())
                throw new ExcelWorkbookException(
                    "Worksheet deletion is blocked because the sheet owns related package parts or external relationships.");

            var targetIndex = Array.IndexOf(sheets, target);
            target.Remove();
            workbookPart.DeletePart(targetPart);

            UpdateActiveTab(workbookPart.Workbook, sheets.Length, targetIndex);
            workbookPart.Workbook.Save();
        });
    }

    public IReadOnlyList<ExcelWorksheetInfo> ListWorksheets(string workbookPath)
    {
        var fullPath = NormalizeExisting(workbookPath);
        try
        {
            using var document = SpreadsheetDocument.Open(
                fullPath,
                false,
                new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
            var workbookPart = document.WorkbookPart
                ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var workbookXml = GetWorkbook(workbookPart);
            var sheets = workbookXml.Sheets?.Elements<Sheet>().ToArray()
                ?? throw new ExcelWorkbookException("Workbook has no worksheets.");

            return sheets.Select((sheet, index) =>
            {
                var name = sheet.Name?.Value
                    ?? throw new ExcelWorkbookException("Worksheet name is missing.");
                var relation = sheet.Id?.Value
                    ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.");
                var part = workbookPart.GetPartById(relation) as WorksheetPart
                    ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");

                return new ExcelWorksheetInfo(
                    name,
                    sheet.SheetId?.Value ?? 0U,
                    index,
                    sheet.State?.Value.ToString() ?? "Visible",
                    part.Worksheet?.SheetDimension?.Reference?.Value);
            }).ToArray();
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or InvalidOperationException
            or ArgumentException)
        {
            throw new ExcelWorkbookException("Worksheet inventory could not be read.", exception);
        }
    }

    private void Mutate(string workbookPath, Action<SpreadsheetDocument> mutation)
    {
        var originalPath = NormalizeExisting(workbookPath);
        var temporaryPath = TemporaryPath(originalPath);
        try
        {
            File.Copy(originalPath, temporaryPath, overwrite: false);
            using (var document = SpreadsheetDocument.Open(
                temporaryPath,
                true,
                new OpenSettings
                {
                    AutoSave = false,
                    MaxCharactersInPart = MaximumXmlCharacters
                }))
            {
                _ = GetWorkbookPart(document);
                mutation(document);
            }

            var errors = workbookService.Validate(temporaryPath);
            if (errors.Count > 0)
                throw new ExcelWorkbookException(
                    "Workbook structure change failed Open XML validation: "
                    + string.Join(" | ", errors.Take(10)));

            File.Move(temporaryPath, originalPath, overwrite: true);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or InvalidOperationException
            or ArgumentException
            or OverflowException)
        {
            throw new ExcelWorkbookException(
                "Workbook structure operation failed; the original workbook was not replaced.",
                exception);
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static WorkbookPart GetWorkbookPart(SpreadsheetDocument document) =>
        document.WorkbookPart
        ?? throw new ExcelWorkbookException("Workbook part is missing.");

    private static Workbook GetWorkbook(WorkbookPart workbookPart) =>
        workbookPart.Workbook
        ?? throw new ExcelWorkbookException("Workbook XML is missing.");

    private static Sheet FindSheet(IEnumerable<Sheet> sheets, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ExcelWorkbookException("Worksheet name is required.");
        return sheets.SingleOrDefault(sheet =>
                string.Equals(sheet.Name?.Value, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ExcelWorkbookException($"Worksheet '{name}' was not found.");
    }

    private static void EnsureNameIsUnique(IEnumerable<Sheet> sheets, string name)
    {
        if (sheets.Any(sheet =>
            string.Equals(sheet.Name?.Value, name, StringComparison.OrdinalIgnoreCase)))
            throw new ExcelWorkbookException($"Worksheet name '{name}' is already in use.");
    }

    private static void EnsureNoFormulaReferences(
        WorkbookPart workbookPart,
        string worksheetName,
        WorksheetPart targetPart)
    {
        var quotedReference = "'" + worksheetName.Replace("'", "''", StringComparison.Ordinal) + "'!";
        var unquotedReference = worksheetName + "!";
        foreach (var worksheetPart in workbookPart.WorksheetParts)
        {
            if (ReferenceEquals(worksheetPart, targetPart))
                continue;

            foreach (var formula in worksheetPart.Worksheet?.Descendants<CellFormula>() ?? [])
            {
                var formulaText = formula.Text ?? string.Empty;
                if (formulaText.Contains(quotedReference, StringComparison.OrdinalIgnoreCase)
                    || formulaText.Contains(unquotedReference, StringComparison.OrdinalIgnoreCase))
                    throw new ExcelWorkbookException(
                        $"Worksheet deletion is blocked because another formula refers to '{worksheetName}'.");
            }
        }

        foreach (var definedName in GetWorkbook(workbookPart).DefinedNames?.Elements<DefinedName>() ?? [])
        {
            var formulaText = definedName.Text ?? string.Empty;
            if (formulaText.Contains(quotedReference, StringComparison.OrdinalIgnoreCase)
                || formulaText.Contains(unquotedReference, StringComparison.OrdinalIgnoreCase))
                throw new ExcelWorkbookException(
                    $"Worksheet deletion is blocked because a defined name refers to '{worksheetName}'.");
        }
    }

    private static void UpdateActiveTab(Workbook workbook, int previousCount, int removedIndex)
    {
        foreach (var view in workbook.BookViews?.Elements<WorkbookView>() ?? [])
        {
            var activeTab = (int)(view.ActiveTab?.Value ?? 0U);
            if (activeTab == removedIndex)
                view.ActiveTab = (uint)Math.Min(removedIndex, previousCount - 2);
            else if (activeTab > removedIndex)
                view.ActiveTab = (uint)(activeTab - 1);
        }
    }

    private static void ValidateWorksheetName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || name.Length > 31
            || name.Any(char.IsControl)
            || name.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) >= 0
            || name[0] == '\''
            || name[^1] == '\'')
            throw new ExcelWorkbookException(
                "Worksheet names must be 1–31 characters and cannot contain []:*?/\\ or begin/end with an apostrophe.");
    }

    private static string NormalizeExisting(string path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ExcelWorkbookException("Only .xlsx workbooks are supported by this structure service.");

        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new ExcelWorkbookException("Workbook does not exist.");
        if (new FileInfo(fullPath).Length > MaximumWorkbookBytes)
            throw new ExcelWorkbookException("Workbook exceeds the 32 MiB size limit.");
        return fullPath;
    }

    private const long MaximumWorkbookBytes = 32L * 1024 * 1024;

    private static string TemporaryPath(string path) =>
        Path.Combine(
            Path.GetDirectoryName(path)!,
            "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp.xlsx");
}
