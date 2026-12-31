using System.Globalization;
using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;

namespace PersonalOfficeSuite.Excel;

/// <summary>
/// Initial XLSX package engine. It writes and reads literal cell values and stores formulas.
/// Formula evaluation is deliberately not claimed by this package adapter.
/// </summary>
public sealed class ExcelWorkbookService
{
    private const long MaximumWorkbookBytes = 32L * 1024 * 1024;
    private const int MaximumWorksheets = 128;
    private const int MaximumRows = 1_048_576;
    private const int MaximumColumns = 16_384;
    private const int MaximumCellTextLength = 32_767;

    public void Create(string path, string worksheetName = "Sheet1", bool overwrite = false)
    {
        var destination = NormalizeDestination(path);
        ValidateWorksheetName(worksheetName);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (File.Exists(destination) && !overwrite)
            throw new ExcelWorkbookException("Destination exists; set overwrite=true to replace it.");

        var temporary = TemporaryPath(destination);
        try
        {
            using (var document = SpreadsheetDocument.Create(temporary, SpreadsheetDocumentType.Workbook))
            {
                var workbookPart = document.AddWorkbookPart();
                workbookPart.Workbook = new Workbook();
                var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
                worksheetPart.Worksheet = new Worksheet(new SheetData());
                var sheets = workbookPart.Workbook.AppendChild(new Sheets());
                sheets.Append(new Sheet
                {
                    Id = workbookPart.GetIdOfPart(worksheetPart),
                    SheetId = 1U,
                    Name = worksheetName
                });
                workbookPart.Workbook.Save();
            }
            Validate(temporary);
            File.Move(temporary, destination, overwrite);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenXmlPackageException or ArgumentException)
        {
            throw new ExcelWorkbookException("The XLSX workbook could not be created.", ex);
        }
        finally { TryDelete(temporary); }
    }

    public void SetText(string path, string worksheetName, string cellReference, string value)
    {
        if (value is null || value.Length > MaximumCellTextLength || value.Any(char.IsControl))
            throw new ExcelWorkbookException("Cell text is invalid or exceeds 32,767 characters.");
        Mutate(path, worksheetName, cellReference, cell =>
        {
            cell.CellFormula = null;
            cell.CellValue = null;
            cell.DataType = CellValues.InlineString;
            cell.InlineString = new InlineString(new Text(value) { Space = SpaceProcessingModeValues.Preserve });
        });
    }

    public void SetNumber(string path, string worksheetName, string cellReference, double value)
    {
        if (!double.IsFinite(value))
            throw new ExcelWorkbookException("Numeric cell values must be finite.");
        Mutate(path, worksheetName, cellReference, cell =>
        {
            cell.CellFormula = null;
            cell.InlineString = null;
            cell.DataType = CellValues.Number;
            cell.CellValue = new CellValue(value.ToString("R", CultureInfo.InvariantCulture));
        });
    }

    public void SetBoolean(string path, string worksheetName, string cellReference, bool value)
    {
        Mutate(path, worksheetName, cellReference, cell =>
        {
            cell.CellFormula = null;
            cell.InlineString = null;
            cell.DataType = CellValues.Boolean;
            cell.CellValue = new CellValue(value ? "1" : "0");
        });
    }

    public void SetFormula(string path, string worksheetName, string cellReference, string formula)
    {
        if (string.IsNullOrWhiteSpace(formula) || formula.Length > 8193 || formula.Any(char.IsControl))
            throw new ExcelWorkbookException("Formula must be non-empty and bounded to 8,192 expression characters.");
        var normalizedFormula = formula.Trim();
        if (normalizedFormula.StartsWith("=", StringComparison.Ordinal))
            normalizedFormula = normalizedFormula[1..].TrimStart();
        if (normalizedFormula.Length is < 1 or > 8192)
            throw new ExcelWorkbookException("Formula expression must contain 1–8,192 characters after the optional leading '='.");
        Mutate(path, worksheetName, cellReference, cell =>
        {
            cell.DataType = null;
            cell.InlineString = null;
            cell.CellValue = null;
            cell.CellFormula = new CellFormula(normalizedFormula);
        });
    }

