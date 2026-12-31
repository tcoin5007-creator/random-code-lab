using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace PersonalOfficeSuite.Excel;

public enum ExcelDataValidationType { List, Whole, Decimal, Date, Time, TextLength, Custom }
public enum ExcelDataValidationOperator { Between, NotBetween, Equal, NotEqual, GreaterThan, LessThan, GreaterThanOrEqual, LessThanOrEqual }
public enum ExcelDataValidationErrorStyle { Stop, Warning, Information }

public sealed record ExcelDataValidationDefinition(
    ExcelDataValidationType Type,
    string Formula1,
    string? Formula2 = null,
    ExcelDataValidationOperator? Operator = null,
    bool AllowBlank = true,
    bool ShowErrorMessage = true,
    string? ErrorTitle = null,
    string? ErrorMessage = null,
    ExcelDataValidationErrorStyle ErrorStyle = ExcelDataValidationErrorStyle.Stop,
    bool ShowInputMessage = false,
    string? InputTitle = null,
    string? InputMessage = null);

public sealed record ExcelDataValidationSnapshot(
    string Range,
    string Type,
    string? Operator,
    string Formula1,
    string? Formula2,
    bool AllowBlank,
    bool ShowErrorMessage,
    string? ErrorTitle,
    string? ErrorMessage,
    string? ErrorStyle,
    bool ShowInputMessage,
    string? InputTitle,
    string? InputMessage);

/// <summary>Creates and inspects bounded SpreadsheetML data-validation rules.</summary>
public sealed class ExcelDataValidationService
{
    private const int MaximumFormulaLength = 255;
    private const long MaximumValidatedCells = 100_000;
    private const long MaximumXmlCharacters = 8_000_000;
    private readonly ExcelWorkbookService workbookService = new();

