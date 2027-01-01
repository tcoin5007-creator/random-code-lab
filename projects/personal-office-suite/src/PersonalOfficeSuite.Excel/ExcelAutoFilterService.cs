using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace PersonalOfficeSuite.Excel;

public sealed record ExcelFilterColumnSnapshot(
    int ColumnIndex,
    IReadOnlyList<string> Values,
    bool IncludesBlanks);

public sealed record ExcelAutoFilterSnapshot(
    string WorksheetName,
    string Range,
    string? TableName,
    IReadOnlyList<ExcelFilterColumnSnapshot> Columns);

/// <summary>
/// Stores bounded SpreadsheetML AutoFilter ranges and exact-value filter criteria.
/// It records filter metadata; it does not evaluate formulas or recalculate hidden rows.
/// </summary>
public sealed class ExcelAutoFilterService
{
    private const int MaximumFilterValues = 1_000;
    private const int MaximumFilterTextLength = 255;
    private const long MaximumFilterCells = 100_000;
    private const long MaximumXmlCharacters = 8_000_000;
    private readonly ExcelWorkbookService workbookService = new();

    public void SetWorksheetAutoFilter(string workbookPath, string worksheetName, string range)
    {
        var normalizedRange = NormalizeRange(range);
        Mutate(workbookPath, document =>
        {
            var workbookPart = GetWorkbookPart(document);
            var (sheet, worksheetPart, worksheet) = GetWorksheet(workbookPart, worksheetName);
            var bounds = ParseRange(normalizedRange);

            foreach (var tablePart in worksheetPart.TableDefinitionParts)
            {
                var tableRange = tablePart.Table?.Reference?.Value;
                if (tableRange is not null && RangesOverlap(tableRange, normalizedRange))
                    throw new ExcelWorkbookException(
                        "A worksheet-level AutoFilter cannot overlap a native table; use the table's own filter instead.");
            }

            if (worksheet.Elements<MergeCells>().FirstOrDefault()?.Elements<MergeCell>().Any(merge =>
                merge.Reference?.Value is { } merged && RangesOverlap(merged, normalizedRange)) == true)
                throw new ExcelWorkbookException("An AutoFilter range cannot overlap merged cells.");

            var filter = worksheet.Elements<AutoFilter>().FirstOrDefault();
            if (filter is null)
            {
                filter = new AutoFilter();
                InsertAutoFilterInWorksheetOrder(worksheet, filter);
            }
            filter.RemoveAllChildren<FilterColumn>();
            filter.Reference = normalizedRange;
            worksheet.Save();
        });
    }

    public void ApplyWorksheetValueFilter(
        string workbookPath,
        string worksheetName,
        int zeroBasedColumnIndex,
        IReadOnlyList<string> values,
        bool includeBlanks = false)
    {
        ValidateFilterValues(values, includeBlanks);
        Mutate(workbookPath, document =>
        {
            var workbookPart = GetWorkbookPart(document);
            var (_, _, worksheet) = GetWorksheet(workbookPart, worksheetName);
            var filter = worksheet.Elements<AutoFilter>().FirstOrDefault()
                ?? throw new ExcelWorkbookException("Worksheet AutoFilter range has not been configured.");
            ApplyValueFilter(filter, zeroBasedColumnIndex, values, includeBlanks);
            worksheet.Save();
        });
    }