    public ExcelRecalculationSummary RecalculateWorksheet(string path, string worksheetName)
    {
        var fullPath = NormalizeExisting(path);
        ValidateWorksheetName(worksheetName);
        var temporary = TemporaryPath(fullPath);
        try
        {
            File.Copy(fullPath, temporary);
            ExcelCalculationResult calculation;
            int formulaCount;

            using (var document = SpreadsheetDocument.Open(temporary, true))
            {
                var workbookPart = document.WorkbookPart
                    ?? throw new ExcelWorkbookException("Workbook part is missing.");
                var workbook = workbookPart.Workbook
                    ?? throw new ExcelWorkbookException("Workbook XML is missing.");
                var sheet = workbook.Sheets?.Elements<Sheet>()
                    .SingleOrDefault(item => string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet was not found.");
                var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!);
                var worksheet = worksheetPart.Worksheet
                    ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
                var cells = worksheet.GetFirstChild<SheetData>()?.Elements<Row>()
                    .SelectMany(row => row.Elements<Cell>()).ToArray() ?? [];
                var sharedStrings = ReadSharedStringItems(workbookPart);

                var literals = new Dictionary<string, ExcelValue>(StringComparer.OrdinalIgnoreCase);
                var formulas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var cell in cells)
                {
                    var reference = cell.CellReference?.Value;
                    if (string.IsNullOrWhiteSpace(reference)) continue;

                    if (cell.CellFormula is not null)
                    {
                        formulas[reference] = cell.CellFormula.Text ?? string.Empty;
                    }
                    else
                    {
                        literals[reference] = ReadCellValue(cell, sharedStrings);
                    }
                }

                formulaCount = formulas.Count;
                var engine = new ExcelFormulaEngine();
                calculation = engine.CalculateWorkbook(literals, formulas);

                foreach (var pair in formulas)
                {
                    var cell = cells.SingleOrDefault(item =>
                        string.Equals(item.CellReference?.Value, pair.Key, StringComparison.OrdinalIgnoreCase));
                    if (cell is null) continue;

                    var calculated = calculation.Values.TryGetValue(pair.Key, out var value)
                        ? value
                        : ExcelValue.Error("#VALUE!");
                    cell.InlineString = null;
                    cell.CellValue = calculated.Kind switch
                    {
                        ExcelValueKind.Number => new CellValue(calculated.Number.ToString("G17", CultureInfo.InvariantCulture)),
                        ExcelValueKind.Text => new CellValue(calculated.Text ?? string.Empty),
                        ExcelValueKind.Boolean => new CellValue(calculated.Boolean ? "1" : "0"),
                        ExcelValueKind.Error => new CellValue(calculated.ErrorCode),
                        _ => null
                    };
                    cell.DataType = calculated.Kind switch
                    {
                        ExcelValueKind.Text => CellValues.String,
                        ExcelValueKind.Boolean => CellValues.Boolean,
                        ExcelValueKind.Error => CellValues.Error,
                        _ => null
                    };
                }

                worksheet.Save();
            }

            var validationErrors = Validate(temporary);
            if (validationErrors.Count > 0)
            {
                throw new ExcelWorkbookException(
                    "Recalculated workbook failed Open XML validation: "
                    + string.Join(" | ", validationErrors.Take(10)));
            }

            File.Move(temporary, fullPath, true);
            var errorCount = calculation.Values.Values.Count(value => value.IsError);
            return new ExcelRecalculationSummary(
                formulaCount,
                errorCount,
                calculation.CircularReferences,
                calculation.EvaluationOrder);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (ExcelFormulaException ex)
        {
            throw new ExcelWorkbookException("Formula parsing or calculation failed; the original workbook was not replaced.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException)
        {
            throw new ExcelWorkbookException("Worksheet recalculation failed; the original workbook was not replaced.", ex);
        }
        finally { TryDelete(temporary); }
    }

    private static IReadOnlyList<SharedStringItem> ReadSharedStringItems(WorkbookPart workbookPart) =>
        workbookPart.SharedStringTablePart?.SharedStringTable?
            .Elements<SharedStringItem>().ToArray() ?? [];

    private static string? ReadCellSnapshotValue(
        Cell cell,
        IReadOnlyList<SharedStringItem> sharedStrings)
    {
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            return ReadSharedString(cell.CellValue?.Text, sharedStrings).ToInvariantString();
        }

        // Preserve the original snapshot contract for all non-shared-string cells:
        // Boolean values remain "1"/"0", numeric/formula cached values retain their
        // exact OOXML lexical representation, and inline text remains its authored text.
        return cell.InlineString?.InnerText ?? cell.CellValue?.Text;
    }

    private static ExcelValue ReadCellValue(Cell cell, IReadOnlyList<SharedStringItem> sharedStrings)
    {
        var raw = cell.CellValue?.Text;
        var dataType = cell.DataType?.Value;
        if (dataType == CellValues.InlineString)
            return ExcelValue.FromText(cell.InlineString?.InnerText ?? string.Empty);
        if (dataType == CellValues.SharedString)
            return ReadSharedString(raw, sharedStrings);
        if (dataType == CellValues.String || dataType == CellValues.Date)
            return ExcelValue.FromText(raw ?? string.Empty);
        if (dataType == CellValues.Boolean)
            return ExcelValue.FromBoolean(raw is "1" or "true" or "TRUE");
        if (dataType == CellValues.Error)
            return ExcelValue.Error(raw ?? "#VALUE!");

        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number)
                ? ExcelValue.FromNumber(number)
                : ExcelValue.Blank;
    }