    public void SetValidation(
        string workbookPath,
        string worksheetName,
        string range,
        ExcelDataValidationDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var normalizedRange = NormalizeRange(range);
        ValidateDefinition(definition);
        var source = NormalizeExisting(workbookPath);
        ValidateSource(source);
        var temporary = TemporaryPath(source);
        try
        {
            File.Copy(source, temporary);
            using (var document = SpreadsheetDocument.Open(temporary, true, new OpenSettings { AutoSave = false, MaxCharactersInPart = MaximumXmlCharacters }))
            {
                var workbookPart = document.WorkbookPart ?? throw new ExcelWorkbookException("Workbook part is missing.");
                var workbook = workbookPart.Workbook ?? throw new ExcelWorkbookException("Workbook XML is missing.");
                var sheet = workbook.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
                    string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet was not found.");
                var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                    ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                    ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
                var worksheet = worksheetPart.Worksheet ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
                var validations = worksheet.Elements<DataValidations>().FirstOrDefault();
                if (validations is null)
                {
                    validations = new DataValidations();
                    InsertInWorksheetOrder(worksheet, validations);
                }

                var existingValidations = validations.Elements<DataValidation>().ToArray();
                foreach (var existing in existingValidations.Where(item =>
                    string.Equals(item.SequenceOfReferences?.InnerText, normalizedRange, StringComparison.OrdinalIgnoreCase)).ToArray())
                    existing.Remove();

                foreach (var existing in validations.Elements<DataValidation>())
                {
                    var existingRanges = (existing.SequenceOfReferences?.InnerText ?? string.Empty)
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (existingRanges.Any(existingRange => RangesOverlap(existingRange, normalizedRange)))
                        throw new ExcelWorkbookException(
                            "The target range overlaps an existing data validation. Remove or replace that rule explicitly first.");
                }

                var validation = new DataValidation
                {
                    Type = MapType(definition.Type),
                    Operator = definition.Operator is null ? null : MapOperator(definition.Operator.Value),
                    AllowBlank = definition.AllowBlank,
                    ShowErrorMessage = definition.ShowErrorMessage,
                    ErrorTitle = definition.ErrorTitle,
                    Error = definition.ErrorMessage,
                    ErrorStyle = MapErrorStyle(definition.ErrorStyle),
                    ShowInputMessage = definition.ShowInputMessage,
                    PromptTitle = definition.InputTitle,
                    Prompt = definition.InputMessage,
                    SequenceOfReferences = new ListValue<StringValue> { InnerText = normalizedRange }
                };
                validation.Append(new Formula1(NormalizeFormula(definition.Formula1)));
                if (definition.Formula2 is not null)
                    validation.Append(new Formula2(NormalizeFormula(definition.Formula2)));
                validations.Append(validation);
                validations.Count = (uint)validations.Elements<DataValidation>().Count();
                worksheet.Save();
            }

            ValidateAfterMutation(temporary);
            File.Move(temporary, source, overwrite: true);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new ExcelWorkbookException("Data validation mutation failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public int RemoveValidation(string workbookPath, string worksheetName, string range)
    {
        var normalizedRange = NormalizeRange(range);
        var source = NormalizeExisting(workbookPath);
        ValidateSource(source);
        var temporary = TemporaryPath(source);
        try
        {
            File.Copy(source, temporary);
            var removed = 0;
            using (var document = SpreadsheetDocument.Open(temporary, true, new OpenSettings { AutoSave = false, MaxCharactersInPart = MaximumXmlCharacters }))
            {
                var workbookPart = document.WorkbookPart ?? throw new ExcelWorkbookException("Workbook part is missing.");
                var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
                    string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet was not found.");
                var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                    ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                    ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
                var worksheet = worksheetPart.Worksheet ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
                var validations = worksheet.Elements<DataValidations>().FirstOrDefault();
                if (validations is not null)
                {
                    foreach (var existing in validations.Elements<DataValidation>().Where(item =>
                        string.Equals(item.SequenceOfReferences?.InnerText, normalizedRange, StringComparison.OrdinalIgnoreCase)).ToArray())
                    {
                        existing.Remove();
                        removed++;
                    }
                    validations.Count = (uint)validations.Elements<DataValidation>().Count();
                    if (!validations.Elements<DataValidation>().Any()) validations.Remove();
                    worksheet.Save();
                }
            }
            ValidateAfterMutation(temporary);
            File.Move(temporary, source, overwrite: true);
            return removed;
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new ExcelWorkbookException("Data validation removal failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public IReadOnlyList<ExcelDataValidationSnapshot> ListValidations(string workbookPath, string worksheetName)
    {
        var source = NormalizeExisting(workbookPath);
        ValidateSource(source);
        try
        {
            using var document = SpreadsheetDocument.Open(source, false, new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
            var workbookPart = document.WorkbookPart ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
                string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                ?? throw new ExcelWorkbookException("Worksheet was not found.");
            var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
            var worksheet = worksheetPart.Worksheet ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
            return worksheet.Elements<DataValidations>().FirstOrDefault()?.Elements<DataValidation>().Select(validation => new ExcelDataValidationSnapshot(
                validation.SequenceOfReferences?.InnerText ?? string.Empty,
                NormalizeToken(validation.Type?.InnerText) ?? "None",
                NormalizeToken(validation.Operator?.InnerText),
                validation.Formula1?.Text ?? string.Empty,
                validation.Formula2?.Text,
                validation.AllowBlank?.Value ?? false,
                validation.ShowErrorMessage?.Value ?? false,
                validation.ErrorTitle?.Value,
                validation.Error?.Value,
                NormalizeToken(validation.ErrorStyle?.InnerText),
                validation.ShowInputMessage?.Value ?? false,
                validation.PromptTitle?.Value,
                validation.Prompt?.Value)).ToArray() ?? [];
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException or ArgumentException)
        {
            throw new ExcelWorkbookException("Data validation inventory failed.", exception);
        }
    }

    private static void ValidateDefinition(ExcelDataValidationDefinition definition)
    {
        var formula1 = NormalizeFormula(definition.Formula1 ?? string.Empty);
        if (formula1.Length is < 1 or > MaximumFormulaLength)
            throw new ExcelWorkbookException("Data validation Formula1 is required and must be 1–255 characters after an optional leading equals sign.");
        if (definition.Formula2 is not null && NormalizeFormula(definition.Formula2).Length is < 1 or > MaximumFormulaLength)
            throw new ExcelWorkbookException("Data validation Formula2 must be 1–255 characters after an optional leading equals sign.");
        if (definition.Type is ExcelDataValidationType.List or ExcelDataValidationType.Custom)
        {
            if (definition.Operator is not null || definition.Formula2 is not null)
                throw new ExcelWorkbookException("List and custom validations do not accept an operator or Formula2 in this release.");
        }
        else if (definition.Operator is null)
        {
            throw new ExcelWorkbookException("Whole, decimal, date, time and text-length validations require an operator.");
        }
        else if (definition.Operator is ExcelDataValidationOperator.Between or ExcelDataValidationOperator.NotBetween)
        {
            if (string.IsNullOrWhiteSpace(definition.Formula2))
                throw new ExcelWorkbookException("Between and NotBetween validations require Formula2.");
        }
        else if (definition.Formula2 is not null)
        {
            throw new ExcelWorkbookException("Formula2 is accepted only for Between and NotBetween operators.");
        }
        if (definition.ErrorTitle?.Length > 32 || definition.InputTitle?.Length > 32
            || definition.ErrorMessage?.Length > 225 || definition.InputMessage?.Length > 255
            || definition.ErrorTitle?.Any(char.IsControl) == true || definition.InputTitle?.Any(char.IsControl) == true
            || definition.ErrorMessage?.Any(char.IsControl) == true || definition.InputMessage?.Any(char.IsControl) == true)
            throw new ExcelWorkbookException("Validation prompt/error text exceeds Excel's supported limits or contains control characters.");
    }

    private static string NormalizeFormula(string formula)
    {
        if (formula.Any(char.IsControl)) throw new ExcelWorkbookException("Data validation formula contains control characters.");
        var normalized = formula.Trim();
        return normalized.StartsWith("=", StringComparison.Ordinal) ? normalized[1..] : normalized;
    }

    private static string? NormalizeToken(string? value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return char.ToUpperInvariant(value[0]) + value[1..];
    }

    private static DataValidationValues MapType(ExcelDataValidationType type) => type switch
    {
        ExcelDataValidationType.List => DataValidationValues.List,
        ExcelDataValidationType.Whole => DataValidationValues.Whole,
        ExcelDataValidationType.Decimal => DataValidationValues.Decimal,
        ExcelDataValidationType.Date => DataValidationValues.Date,
        ExcelDataValidationType.Time => DataValidationValues.Time,
        ExcelDataValidationType.TextLength => DataValidationValues.TextLength,
        ExcelDataValidationType.Custom => DataValidationValues.Custom,
        _ => throw new ExcelWorkbookException("Unsupported data validation type.")
    };

    private static DataValidationOperatorValues MapOperator(ExcelDataValidationOperator op) => op switch
    {
        ExcelDataValidationOperator.Between => DataValidationOperatorValues.Between,
        ExcelDataValidationOperator.NotBetween => DataValidationOperatorValues.NotBetween,
        ExcelDataValidationOperator.Equal => DataValidationOperatorValues.Equal,
        ExcelDataValidationOperator.NotEqual => DataValidationOperatorValues.NotEqual,
        ExcelDataValidationOperator.GreaterThan => DataValidationOperatorValues.GreaterThan,
        ExcelDataValidationOperator.LessThan => DataValidationOperatorValues.LessThan,
        ExcelDataValidationOperator.GreaterThanOrEqual => DataValidationOperatorValues.GreaterThanOrEqual,
        ExcelDataValidationOperator.LessThanOrEqual => DataValidationOperatorValues.LessThanOrEqual,
        _ => throw new ExcelWorkbookException("Unsupported data validation operator.")
    };

    private static DataValidationErrorStyleValues MapErrorStyle(ExcelDataValidationErrorStyle style) => style switch
    {
        ExcelDataValidationErrorStyle.Stop => DataValidationErrorStyleValues.Stop,
        ExcelDataValidationErrorStyle.Warning => DataValidationErrorStyleValues.Warning,
        ExcelDataValidationErrorStyle.Information => DataValidationErrorStyleValues.Information,
        _ => throw new ExcelWorkbookException("Unsupported data validation error style.")
    };

    private static string NormalizeRange(string range)
    {
        if (string.IsNullOrWhiteSpace(range) || range.Length > 64)
            throw new ExcelWorkbookException("Data validation range is invalid.");
        var parts = range.Split(':');
        if (parts.Length is < 1 or > 2) throw new ExcelWorkbookException("Only one rectangular A1 range is supported.");
        var first = ParseReference(parts[0]);
        var last = parts.Length == 1 ? first : ParseReference(parts[1]);
        var minRow = Math.Min(first.Row, last.Row);
        var maxRow = Math.Max(first.Row, last.Row);
        var minColumn = Math.Min(first.Column, last.Column);
        var maxColumn = Math.Max(first.Column, last.Column);
        var count = (long)(maxRow - minRow + 1) * (maxColumn - minColumn + 1);
        if (count > MaximumValidatedCells) throw new ExcelWorkbookException("A data validation may target at most 100,000 cells.");
        var firstReference = FormatReference(minColumn, minRow);
        var lastReference = FormatReference(maxColumn, maxRow);
        return firstReference == lastReference ? firstReference : firstReference + ":" + lastReference;
    }

    private static (int Column, int Row, string Reference) ParseReference(string reference)
    {
        var match = Regex.Match(reference.Trim(), "^\\$?([A-Za-z]{1,3})\\$?([1-9][0-9]{0,6})$", RegexOptions.CultureInvariant);
        if (!match.Success) throw new ExcelWorkbookException("Data validation range must use A1 cell references.");
        var column = 0;
        foreach (var letter in match.Groups[1].Value.ToUpperInvariant())
            column = checked(column * 26 + letter - 'A' + 1);
        if (column is < 1 or > 16_384
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            || row is < 1 or > 1_048_576)
            throw new ExcelWorkbookException("Data validation reference is outside the Excel grid.");
        return (column, row, FormatReference(column, row));
    }

    private static bool RangesOverlap(string left, string right)
    {
        var leftParts = left.Split(':');
        var rightParts = right.Split(':');
        var leftStart = ParseReference(leftParts[0]);
        var leftEnd = ParseReference(leftParts.Length == 1 ? leftParts[0] : leftParts[1]);
        var rightStart = ParseReference(rightParts[0]);
        var rightEnd = ParseReference(rightParts.Length == 1 ? rightParts[0] : rightParts[1]);
        return Math.Max(leftStart.Row, leftEnd.Row) >= Math.Min(rightStart.Row, rightEnd.Row)
            && Math.Max(rightStart.Row, rightEnd.Row) >= Math.Min(leftStart.Row, leftEnd.Row)
            && Math.Max(leftStart.Column, leftEnd.Column) >= Math.Min(rightStart.Column, rightEnd.Column)
            && Math.Max(rightStart.Column, rightEnd.Column) >= Math.Min(leftStart.Column, leftEnd.Column);
    }

    private static string FormatReference(int column, int row)
    {
        var letters = new System.Text.StringBuilder();
        while (column > 0)
        {
            column--;
            letters.Insert(0, (char)('A' + column % 26));
            column /= 26;
        }
        return letters.Append(row.ToString(CultureInfo.InvariantCulture)).ToString();
    }

    private static void InsertInWorksheetOrder(Worksheet worksheet, DataValidations validations)
    {
        // DataValidations is ordered before hyperlinks and the remaining worksheet tail elements.
        // Use XML local names because the pinned Open XML SDK does not expose every worksheet child
        // through generated strongly-typed convenience properties.
        var following = worksheet.ChildElements.FirstOrDefault(child => child.LocalName is
            "hyperlinks" or "printOptions" or "pageMargins" or "pageSetup" or "headerFooter"
            or "rowBreaks" or "colBreaks" or "customProperties" or "cellWatches"
            or "ignoredErrors" or "smartTags" or "drawing" or "legacyDrawing"
            or "legacyDrawingHF" or "picture" or "oleObjects" or "controls"
            or "webPublishItems" or "tableParts" or "extLst");
        if (following is null) worksheet.Append(validations);
        else worksheet.InsertBefore(validations, following);
    }

    private void ValidateSource(string path)
    {
        var errors = workbookService.Validate(path);
        if (errors.Count > 0)
            throw new ExcelWorkbookException("Source workbook failed package validation: " + string.Join(" | ", errors.Take(10)));
    }

    private void ValidateAfterMutation(string path)
    {
        var errors = workbookService.Validate(path);
        if (errors.Count > 0)
            throw new ExcelWorkbookException("Workbook failed Open XML validation after data validation update: " + string.Join(" | ", errors.Take(10)));
    }

    private static string NormalizeExisting(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ExcelWorkbookException("Only .xlsx workbooks are supported.");
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new ExcelWorkbookException("Workbook does not exist.");
        if (new FileInfo(full).Length > 32L * 1024 * 1024) throw new ExcelWorkbookException("Workbook exceeds the 32 MiB limit.");
        return full;
    }

    private static string TemporaryPath(string path) => Path.Combine(Path.GetDirectoryName(path)!,
        "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp.xlsx");

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}