    public void ApplyTableValueFilter(
        string workbookPath,
        string worksheetName,
        string tableName,
        int zeroBasedColumnIndex,
        IReadOnlyList<string> values,
        bool includeBlanks = false)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            throw new ExcelWorkbookException("Table name is required.");
        ValidateFilterValues(values, includeBlanks);
        Mutate(workbookPath, document =>
        {
            var workbookPart = GetWorkbookPart(document);
            var (_, worksheetPart, _) = GetWorksheet(workbookPart, worksheetName);
            var tablePart = worksheetPart.TableDefinitionParts.SingleOrDefault(part =>
                string.Equals(part.Table?.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(part.Table?.DisplayName?.Value, tableName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ExcelWorkbookException($"Table '{tableName}' was not found on worksheet '{worksheetName}'.");
            var table = tablePart.Table
                ?? throw new ExcelWorkbookException("Table definition XML is missing.");
            var filter = table.GetFirstChild<AutoFilter>();
            if (filter is null)
            {
                filter = new AutoFilter
                {
                    Reference = GetTableFilterRange(table)
                };
                table.InsertAt(filter, 0);
            }
            ApplyValueFilter(filter, zeroBasedColumnIndex, values, includeBlanks);
            table.Save();
        });
    }

    public IReadOnlyList<ExcelAutoFilterSnapshot> ListWorksheetFilters(string workbookPath, string worksheetName)
    {
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        try
        {
            using var document = SpreadsheetDocument.Open(
                source, false, new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
            var workbookPart = GetWorkbookPart(document);
            var (_, _, worksheet) = GetWorksheet(workbookPart, worksheetName);
            var filter = worksheet.Elements<AutoFilter>().FirstOrDefault();
            return filter is null ? [] : [BuildSnapshot(worksheetName, filter, null)];
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException)
        {
            throw new ExcelWorkbookException("Worksheet AutoFilter inventory failed.", exception);
        }
    }

    public IReadOnlyList<ExcelAutoFilterSnapshot> ListTableFilters(
        string workbookPath,
        string worksheetName,
        string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            throw new ExcelWorkbookException("Table name is required.");
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        try
        {
            using var document = SpreadsheetDocument.Open(
                source, false, new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
            var workbookPart = GetWorkbookPart(document);
            var (_, worksheetPart, _) = GetWorksheet(workbookPart, worksheetName);
            var tablePart = worksheetPart.TableDefinitionParts.SingleOrDefault(part =>
                string.Equals(part.Table?.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(part.Table?.DisplayName?.Value, tableName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ExcelWorkbookException($"Table '{tableName}' was not found on worksheet '{worksheetName}'.");
            var table = tablePart.Table
                ?? throw new ExcelWorkbookException("Table definition XML is missing.");
            var filter = table.GetFirstChild<AutoFilter>();
            return filter is null ? [] : [BuildSnapshot(worksheetName, filter, tableName)];
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException)
        {
            throw new ExcelWorkbookException("Table AutoFilter inventory failed.", exception);
        }
    }

    public void ClearWorksheetColumnFilter(string workbookPath, string worksheetName, int zeroBasedColumnIndex)
    {
        if (zeroBasedColumnIndex < 0)
            throw new ExcelWorkbookException("Filter column index must be zero or greater.");
        Mutate(workbookPath, document =>
        {
            var workbookPart = GetWorkbookPart(document);
            var (_, _, worksheet) = GetWorksheet(workbookPart, worksheetName);
            var filter = worksheet.Elements<AutoFilter>().FirstOrDefault()
                ?? throw new ExcelWorkbookException("Worksheet AutoFilter range has not been configured.");
            // Keep the AutoFilter range even when the final criterion is removed.
            // Removing all filter metadata is the responsibility of ClearWorksheetAutoFilter.
            RemoveColumnFilter(filter, zeroBasedColumnIndex);
            worksheet.Save();
        });
    }

    public void ClearTableColumnFilter(
        string workbookPath,
        string worksheetName,
        string tableName,
        int zeroBasedColumnIndex)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            throw new ExcelWorkbookException("Table name is required.");
        if (zeroBasedColumnIndex < 0)
            throw new ExcelWorkbookException("Filter column index must be zero or greater.");
        Mutate(workbookPath, document =>
        {
            var workbookPart = GetWorkbookPart(document);
            var (_, worksheetPart, _) = GetWorksheet(workbookPart, worksheetName);
            var tablePart = worksheetPart.TableDefinitionParts.SingleOrDefault(part =>
                string.Equals(part.Table?.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(part.Table?.DisplayName?.Value, tableName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ExcelWorkbookException($"Table '{tableName}' was not found on worksheet '{worksheetName}'.");
            var table = tablePart.Table
                ?? throw new ExcelWorkbookException("Table definition XML is missing.");
            var filter = table.GetFirstChild<AutoFilter>()
                ?? throw new ExcelWorkbookException("Table AutoFilter does not exist.");
            // Keep the table's AutoFilter element/range after the last criterion is cleared.
            // ClearTableAutoFilter explicitly removes the filter definition.
            RemoveColumnFilter(filter, zeroBasedColumnIndex);
            table.Save();
        });
    }

    public void ClearWorksheetAutoFilter(string workbookPath, string worksheetName)
    {
        Mutate(workbookPath, document =>
        {
            var workbookPart = GetWorkbookPart(document);
            var (_, _, worksheet) = GetWorksheet(workbookPart, worksheetName);
            worksheet.Elements<AutoFilter>().FirstOrDefault()?.Remove();
            worksheet.Save();
        });
    }

    public void ClearTableAutoFilter(string workbookPath, string worksheetName, string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            throw new ExcelWorkbookException("Table name is required.");
        Mutate(workbookPath, document =>
        {
            var workbookPart = GetWorkbookPart(document);
            var (_, worksheetPart, _) = GetWorksheet(workbookPart, worksheetName);
            var tablePart = worksheetPart.TableDefinitionParts.SingleOrDefault(part =>
                string.Equals(part.Table?.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(part.Table?.DisplayName?.Value, tableName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ExcelWorkbookException($"Table '{tableName}' was not found on worksheet '{worksheetName}'.");
            var table = tablePart.Table
                ?? throw new ExcelWorkbookException("Table definition XML is missing.");
            table.GetFirstChild<AutoFilter>()?.Remove();
            table.Save();
        });
    }

    private static void ApplyValueFilter(
        AutoFilter autoFilter,
        int columnIndex,
        IReadOnlyList<string> values,
        bool includeBlanks)
    {
        if (columnIndex < 0)
            throw new ExcelWorkbookException("Filter column index must be zero or greater.");
        var bounds = ParseRange(autoFilter.Reference?.Value
            ?? throw new ExcelWorkbookException("AutoFilter reference is missing."));
        var columnCount = bounds.LastColumn - bounds.FirstColumn + 1;
        if (columnIndex >= columnCount)
            throw new ExcelWorkbookException("Filter column index is outside the AutoFilter range.");

        RemoveColumnFilter(autoFilter, columnIndex);
        var filters = new Filters { Blank = includeBlanks };
        foreach (var value in values.Distinct(StringComparer.Ordinal))
            filters.Append(new Filter { Val = value });
        var filterColumn = new FilterColumn
        {
            ColumnId = (uint)columnIndex
        };
        filterColumn.Append(filters);

        var existing = autoFilter.Elements<FilterColumn>().Append(filterColumn)
            .OrderBy(item => item.ColumnId?.Value ?? uint.MaxValue)
            .ToArray();
        foreach (var item in autoFilter.Elements<FilterColumn>().ToArray())
            item.Remove();
        foreach (var item in existing)
            autoFilter.Append(item);
    }

    private static void RemoveColumnFilter(AutoFilter autoFilter, int columnIndex)
    {
        var existing = autoFilter.Elements<FilterColumn>().SingleOrDefault(item =>
            item.ColumnId?.Value == (uint)columnIndex);
        existing?.Remove();
    }

    private static ExcelAutoFilterSnapshot BuildSnapshot(
        string worksheetName,
        AutoFilter filter,
        string? tableName)
    {
        var columns = filter.Elements<FilterColumn>().Select(item =>
        {
            var filters = item.GetFirstChild<Filters>();
            return new ExcelFilterColumnSnapshot(
                checked((int)(item.ColumnId?.Value ?? 0U)),
                filters?.Elements<Filter>().Select(entry => entry.Val?.Value ?? string.Empty).ToArray() ?? [],
                filters?.Blank?.Value ?? false);
        }).ToArray();
        return new ExcelAutoFilterSnapshot(
            worksheetName,
            filter.Reference?.Value ?? string.Empty,
            tableName,
            columns);
    }

    private static void ValidateFilterValues(IReadOnlyList<string> values, bool includeBlanks)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0 && !includeBlanks)
            throw new ExcelWorkbookException("At least one filter value or the includeBlanks option is required.");
        if (values.Count > MaximumFilterValues)
            throw new ExcelWorkbookException($"A filter may contain at most {MaximumFilterValues} values.");
        if (values.Any(value => value is null || value.Length > MaximumFilterTextLength || value.Any(char.IsControl)))
            throw new ExcelWorkbookException("Filter values must be at most 255 characters and contain no control characters.");
    }

    private static string GetTableFilterRange(Table table)
    {
        var reference = table.Reference?.Value
            ?? throw new ExcelWorkbookException("Table reference is missing.");
        var bounds = ParseRange(reference);
        return FormatReference(bounds.FirstColumn, bounds.FirstRow)
            + ":" + FormatReference(bounds.LastColumn, bounds.LastRow);
    }

    private void Mutate(string workbookPath, Action<SpreadsheetDocument> mutation)
    {
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        var temporary = TemporaryPath(source);
        try
        {
            File.Copy(source, temporary);
            using (var document = SpreadsheetDocument.Open(
                temporary, true, new OpenSettings { AutoSave = false, MaxCharactersInPart = MaximumXmlCharacters }))
                mutation(document);

            ValidatePackage(temporary);
            File.Move(temporary, source, overwrite: true);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new ExcelWorkbookException("AutoFilter mutation failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    private void ValidatePackage(string path)
    {
        var errors = workbookService.Validate(path);
        if (errors.Count > 0)
            throw new ExcelWorkbookException("Workbook failed package validation: " + string.Join(" | ", errors.Take(10)));
    }

    private static WorkbookPart GetWorkbookPart(SpreadsheetDocument document) =>
        document.WorkbookPart ?? throw new ExcelWorkbookException("Workbook part is missing.");

    private static (Sheet Sheet, WorksheetPart Part, Worksheet Worksheet) GetWorksheet(
        WorkbookPart workbookPart,
        string worksheetName)
    {
        var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
            string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
            ?? throw new ExcelWorkbookException($"Worksheet '{worksheetName}' was not found.");
        var part = workbookPart.GetPartById(sheet.Id?.Value
            ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
            ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
        var worksheet = part.Worksheet
            ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
        return (sheet, part, worksheet);
    }

    private static void InsertAutoFilterInWorksheetOrder(Worksheet worksheet, AutoFilter filter)
    {
        var following = worksheet.ChildElements.FirstOrDefault(child => child.LocalName is
            "sortState" or "dataConsolidate" or "customSheetViews"
            or "mergeCells" or "phoneticPr" or "conditionalFormatting" or "dataValidations"
            or "hyperlinks" or "printOptions" or "pageMargins" or "pageSetup" or "headerFooter"
            or "rowBreaks" or "colBreaks" or "customProperties" or "cellWatches"
            or "ignoredErrors" or "smartTags" or "drawing" or "legacyDrawing"
            or "legacyDrawingHF" or "picture" or "oleObjects" or "controls"
            or "webPublishItems" or "tableParts" or "extLst");
        if (following is null) worksheet.Append(filter);
        else worksheet.InsertBefore(filter, following);
    }

    private static (int FirstColumn, int FirstRow, int LastColumn, int LastRow) ParseRange(string range)
    {
        var parts = range.Split(':');
        if (parts.Length is < 1 or > 2)
            throw new ExcelWorkbookException("Filter range must be one rectangular A1 range.");
        var first = ParseCellReference(parts[0]);
        var last = parts.Length == 1 ? first : ParseCellReference(parts[1]);
        return (
            Math.Min(first.Column, last.Column),
            Math.Min(first.Row, last.Row),
            Math.Max(first.Column, last.Column),
            Math.Max(first.Row, last.Row));
    }

    private static string NormalizeRange(string range)
    {
        if (string.IsNullOrWhiteSpace(range) || range.Length > 64)
            throw new ExcelWorkbookException("Filter range is empty or exceeds 64 characters.");
        var bounds = ParseRange(range);
        var cells = (long)(bounds.LastRow - bounds.FirstRow + 1)
            * (bounds.LastColumn - bounds.FirstColumn + 1);
        if (bounds.LastRow <= bounds.FirstRow || cells > MaximumFilterCells)
            throw new ExcelWorkbookException("AutoFilter requires a header and data rows and is limited to 100,000 cells.");
        return FormatReference(bounds.FirstColumn, bounds.FirstRow)
            + ":" + FormatReference(bounds.LastColumn, bounds.LastRow);
    }

    private static (int Column, int Row) ParseCellReference(string reference)
    {
        var match = Regex.Match(reference.Trim(), "^\\$?([A-Za-z]{1,3})\\$?([1-9][0-9]{0,6})$", RegexOptions.CultureInvariant);
        if (!match.Success) throw new ExcelWorkbookException("Invalid AutoFilter A1 reference.");
        var column = 0;
        foreach (var letter in match.Groups[1].Value.ToUpperInvariant())
            column = checked(column * 26 + letter - 'A' + 1);
        if (column is < 1 or > 16_384
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            || row is < 1 or > 1_048_576)
            throw new ExcelWorkbookException("AutoFilter reference is outside the Excel worksheet grid.");
        return (column, row);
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

    private static bool RangesOverlap(string left, string right)
    {
        var a = ParseRange(left);
        var b = ParseRange(right);
        return a.FirstRow <= b.LastRow && b.FirstRow <= a.LastRow
            && a.FirstColumn <= b.LastColumn && b.FirstColumn <= a.LastColumn;
    }

    private static string NormalizeExisting(string path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ExcelWorkbookException("Only .xlsx workbooks are supported by the AutoFilter service.");
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new ExcelWorkbookException("Workbook does not exist.");
        if (new FileInfo(fullPath).Length > 32L * 1024 * 1024)
            throw new ExcelWorkbookException("Workbook exceeds the 32 MiB limit.");
        return fullPath;
    }

    private static string TemporaryPath(string path) =>
        Path.Combine(Path.GetDirectoryName(path)!, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp.xlsx");

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
