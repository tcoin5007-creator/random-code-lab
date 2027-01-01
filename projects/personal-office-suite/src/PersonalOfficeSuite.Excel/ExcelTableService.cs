using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;

namespace PersonalOfficeSuite.Excel;

public sealed record ExcelTableColumnInfo(
    int Index,
    uint Id,
    string Name,
    string? TotalsRowFunction,
    string? TotalsRowLabel);

public sealed record ExcelTableInfo(
    string Name,
    string DisplayName,
    string WorksheetName,
    string Range,
    int ColumnCount,
    IReadOnlyList<string> Columns,
    string? TableStyle,
    bool ShowFirstColumn = false,
    bool ShowLastColumn = false,
    bool ShowRowStripes = true,
    bool ShowColumnStripes = false,
    int TotalsRowCount = 0,
    bool TotalsRowShown = false,
    IReadOnlyList<ExcelTableColumnInfo>? ColumnDetails = null);

/// <summary>
/// Creates, inventories and removes native SpreadsheetML tables (ListObjects).
/// Tables are stored through OPC relationships, not as formatting-only ranges.
/// </summary>
public sealed class ExcelTableService
{
    private const int MaximumTableCells = 100_000;
    private const int MaximumTableColumns = 64;
    private const int MaximumTableNameLength = 255;
    private const long MaximumXmlCharacters = 8_000_000;
    private static readonly Regex NamePattern = new(
        "^[A-Za-z_][A-Za-z0-9_.]{0,254}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex CellNamePattern = new(
        "^[A-Za-z]{1,3}[1-9][0-9]*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private readonly ExcelWorkbookService workbookService = new();

    public ExcelTableInfo CreateTable(
        string workbookPath,
        string worksheetName,
        string tableName,
        string range,
        string tableStyle = "TableStyleMedium2")
    {
        ValidateTableName(tableName);
        ValidateTableStyleName(tableStyle);
        var normalizedRange = NormalizeRange(range);
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        var temporary = TemporaryPath(source);

        try
        {
            File.Copy(source, temporary);
            ExcelTableInfo result;
            using (var document = SpreadsheetDocument.Open(
                temporary, true, new OpenSettings { AutoSave = false, MaxCharactersInPart = MaximumXmlCharacters }))
            {
                var workbookPart = document.WorkbookPart
                    ?? throw new ExcelWorkbookException("Workbook part is missing.");
                var workbook = workbookPart.Workbook
                    ?? throw new ExcelWorkbookException("Workbook XML is missing.");
                var sheet = workbook.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
                    string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet was not found.");
                var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                    ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                    ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
                var worksheet = worksheetPart.Worksheet
                    ?? throw new ExcelWorkbookException("Worksheet XML is missing.");

                var bounds = ParseRange(normalizedRange);
                var cellCount = (long)(bounds.LastRow - bounds.FirstRow + 1)
                    * (bounds.LastColumn - bounds.FirstColumn + 1);
                if (cellCount > MaximumTableCells)
                    throw new ExcelWorkbookException("A table may contain at most 100,000 cells in this release.");

                if (bounds.LastColumn - bounds.FirstColumn + 1 > MaximumTableColumns)
                    throw new ExcelWorkbookException("A table may contain at most 64 columns in this release.");

                var tableParts = worksheet.Elements<TableParts>().FirstOrDefault() ?? new TableParts();
                var existingWorksheetTables = worksheetPart.TableDefinitionParts.ToArray();
                var allTables = workbookPart.WorksheetParts
                    .SelectMany(part => part.TableDefinitionParts)
                    .Select(part => part.Table)
                    .Where(table => table is not null)
                    .ToArray();

                if (allTables.Any(table =>
                    string.Equals(table!.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(table.DisplayName?.Value, tableName, StringComparison.OrdinalIgnoreCase)))
                    throw new ExcelWorkbookException($"Table name '{tableName}' is already in use in this workbook.");

                if (workbook.DefinedNames?.Elements<DefinedName>().Any(definedName =>
                    string.Equals(definedName.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)) == true)
                    throw new ExcelWorkbookException(
                        $"Table name '{tableName}' conflicts with an existing workbook or worksheet defined name.");

                foreach (var existingPart in existingWorksheetTables)
                {
                    var existingTable = existingPart.Table
                        ?? throw new ExcelWorkbookException("Existing worksheet table has no definition XML.");
                    if (existingTable.Reference?.Value is { } existingReference
                        && RangesOverlap(existingReference, normalizedRange))
                        throw new ExcelWorkbookException("The new table range overlaps an existing table on this worksheet.");
                }

                if (worksheet.Elements<MergeCells>().FirstOrDefault()?.Elements<MergeCell>().Any(merge =>
                    merge.Reference?.Value is { } reference && RangesOverlap(reference, normalizedRange)) == true)
                    throw new ExcelWorkbookException("A table cannot overlap merged cells.");

                var headers = ReadOrCreateHeaders(
                    workbookPart,
                    worksheet,
                    bounds.FirstRow,
                    bounds.FirstColumn,
                    bounds.LastColumn);

                var nextId = allTables.Select(table => table!.Id?.Value ?? 0U)
                    .DefaultIfEmpty(0U)
                    .Max();
                if (nextId == uint.MaxValue)
                    throw new ExcelWorkbookException("No table identifiers remain available.");

                var tablePart = worksheetPart.AddNewPart<TableDefinitionPart>();
                var columns = new TableColumns { Count = (uint)headers.Count };
                for (var index = 0; index < headers.Count; index++)
                    columns.Append(new TableColumn { Id = (uint)(index + 1), Name = headers[index] });

                var table = new Table
                {
                    Id = nextId + 1,
                    Name = tableName,
                    DisplayName = tableName,
                    Reference = normalizedRange,
                    HeaderRowCount = 1U,
                    TotalsRowShown = false
                };
                table.Append(new AutoFilter { Reference = normalizedRange });
                table.Append(columns);
                table.Append(new TableStyleInfo
                {
                    Name = tableStyle,
                    ShowFirstColumn = false,
                    ShowLastColumn = false,
                    ShowRowStripes = true,
                    ShowColumnStripes = false
                });
                tablePart.Table = table;
                tablePart.Table.Save();

                if (!worksheet.ChildElements.Contains(tableParts))
                    InsertTablePartsInWorksheetOrder(worksheet, tableParts);
                tableParts.Append(new TablePart { Id = worksheetPart.GetIdOfPart(tablePart) });
                tableParts.Count = (uint)tableParts.Elements<TablePart>().Count();
                worksheet.Save();
                workbook.Save();

                result = BuildTableInfo(worksheetName, table);
            }

            ValidatePackage(temporary);
            File.Move(temporary, source, overwrite: true);
            return result;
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
            throw new ExcelWorkbookException("Table creation failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public IReadOnlyList<ExcelTableInfo> ListTables(string workbookPath)
    {
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        try
        {
            using var document = SpreadsheetDocument.Open(
                source, false, new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
            var workbookPart = document.WorkbookPart
                ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var sheets = workbookPart.Workbook?.Sheets?.Elements<Sheet>().ToArray()
                ?? throw new ExcelWorkbookException("Workbook has no sheets.");
            var result = new List<ExcelTableInfo>();

            foreach (var sheet in sheets)
            {
                var worksheetName = sheet.Name?.Value
                    ?? throw new ExcelWorkbookException("Worksheet name is missing.");
                var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                    ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                    ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");

                foreach (var tablePart in worksheetPart.TableDefinitionParts)
                {
                    var table = tablePart.Table
                        ?? throw new ExcelWorkbookException("Table definition part has no table XML.");
                    var name = table.Name?.Value ?? table.DisplayName?.Value
                        ?? throw new ExcelWorkbookException("Table name is missing.");
                    var reference = table.Reference?.Value
                        ?? throw new ExcelWorkbookException("Table range is missing.");
                    result.Add(BuildTableInfo(worksheetName, table));
                }
            }

            return result.OrderBy(item => item.WorksheetName, StringComparer.Ordinal)
                .ThenBy(item => item.Name, StringComparer.Ordinal).ToArray();
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or InvalidOperationException
            or ArgumentException)
        {
            throw new ExcelWorkbookException("Workbook table inventory failed.", exception);
        }
    }

    /// <summary>Renames a table without silently breaking structured references.</summary>
    public void RenameTable(string workbookPath, string worksheetName, string currentName, string newName)
    {
        ValidateTableName(newName);
        MutateTable(workbookPath, worksheetName, currentName, (workbookPart, worksheetPart, _, tablePart, table) =>
        {
            if (string.Equals(currentName, newName, StringComparison.OrdinalIgnoreCase))
                return;

            EnsureTableNameAvailable(workbookPart, newName, tablePart);
            if (HasStructuredReferences(workbookPart, currentName))
                throw new ExcelWorkbookException(
                    $"Table rename is blocked because formulas or defined names refer to '{currentName}'.");

            table.Name = newName;
            table.DisplayName = newName;
        });
    }

    /// <summary>
    /// Resizes the data region while preserving the header row and column set.
    /// Table ranges with totals rows are rejected until their row semantics are explicitly supported.
    /// </summary>
    public void ResizeTable(string workbookPath, string worksheetName, string tableName, string newRange)
    {
        var normalizedRange = NormalizeRange(newRange);
        var newBounds = ParseRange(normalizedRange);
        MutateTable(workbookPath, worksheetName, tableName, (_, worksheetPart, worksheet, tablePart, table) =>
        {
            if ((table.TotalsRowCount?.Value ?? 0U) > 0U || table.TotalsRowShown?.Value == true)
                throw new ExcelWorkbookException("Resizing tables with totals rows is not supported in this release.");

            var oldReference = table.Reference?.Value
                ?? throw new ExcelWorkbookException("Table reference is missing.");
            var oldBounds = ParseRange(oldReference);
            if (newBounds.FirstRow != oldBounds.FirstRow
                || newBounds.FirstColumn != oldBounds.FirstColumn
                || newBounds.LastColumn != oldBounds.LastColumn)
                throw new ExcelWorkbookException(
                    "Table resize may change only the final data row; header row and table columns must remain unchanged.");

            var columns = newBounds.LastColumn - newBounds.FirstColumn + 1;
            var cells = (long)(newBounds.LastRow - newBounds.FirstRow + 1) * columns;
            if (newBounds.LastRow <= newBounds.FirstRow || cells > MaximumTableCells)
                throw new ExcelWorkbookException("Resized table must include data rows and remain within 100,000 cells.");

            var worksheetAutoFilter = worksheet.Elements<AutoFilter>().FirstOrDefault();
            if (worksheetAutoFilter?.Reference?.Value is { } worksheetFilterReference
                && RangesOverlap(worksheetFilterReference, normalizedRange))
                throw new ExcelWorkbookException(
                    "Resized table cannot overlap a worksheet-level AutoFilter range.");

            foreach (var existingPart in worksheetPart.TableDefinitionParts.Where(part => !ReferenceEquals(part, tablePart)))
            {
                var existingReference = existingPart.Table?.Reference?.Value;
                if (existingReference is not null && RangesOverlap(existingReference, normalizedRange))
                    throw new ExcelWorkbookException("Resized table would overlap another native table.");
            }

            if (worksheet.Elements<MergeCells>().FirstOrDefault()?.Elements<MergeCell>().Any(merge =>
                merge.Reference?.Value is { } reference && RangesOverlap(reference, normalizedRange)) == true)
                throw new ExcelWorkbookException("Resized table cannot overlap merged cells.");

            table.Reference = normalizedRange;
            var filter = table.GetFirstChild<AutoFilter>();
            if (filter is not null)
                filter.Reference = normalizedRange;
            else
                table.InsertAt(new AutoFilter { Reference = normalizedRange }, 0);
        });
    }

    /// <summary>Updates a built-in table style and its first/last column and banding flags.</summary>
    public void UpdateTableStyle(
        string workbookPath,
        string worksheetName,
        string tableName,
        string tableStyle,
        bool showFirstColumn = false,
        bool showLastColumn = false,
        bool showRowStripes = true,
        bool showColumnStripes = false)
    {
        ValidateTableStyleName(tableStyle);
        MutateTable(workbookPath, worksheetName, tableName, (_, _, _, _, table) =>
        {
            var style = table.GetFirstChild<TableStyleInfo>();
            if (style is null)
            {
                style = new TableStyleInfo();
                table.Append(style);
            }

            style.Name = tableStyle;
            style.ShowFirstColumn = showFirstColumn;
            style.ShowLastColumn = showLastColumn;
            style.ShowRowStripes = showRowStripes;
            style.ShowColumnStripes = showColumnStripes;
        });
    }

    /// <summary>Renames one table column and its worksheet header cell without changing data cells.</summary>
    public void RenameTableColumn(
        string workbookPath,
        string worksheetName,
        string tableName,
        int zeroBasedColumnIndex,
        string newColumnName)
    {
        ValidateTableColumnName(newColumnName);
        MutateTable(workbookPath, worksheetName, tableName, (workbookPart, _, worksheet, _, table) =>
        {
            var columns = table.TableColumns?.Elements<TableColumn>().ToArray() ?? [];
            if (zeroBasedColumnIndex < 0 || zeroBasedColumnIndex >= columns.Length)
                throw new ExcelWorkbookException("Table column index is outside the table.");
            var target = columns[zeroBasedColumnIndex];
            var oldName = target.Name?.Value
                ?? throw new ExcelWorkbookException("Table column name is missing.");
            if (string.Equals(oldName, newColumnName, StringComparison.OrdinalIgnoreCase))
                return;
            if (columns.Where((_, index) => index != zeroBasedColumnIndex).Any(column =>
                string.Equals(column.Name?.Value, newColumnName, StringComparison.OrdinalIgnoreCase)))
                throw new ExcelWorkbookException("Table column names must be unique case-insensitively.");
            if (HasStructuredColumnReferences(workbookPart, oldName))
                throw new ExcelWorkbookException(
                    $"Column rename is blocked because formulas or defined names refer to structured column '{oldName}'.");

            var tableRange = ParseRange(table.Reference?.Value
                ?? throw new ExcelWorkbookException("Table reference is missing."));
            var headerRow = FindRow(worksheet, tableRange.FirstRow);
            var headerCell = FindCell(headerRow, tableRange.FirstColumn + zeroBasedColumnIndex, tableRange.FirstRow)
                ?? throw new ExcelWorkbookException("Table header cell is missing.");

            WriteInlineText(headerCell, newColumnName);
            target.Name = newColumnName;
        });
    }

    private void MutateTable(
        string workbookPath,
        string worksheetName,
        string tableName,
        Action<WorkbookPart, WorksheetPart, Worksheet, TableDefinitionPart, Table> mutation)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            throw new ExcelWorkbookException("Table name is required.");
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        var temporary = TemporaryPath(source);
        try
        {
            File.Copy(source, temporary);
            using (var document = SpreadsheetDocument.Open(
                temporary, true, new OpenSettings { AutoSave = false, MaxCharactersInPart = MaximumXmlCharacters }))
            {
                var workbookPart = document.WorkbookPart
                    ?? throw new ExcelWorkbookException("Workbook part is missing.");
                var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
                    string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet was not found.");
                var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                    ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                    ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
                var worksheet = worksheetPart.Worksheet
                    ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
                var tablePart = worksheetPart.TableDefinitionParts.SingleOrDefault(part =>
                    string.Equals(part.Table?.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(part.Table?.DisplayName?.Value, tableName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ExcelWorkbookException($"Table '{tableName}' was not found on worksheet '{worksheetName}'.");
                var table = tablePart.Table
                    ?? throw new ExcelWorkbookException("Table definition part has no XML.");

                mutation(workbookPart, worksheetPart, worksheet, tablePart, table);
                table.Save();
                worksheet.Save();
                workbookPart.Workbook!.Save();
            }

            ValidatePackage(temporary);
            File.Move(temporary, source, overwrite: true);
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
            throw new ExcelWorkbookException("Table mutation failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    private static void EnsureTableNameAvailable(WorkbookPart workbookPart, string newName, TableDefinitionPart excluded)
    {
        var duplicateTable = workbookPart.WorksheetParts
            .SelectMany(part => part.TableDefinitionParts)
            .Where(part => !ReferenceEquals(part, excluded))
            .Any(part => string.Equals(part.Table?.Name?.Value, newName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(part.Table?.DisplayName?.Value, newName, StringComparison.OrdinalIgnoreCase));
        var duplicateDefinedName = workbookPart.Workbook?.DefinedNames?.Elements<DefinedName>().Any(name =>
            string.Equals(name.Name?.Value, newName, StringComparison.OrdinalIgnoreCase)) == true;
        if (duplicateTable || duplicateDefinedName)
            throw new ExcelWorkbookException($"Table name '{newName}' is already in use by a table or defined name.");
    }

    private static bool HasStructuredReferences(WorkbookPart workbookPart, string tableName)
    {
        var pattern = new Regex($@"(?<![A-Za-z0-9_.]){Regex.Escape(tableName)}\s*\[",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var formulas = workbookPart.WorksheetParts
            .SelectMany(part => part.Worksheet?.Descendants<CellFormula>() ?? [])
            .Select(formula => formula.Text ?? string.Empty)
            .Concat(workbookPart.Workbook?.DefinedNames?.Elements<DefinedName>()
                .Select(name => name.Text ?? string.Empty) ?? []);
        return formulas.Any(formula => pattern.IsMatch(formula));
    }

    private static bool HasStructuredColumnReferences(WorkbookPart workbookPart, string columnName)
    {
        var pattern = new Regex($@"\[{Regex.Escape(columnName)}\]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var formulas = workbookPart.WorksheetParts
            .SelectMany(part => part.Worksheet?.Descendants<CellFormula>() ?? [])
            .Select(formula => formula.Text ?? string.Empty)
            .Concat(workbookPart.Workbook?.DefinedNames?.Elements<DefinedName>()
                .Select(name => name.Text ?? string.Empty) ?? []);
        return formulas.Any(formula => pattern.IsMatch(formula));
    }

    private static ExcelTableInfo BuildTableInfo(string worksheetName, Table table)
    {
        var details = table.TableColumns?.Elements<TableColumn>()
            .Select((column, index) => new ExcelTableColumnInfo(
                index,
                column.Id?.Value ?? (uint)(index + 1),
                column.Name?.Value ?? string.Empty,
                column.TotalsRowFunction?.Value.ToString(),
                column.TotalsRowLabel?.Value))
            .ToArray() ?? [];
        var style = table.TableStyleInfo;
        return new ExcelTableInfo(
            table.Name?.Value ?? table.DisplayName?.Value ?? string.Empty,
            table.DisplayName?.Value ?? table.Name?.Value ?? string.Empty,
            worksheetName,
            table.Reference?.Value ?? string.Empty,
            details.Length,
            details.Select(column => column.Name).ToArray(),
            style?.Name?.Value,
            style?.ShowFirstColumn?.Value ?? false,
            style?.ShowLastColumn?.Value ?? false,
            style?.ShowRowStripes?.Value ?? true,
            style?.ShowColumnStripes?.Value ?? false,
            checked((int)(table.TotalsRowCount?.Value ?? 0U)),
            table.TotalsRowShown?.Value ?? false,
            details);
    }

    private static void ValidateTableColumnName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.Any(char.IsControl))
            throw new ExcelWorkbookException("Table column name must be non-empty, at most 255 characters, and contain no control characters.");
    }

    private static void WriteInlineText(Cell cell, string value)
    {
        cell.CellFormula = null;
        cell.CellValue = null;
        cell.DataType = CellValues.InlineString;
        cell.InlineString = new InlineString(new Text(value) { Space = SpaceProcessingModeValues.Preserve });
    }

    private static Row FindRow(Worksheet worksheet, int rowIndex) =>
        worksheet.GetFirstChild<SheetData>()?.Elements<Row>()
            .SingleOrDefault(row => row.RowIndex?.Value == (uint)rowIndex)
        ?? throw new ExcelWorkbookException("Worksheet header row is missing.");

    public void RemoveTable(string workbookPath, string worksheetName, string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            throw new ExcelWorkbookException("Table name is required.");
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        var temporary = TemporaryPath(source);
        try
        {
            File.Copy(source, temporary);
            using (var document = SpreadsheetDocument.Open(
                temporary, true, new OpenSettings { AutoSave = false, MaxCharactersInPart = MaximumXmlCharacters }))
            {
                var workbookPart = document.WorkbookPart
                    ?? throw new ExcelWorkbookException("Workbook part is missing.");
                var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
                    string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet was not found.");
                var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                    ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                    ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
                var worksheet = worksheetPart.Worksheet
                    ?? throw new ExcelWorkbookException("Worksheet XML is missing.");
                var tableParts = worksheet.Elements<TableParts>().FirstOrDefault()
                    ?? throw new ExcelWorkbookException("Worksheet has no tables.");

                var matched = worksheetPart.TableDefinitionParts.SingleOrDefault(part =>
                    string.Equals(part.Table?.Name?.Value, tableName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(part.Table?.DisplayName?.Value, tableName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ExcelWorkbookException($"Table '{tableName}' was not found on worksheet '{worksheetName}'.");
                var relationId = worksheetPart.GetIdOfPart(matched);
                var reference = tableParts.Elements<TablePart>().SingleOrDefault(part =>
                    string.Equals(part.Id?.Value, relationId, StringComparison.Ordinal))
                    ?? throw new ExcelWorkbookException("Worksheet table relationship is missing.");

                reference.Remove();
                tableParts.Count = (uint)tableParts.Elements<TablePart>().Count();
                if (!tableParts.Elements<TablePart>().Any())
                    tableParts.Remove();
                worksheetPart.DeletePart(matched);
                worksheet.Save();
                workbookPart.Workbook!.Save();
            }

            ValidatePackage(temporary);
            File.Move(temporary, source, overwrite: true);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or InvalidOperationException
            or ArgumentException)
        {
            throw new ExcelWorkbookException("Table removal failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    private static IReadOnlyList<string> ReadOrCreateHeaders(
        WorkbookPart workbookPart,
        Worksheet worksheet,
        int headerRow,
        int firstColumn,
        int lastColumn)
    {
        var data = worksheet.GetFirstChild<SheetData>()
            ?? worksheet.AppendChild(new SheetData());
        var row = data.Elements<Row>().SingleOrDefault(item => item.RowIndex?.Value == (uint)headerRow)
            ?? InsertRow(data, headerRow);
        var sharedStrings = workbookPart.SharedStringTablePart?.SharedStringTable?
            .Elements<SharedStringItem>().ToArray() ?? [];
        var headers = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var column = firstColumn; column <= lastColumn; column++)
        {
            var cellReference = FormatReference(column, headerRow);
            var cell = FindCell(row, column, headerRow) ?? InsertCell(row, column, headerRow);
            if (cell.CellFormula is not null)
                throw new ExcelWorkbookException($"Table header cell {cellReference} cannot contain a formula.");

            var header = ReadCellText(cell, sharedStrings);
            if (string.IsNullOrWhiteSpace(header))
                header = "Column" + (column - firstColumn + 1).ToString(CultureInfo.InvariantCulture);

            header = header.Trim();
            if (header.Length > 255)
                throw new ExcelWorkbookException($"Table header '{cellReference}' exceeds 255 characters.");

            var unique = header;
            var suffix = 2;
            while (!seen.Add(unique))
            {
                var suffixText = "_" + suffix.ToString(CultureInfo.InvariantCulture);
                var prefixLength = Math.Max(1, 255 - suffixText.Length);
                unique = header[..Math.Min(header.Length, prefixLength)] + suffixText;
                suffix++;
            }

            cell.CellFormula = null;
            cell.CellValue = null;
            cell.DataType = CellValues.InlineString;
            cell.InlineString = new InlineString(new Text(unique)
            {
                Space = SpaceProcessingModeValues.Preserve
            });
            headers.Add(unique);
        }

        return headers;
    }

    private static string ReadCellText(Cell cell, IReadOnlyList<SharedStringItem> sharedStrings)
    {
        if (cell.DataType?.Value == CellValues.InlineString)
            return cell.InlineString?.InnerText ?? string.Empty;
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            if (!int.TryParse(cell.CellValue?.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                || index < 0 || index >= sharedStrings.Count)
                throw new ExcelWorkbookException("Table header references an invalid shared string index.");
            return sharedStrings[index].InnerText;
        }

        return cell.CellValue?.Text ?? string.Empty;
    }

    private static Row InsertRow(SheetData sheetData, int rowIndex)
    {
        var row = new Row { RowIndex = (uint)rowIndex };
        var following = sheetData.Elements<Row>().FirstOrDefault(item => item.RowIndex?.Value > (uint)rowIndex);
        if (following is null) sheetData.Append(row);
        else sheetData.InsertBefore(row, following);
        return row;
    }

    private static Cell? FindCell(Row row, int column, int rowIndex) =>
        row.Elements<Cell>().SingleOrDefault(item =>
        {
            var position = ParseCellReference(item.CellReference?.Value ?? string.Empty);
            return position.Column == column && position.Row == rowIndex;
        });

    private static Cell InsertCell(Row row, int column, int rowIndex)
    {
        var cell = new Cell { CellReference = FormatReference(column, rowIndex) };
        var following = row.Elements<Cell>().FirstOrDefault(item =>
            ParseCellReference(item.CellReference?.Value ?? string.Empty).Column > column);
        if (following is null) row.Append(cell);
        else row.InsertBefore(cell, following);
        return cell;
    }

    private static void ValidateTableName(string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName)
            || tableName.Length > 255
            || !Regex.IsMatch(tableName, "^[A-Za-z_][A-Za-z0-9_.]{0,254}$", RegexOptions.CultureInvariant)
            || CellNameRegex().IsMatch(tableName)
            || Regex.IsMatch(tableName, "^[Rr][1-9][0-9]*[Cc][1-9][0-9]*$", RegexOptions.CultureInvariant)
            || string.Equals(tableName, "R", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tableName, "C", StringComparison.OrdinalIgnoreCase))
            throw new ExcelWorkbookException("Table name must be a valid Excel identifier (letters/underscore first, no spaces or A1/R1C1 references).");
    }

    private static void ValidateTableStyleName(string style)
    {
        var match = Regex.Match(style ?? string.Empty, "^TableStyle(Light|Medium|Dark)([0-9]{1,2})$", RegexOptions.CultureInvariant);
        if (!match.Success)
            throw new ExcelWorkbookException("Table style must be a built-in TableStyleLight/Medium/Dark identifier.");
        var number = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        var maximum = match.Groups[1].Value switch
        {
            "Light" => 21,
            "Medium" => 28,
            "Dark" => 11,
            _ => 0
        };
        if (number < 1 || number > maximum)
            throw new ExcelWorkbookException("Built-in table style number is outside the supported range.");
    }

    private static void InsertTablePartsInWorksheetOrder(Worksheet worksheet, TableParts tableParts)
    {
        // TableParts is the final worksheet child before extLst. Inserting it before
        // earlier elements such as hyperlinks would violate SpreadsheetML child order.
        var extensionList = worksheet.Elements<ExtensionList>().FirstOrDefault();
        if (extensionList is null) worksheet.Append(tableParts);
        else worksheet.InsertBefore(tableParts, extensionList);
    }

    private void ValidatePackage(string path)
    {
        var errors = workbookService.Validate(path);
        if (errors.Count > 0)
            throw new ExcelWorkbookException("Workbook failed package validation: " + string.Join(" | ", errors.Take(10)));
    }

    private static string NormalizeExisting(string path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ExcelWorkbookException("Only .xlsx workbooks are supported by the table service.");
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new ExcelWorkbookException("Workbook does not exist.");
        if (new FileInfo(full).Length > 32L * 1024 * 1024) throw new ExcelWorkbookException("Workbook exceeds the 32 MiB limit.");
        return full;
    }

    private static string TemporaryPath(string path) =>
        Path.Combine(Path.GetDirectoryName(path)!, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp.xlsx");

    private static bool RangesOverlap(string left, string right)
    {
        var a = ParseRange(left);
        var b = ParseRange(right);
        return a.FirstRow <= b.LastRow && b.FirstRow <= a.LastRow
            && a.FirstColumn <= b.LastColumn && b.FirstColumn <= a.LastColumn;
    }

    private static (int FirstColumn, int FirstRow, int LastColumn, int LastRow) ParseRange(string range)
    {
        var parts = range.Split(':');
        if (parts.Length is < 1 or > 2)
            throw new ExcelWorkbookException("Table range must be one rectangular A1 range.");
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
            throw new ExcelWorkbookException("Table range is empty or exceeds 64 characters.");
        var bounds = ParseRange(range);
        if (bounds.FirstRow == bounds.LastRow && bounds.FirstColumn == bounds.LastColumn)
            throw new ExcelWorkbookException("A table requires at least one header row and at least one data row.");
        var count = (long)(bounds.LastRow - bounds.FirstRow + 1) * (bounds.LastColumn - bounds.FirstColumn + 1);
        if (count > MaximumTableCells)
            throw new ExcelWorkbookException("A table may contain at most 100,000 cells.");
        return FormatReference(bounds.FirstColumn, bounds.FirstRow) + ":" + FormatReference(bounds.LastColumn, bounds.LastRow);
    }

    private static (int Column, int Row, string Reference) ParseCellReference(string reference)
    {
        var match = Regex.Match(reference.Trim(), "^\\$?([A-Za-z]{1,3})\\$?([1-9][0-9]{0,6})$", RegexOptions.CultureInvariant);
        if (!match.Success) throw new ExcelWorkbookException("Invalid A1 cell reference.");
        var column = 0;
        foreach (var letter in match.Groups[1].Value.ToUpperInvariant())
            column = checked(column * 26 + letter - 'A' + 1);
        if (column is < 1 or > 16_384
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            || row is < 1 or > 1_048_576)
            throw new ExcelWorkbookException("A1 reference is outside the Excel worksheet grid.");
        return (column, row, FormatReference(column, row));
    }

    private static string FormatReference(int column, int row)
    {
        var letters = new StringBuilder();
        while (column > 0)
        {
            column--;
            letters.Insert(0, (char)('A' + column % 26));
            column /= 26;
        }
        return letters.Append(row.ToString(CultureInfo.InvariantCulture)).ToString();
    }

    private static Regex CellNameRegex() => new("^[A-Za-z]{1,3}[1-9][0-9]*$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