    private static ExcelValue ReadSharedString(string? raw, IReadOnlyList<SharedStringItem> sharedStrings)
    {
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            || index < 0)
            return ExcelValue.Error("#VALUE!");
        if (index >= sharedStrings.Count)
            return ExcelValue.Error("#REF!");

        var builder = new StringBuilder();
        foreach (var child in sharedStrings[index].ChildElements)
        {
            if (child is Text text)
            {
                builder.Append(text.Text);
            }
            else if (child is Run run)
            {
                foreach (var runText in run.Elements<Text>())
                    builder.Append(runText.Text);
            }
        }

        return ExcelValue.FromText(builder.ToString());
    }

    public IReadOnlyList<ExcelCellSnapshot> ReadCells(string path, string worksheetName)
    {
        var fullPath = NormalizeExisting(path);
        try
        {
            using var document = SpreadsheetDocument.Open(fullPath, false);
            var workbook = document.WorkbookPart?.Workbook
                ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var sheet = workbook.Sheets?.Elements<Sheet>()
                .SingleOrDefault(item => string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                ?? throw new ExcelWorkbookException("Worksheet was not found.");
            var workbookPart = document.WorkbookPart!;
            var worksheet = (WorksheetPart)workbookPart.GetPartById(sheet.Id!);
            var sharedStrings = ReadSharedStringItems(workbookPart);
            return worksheet.Worksheet?.GetFirstChild<SheetData>()?.Elements<Row>()
                .SelectMany(row => row.Elements<Cell>())
                .Select(cell => new ExcelCellSnapshot(
                    cell.CellReference?.Value ?? string.Empty,
                    cell.DataType?.Value.ToString() ?? (cell.CellFormula is null ? "Number" : "Formula"),
                    cell.CellFormula?.Text,
                    ReadCellSnapshotValue(cell, sharedStrings)))
                .ToArray() ?? Array.Empty<ExcelCellSnapshot>();
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException)
        {
            throw new ExcelWorkbookException("The XLSX workbook could not be read.", ex);
        }
    }

    public IReadOnlyList<string> Validate(string path)
    {
        var fullPath = NormalizeExisting(path);
        if (new FileInfo(fullPath).Length > MaximumWorkbookBytes)
            throw new ExcelWorkbookException("Workbook exceeds the 32 MiB input limit.");
        try
        {
            using var document = SpreadsheetDocument.Open(fullPath, false);
            var workbook = document.WorkbookPart?.Workbook
                ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var sheets = workbook.Sheets?.Elements<Sheet>().ToArray() ?? [];
            if (sheets.Length is < 1 or > MaximumWorksheets)
                throw new ExcelWorkbookException("Workbook must contain between 1 and 128 worksheets.");
            if (sheets.Select(sheet => sheet.Name?.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count() != sheets.Length)
                throw new ExcelWorkbookException("Worksheet names must be unique without regard to case.");
            foreach (var sheet in sheets)
            {
                if (sheet.Id?.Value is null || !document.WorkbookPart!.Parts.Any(part => part.RelationshipId == sheet.Id.Value))
                    throw new ExcelWorkbookException("Worksheet relationship is invalid.");
                ValidateWorksheetName(sheet.Name?.Value ?? string.Empty);
            }
            var errors = new OpenXmlValidator().Validate(document).Take(20)
                .Select(error => error.Description ?? "Unknown Open XML validation error.").ToArray();
            return errors;
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenXmlPackageException)
        {
            throw new ExcelWorkbookException("The XLSX package is invalid.", ex);
        }
    }

    private void Mutate(string path, string worksheetName, string reference, Action<Cell> update)
    {
        var fullPath = NormalizeExisting(path);
        ValidateWorksheetName(worksheetName);
        var (rowIndex, columnIndex) = ParseCellReference(reference);
        var temporary = TemporaryPath(fullPath);
        try
        {
            File.Copy(fullPath, temporary);
            using (var document = SpreadsheetDocument.Open(temporary, true))
            {
                var workbook = document.WorkbookPart?.Workbook
                    ?? throw new ExcelWorkbookException("Workbook part is missing.");
                var sheet = workbook.Sheets?.Elements<Sheet>()
                    .SingleOrDefault(item => string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet was not found.");
                var worksheetPart = (WorksheetPart)document.WorkbookPart!.GetPartById(sheet.Id!);
                var worksheet = worksheetPart.Worksheet
                    ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
                var data = worksheet.GetFirstChild<SheetData>()
                    ?? worksheetPart.Worksheet.AppendChild(new SheetData());
                var row = data.Elements<Row>().SingleOrDefault(item => item.RowIndex?.Value == rowIndex)
                    ?? data.AppendChild(new Row { RowIndex = rowIndex });
                var cell = row.Elements<Cell>().SingleOrDefault(item => item.CellReference?.Value == reference)
                    ?? row.AppendChild(new Cell { CellReference = reference });
                update(cell);
                worksheet.Save();
            }
            var errors = Validate(temporary);
            if (errors.Count > 0)
                throw new ExcelWorkbookException("The edited workbook failed Open XML validation: " + string.Join(" | ", errors.Take(5)));
            File.Move(temporary, fullPath, true);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException)
        {
            throw new ExcelWorkbookException("The XLSX edit failed; the original workbook was not replaced.", ex);
        }
        finally { TryDelete(temporary); }
    }

    private static (uint Row, int Column) ParseCellReference(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 8)
            throw new ExcelWorkbookException("Cell reference is invalid.");
        var split = 0;
        while (split < reference.Length && char.IsAsciiLetter(reference[split])) split++;
        if (split == 0 || split == reference.Length ||
            !uint.TryParse(reference[split..], NumberStyles.None, CultureInfo.InvariantCulture, out var row) ||
            row is < 1 or > MaximumRows)
            throw new ExcelWorkbookException("Cell reference is outside worksheet bounds.");
        var column = 0;
        foreach (var character in reference[..split].ToUpperInvariant())
        {
            if (character is < 'A' or > 'Z') throw new ExcelWorkbookException("Cell reference is invalid.");
            column = checked(column * 26 + character - 'A' + 1);
        }
        if (column > MaximumColumns) throw new ExcelWorkbookException("Cell reference exceeds XFD.");
        return (row, column);
    }

    private static void ValidateWorksheetName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 31 ||
            name.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) >= 0 ||
            name[0] == '\'' || name[^1] == '\'' ||
            name.Any(char.IsControl))
            throw new ExcelWorkbookException("Worksheet names must follow Excel's 31-character naming rules.");
    }

    private static string NormalizeDestination(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ExcelWorkbookException("Only .xlsx destinations are supported by this engine slice.");
        return Path.GetFullPath(path);
    }

    private static string NormalizeExisting(string path)
    {
        var full = NormalizeDestination(path);
        if (!File.Exists(full)) throw new ExcelWorkbookException("Workbook does not exist.");
        if (new FileInfo(full).Length > MaximumWorkbookBytes) throw new ExcelWorkbookException("Workbook exceeds the 32 MiB input limit.");
        ValidateArchiveSafety(full);
        return full;
    }

    private static void ValidateArchiveSafety(string path)
    {
        const long maximumExpandedBytes = 128L * 1024 * 1024;
        const int maximumEntries = 4096;
        const long maximumXmlPartBytes = 8L * 1024 * 1024;
        const double maximumCompressionRatio = 200d;

        try
        {
            using var archive = ZipFile.OpenRead(path);
            if (archive.Entries.Count is < 2 or > maximumEntries)
                throw new ExcelWorkbookException("The XLSX archive has an invalid entry count.");

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long expandedBytes = 0;
            var hasContentTypes = false;
            var hasRootRelationships = false;
            var contentTypes = new StringBuilder();

            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                if (string.IsNullOrWhiteSpace(name) || name.Contains('\\'))
                    throw new ExcelWorkbookException("The XLSX archive contains an invalid part name.");
                if (name.StartsWith("/", StringComparison.Ordinal)
                    || name.StartsWith("\\\\", StringComparison.Ordinal)
                    || (name.Length >= 2 && char.IsAsciiLetter(name[0]) && name[1] == ':')
                    || name.Split('/').Any(segment => segment is "." or ".."))
                    throw new ExcelWorkbookException("The XLSX archive contains an absolute or traversal part path.");
                if (!names.Add(name))
                    throw new ExcelWorkbookException("The XLSX archive contains duplicate part names.");

                expandedBytes = checked(expandedBytes + entry.Length);
                if (expandedBytes > maximumExpandedBytes)
                    throw new ExcelWorkbookException("The XLSX archive exceeds the 128 MiB expanded-size limit.");
                if ((name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                    && entry.Length > maximumXmlPartBytes)
                    throw new ExcelWorkbookException("An XLSX XML part exceeds the 8 MiB parser limit.");

                if (entry.Length > 4096)
                {
                    if (entry.CompressedLength <= 0
                        || (double)entry.Length / entry.CompressedLength > maximumCompressionRatio)
                        throw new ExcelWorkbookException("The XLSX archive contains an excessive compression ratio.");
                }

                if (string.Equals(name, "[Content_Types].xml", StringComparison.Ordinal))
                {
                    hasContentTypes = true;
                    using var stream = entry.Open();
                    using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: false);
                    contentTypes.Append(reader.ReadToEnd());
                }

                if (string.Equals(name, "_rels/.rels", StringComparison.Ordinal))
                    hasRootRelationships = true;

                if (name.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase))
                    throw new ExcelWorkbookException("Macro-enabled workbook content is not supported by the XLSX engine.");
            }

            if (!hasContentTypes || !hasRootRelationships)
                throw new ExcelWorkbookException("The XLSX package is missing required OPC package parts.");
            if (contentTypes.ToString().Contains("macroEnabled", StringComparison.OrdinalIgnoreCase)
                || contentTypes.ToString().Contains("vbaProject", StringComparison.OrdinalIgnoreCase))
                throw new ExcelWorkbookException("Macro-enabled workbook content types are not supported.");
        }
        catch (ExcelWorkbookException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            throw new ExcelWorkbookException("The XLSX ZIP package is malformed or unsafe.", ex);
        }
    }

    private static string TemporaryPath(string path) =>
        Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp.xlsx");

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public sealed record ExcelCellSnapshot(string Reference, string Type, string? Formula, string? Value);

public sealed record ExcelRecalculationSummary(
    int FormulaCount,
    int ErrorCount,
    IReadOnlyList<string> CircularReferences,
    IReadOnlyList<string> EvaluationOrder);

public sealed class ExcelWorkbookException : Exception
{
    public ExcelWorkbookException(string message) : base(message) { }
    public ExcelWorkbookException(string message, Exception innerException) : base(message, innerException) { }
}
