using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Spreadsheet;

namespace PersonalOfficeSuite.Excel;

public enum ExcelCellHorizontalAlignment { General, Left, Center, Right, Fill, Justify, CenterContinuous, Distributed }
public enum ExcelCellVerticalAlignment { Top, Center, Bottom, Justify, Distributed }
public enum ExcelBorderStyle { None, Thin, Medium, Dashed, Dotted, Double }

public sealed record ExcelCellStyleDefinition(
    string? FontName = null,
    double? FontSizePoints = null,
    bool Bold = false,
    bool Italic = false,
    bool Underline = false,
    string? FontColorArgb = null,
    string? FillColorArgb = null,
    ExcelBorderStyle BorderStyle = ExcelBorderStyle.None,
    string? BorderColorArgb = null,
    ExcelCellHorizontalAlignment? HorizontalAlignment = null,
    ExcelCellVerticalAlignment? VerticalAlignment = null,
    bool WrapText = false,
    string? NumberFormatCode = null);

public sealed record ExcelCellStyleResult(
    uint StyleIndex,
    int CellsUpdated,
    int FontIndex,
    int FillIndex,
    int BorderIndex,
    uint NumberFormatId);

/// <summary>Creates reusable SpreadsheetML cell styles and assigns them to bounded A1 cells/ranges.</summary>
public sealed class ExcelCellStyleService
{
    private readonly ExcelWorkbookService workbookService = new();
    private const int MaximumStyledCells = 100_000;
    private const int MaximumNumberFormatLength = 256;
    private const int MaximumFontNameLength = 128;
    private const long MaximumXmlCharacters = 8_000_000;
    private static readonly Regex CellReferencePattern = new(
        "^\\$?([A-Za-z]{1,3})\\$?([1-9][0-9]{0,6})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public ExcelCellStyleResult ApplyStyle(
        string workbookPath,
        string worksheetName,
        string cellOrRange,
        ExcelCellStyleDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ValidateStyle(definition);
        var fullPath = NormalizeExisting(workbookPath);
        ValidateExistingPackage(fullPath);
        ValidateWorksheetName(worksheetName);
        var references = ExpandRange(cellOrRange);
        var temporary = TemporaryPath(fullPath);

        try
        {
            File.Copy(fullPath, temporary, overwrite: false);
            ExcelCellStyleResult result;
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
                var stylesPart = workbookPart.WorkbookStylesPart ?? workbookPart.AddNewPart<WorkbookStylesPart>();
                var styles = stylesPart.Stylesheet ??= new Stylesheet();
                var styleIndex = CreateOrFindStyle(styles, definition, out var fontIndex, out var fillIndex, out var borderIndex, out var numberFormatId);
                var data = worksheet.GetFirstChild<SheetData>() ?? worksheet.AppendChild(new SheetData());

                foreach (var reference in references)
                {
                    var position = ParseCellReference(reference);
                    var row = FindOrInsertRow(data, position.Row);
                    var cell = FindOrInsertCell(row, position.Column, position.Row);
                    cell.StyleIndex = styleIndex;
                }

                worksheet.Save();
                styles.Save();
                result = new ExcelCellStyleResult(styleIndex, references.Count, fontIndex, fillIndex, borderIndex, numberFormatId);
            }

            var errors = ValidatePackage(temporary);
            if (errors.Count > 0)
                throw new ExcelWorkbookException("Styled workbook failed Open XML validation: " + string.Join(" | ", errors.Take(10)));
            File.Move(temporary, fullPath, overwrite: true);
            return result;
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new ExcelWorkbookException("Cell style operation failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public IReadOnlyList<ExcelCellStyleSnapshot> InspectStyles(string workbookPath, string worksheetName, string cellReference)
    {
        var fullPath = NormalizeExisting(workbookPath);
        ValidateExistingPackage(fullPath);
        ValidateWorksheetName(worksheetName);
        var reference = ParseCellReference(cellReference);
        try
        {
            using var document = SpreadsheetDocument.Open(fullPath, false, new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
            var workbookPart = document.WorkbookPart ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault(item =>
                string.Equals(item.Name?.Value, worksheetName, StringComparison.Ordinal))
                ?? throw new ExcelWorkbookException("Worksheet was not found.");
            var worksheetPart = workbookPart.GetPartById(sheet.Id?.Value
                ?? throw new ExcelWorkbookException("Worksheet relationship ID is missing.")) as WorksheetPart
                ?? throw new ExcelWorkbookException("Worksheet relationship is invalid.");
            var cell = worksheetPart.Worksheet?.Descendants<Cell>().SingleOrDefault(item =>
                string.Equals(item.CellReference?.Value, reference.Reference, StringComparison.OrdinalIgnoreCase));
            if (cell is null || cell.StyleIndex is null or { Value: 0U }) return [];
            var stylesheet = workbookPart.WorkbookStylesPart?.Stylesheet
                ?? throw new ExcelWorkbookException("Workbook has a styled cell but no styles part.");
            var index = checked((int)cell.StyleIndex.Value);
            var formats = stylesheet.CellFormats?.Elements<CellFormat>().ToArray() ?? [];
            if (index < 0 || index >= formats.Length)
                throw new ExcelWorkbookException("Cell style index is outside the workbook style table.");
            var format = formats[index];
            var fonts = stylesheet.Fonts?.Elements<Font>().ToArray() ?? [];
            var fills = stylesheet.Fills?.Elements<Fill>().ToArray() ?? [];
            var borders = stylesheet.Borders?.Elements<Border>().ToArray() ?? [];
            var fontId = checked((int)(format.FontId?.Value ?? 0U));
            var font = fontId < fonts.Length ? fonts[fontId] : null;
            var fillId = checked((int)(format.FillId?.Value ?? 0U));
            var fill = fillId < fills.Length ? fills[fillId] : null;
            var borderId = checked((int)(format.BorderId?.Value ?? 0U));
            var border = borderId < borders.Length ? borders[borderId] : null;
            return [new ExcelCellStyleSnapshot(
                reference.Reference,
                cell.StyleIndex.Value,
                font?.GetFirstChild<FontName>()?.Val?.Value,
                font?.GetFirstChild<FontSize>()?.Val?.Value.ToString(CultureInfo.InvariantCulture),
                font?.GetFirstChild<Bold>() is { } bold && (bold.Val?.Value ?? true),
                font?.GetFirstChild<Italic>() is { } italic && (italic.Val?.Value ?? true),
                font?.GetFirstChild<Underline>() is { } underline && underline.Val?.Value != UnderlineValues.None,
                font?.GetFirstChild<Color>()?.Rgb?.Value,
                fill?.GetFirstChild<PatternFill>()?.ForegroundColor?.Rgb?.Value,
                NormalizeToken(border?.GetFirstChild<LeftBorder>()?.Style?.InnerText),
                border?.GetFirstChild<LeftBorder>()?.Color?.Rgb?.Value,
                format.NumberFormatId?.Value ?? 0U,
                NormalizeToken(format.Alignment?.Horizontal?.InnerText),
                NormalizeToken(format.Alignment?.Vertical?.InnerText),
                format.Alignment?.WrapText?.Value ?? false)];
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OpenXmlPackageException or InvalidOperationException or ArgumentException)
        {
            throw new ExcelWorkbookException("Cell style inspection failed.", exception);
        }
    }

    private static uint CreateOrFindStyle(
        Stylesheet stylesheet,
        ExcelCellStyleDefinition definition,
        out int fontIndex,
        out int fillIndex,
        out int borderIndex,
        out uint numberFormatId)
    {
        var numberingFormats = EnsureChild(stylesheet, () => new NumberingFormats());
        var fonts = EnsureChild(stylesheet, () => new Fonts());
        var fills = EnsureChild(stylesheet, () => new Fills());
        var borders = EnsureChild(stylesheet, () => new Borders());
        var styleFormats = EnsureChild(stylesheet, () => new CellStyleFormats());
        var cellFormats = EnsureChild(stylesheet, () => new CellFormats());
        var cellStyles = EnsureChild(stylesheet, () => new CellStyles());
        EnsureBaseStyles(fonts, fills, borders, styleFormats, cellFormats, cellStyles);

        var font = CreateFont(definition);
        fontIndex = font is null ? 0 : FindOrAppend(fonts, font);
        var fill = CreateFill(definition);
        fillIndex = fill is null ? 0 : FindOrAppend(fills, fill);
        var border = CreateBorder(definition);
        borderIndex = border is null ? 0 : FindOrAppend(borders, border);
        numberFormatId = GetOrCreateNumberFormat(numberingFormats, definition.NumberFormatCode);

        var format = new CellFormat
        {
            FontId = (uint)fontIndex,
            FillId = (uint)fillIndex,
            BorderId = (uint)borderIndex,
            NumberFormatId = numberFormatId,
            ApplyFont = fontIndex > 0,
            ApplyFill = fillIndex > 0,
            ApplyBorder = borderIndex > 0,
            ApplyNumberFormat = numberFormatId >= 164
        };
        if (definition.HorizontalAlignment is not null || definition.VerticalAlignment is not null || definition.WrapText)
        {
            format.Alignment = new Alignment
            {
                Horizontal = definition.HorizontalAlignment is null ? null : MapHorizontal(definition.HorizontalAlignment.Value),
                Vertical = definition.VerticalAlignment is null ? null : MapVertical(definition.VerticalAlignment.Value),
                WrapText = definition.WrapText
            };
            format.ApplyAlignment = true;
        }

        var index = FindOrAppend(cellFormats, format);
        stylesheet.Save();
        return checked((uint)index);
    }

    private static void EnsureBaseStyles(
        Fonts fonts,
        Fills fills,
        Borders borders,
        CellStyleFormats styleFormats,
        CellFormats cellFormats,
        CellStyles cellStyles)
    {
        if (!fonts.Elements<Font>().Any()) fonts.Append(new Font(new FontSize { Val = 11D }, new FontName { Val = "Calibri" }));
        if (!fills.Elements<Fill>().Any())
        {
            fills.Append(new Fill(new PatternFill { PatternType = PatternValues.None }));
            fills.Append(new Fill(new PatternFill { PatternType = PatternValues.Gray125 }));
        }
        else if (fills.Elements<Fill>().Count() == 1)
        {
            fills.Append(new Fill(new PatternFill { PatternType = PatternValues.Gray125 }));
        }
        if (!borders.Elements<Border>().Any()) borders.Append(new Border());
        if (!styleFormats.Elements<CellFormat>().Any()) styleFormats.Append(new CellFormat());
        if (!cellFormats.Elements<CellFormat>().Any()) cellFormats.Append(new CellFormat { FormatId = 0U });
        if (!cellStyles.Elements<CellStyle>().Any())
        {
            cellStyles.Append(new CellStyle { Name = "Normal", FormatId = 0U, BuiltinId = 0U });
        }
        fonts.Count = (uint)fonts.Elements<Font>().Count();
        fills.Count = (uint)fills.Elements<Fill>().Count();
        borders.Count = (uint)borders.Elements<Border>().Count();
        styleFormats.Count = (uint)styleFormats.Elements<CellFormat>().Count();
        cellFormats.Count = (uint)cellFormats.Elements<CellFormat>().Count();
        cellStyles.Count = (uint)cellStyles.Elements<CellStyle>().Count();
    }

    private static T EnsureChild<T>(Stylesheet stylesheet, Func<T> factory) where T : OpenXmlElement
    {
        var existing = stylesheet.GetFirstChild<T>();
        if (existing is not null) return existing;
        var created = factory();
        var rank = ChildRank(typeof(T));
        var following = stylesheet.ChildElements.FirstOrDefault(child => ChildRank(child.GetType()) > rank);
        if (following is null) stylesheet.Append(created);
        else stylesheet.InsertBefore(created, following);
        return created;
    }

    private static int ChildRank(Type type) =>
        type == typeof(NumberingFormats) ? 0 :
        type == typeof(Fonts) ? 1 :
        type == typeof(Fills) ? 2 :
        type == typeof(Borders) ? 3 :
        type == typeof(CellStyleFormats) ? 4 :
        type == typeof(CellFormats) ? 5 :
        type == typeof(CellStyles) ? 6 :
        type == typeof(DifferentialFormats) ? 7 :
        type == typeof(TableStyles) ? 8 : 99;

    private static int FindOrAppend<T>(OpenXmlCompositeElement collection, T candidate) where T : OpenXmlElement
    {
        var existing = collection.ChildElements.FirstOrDefault(element =>
            string.Equals(element.OuterXml, candidate.OuterXml, StringComparison.Ordinal));
        if (existing is not null) return collection.ChildElements.ToList().IndexOf(existing);
        collection.Append(candidate);
        if (collection is Fonts fonts) fonts.Count = (uint)fonts.Elements<Font>().Count();
        if (collection is Fills fills) fills.Count = (uint)fills.Elements<Fill>().Count();
        if (collection is Borders borders) borders.Count = (uint)borders.Elements<Border>().Count();
        if (collection is CellFormats cellFormats) cellFormats.Count = (uint)cellFormats.Elements<CellFormat>().Count();
        return collection.ChildElements.Count - 1;
    }

    private static Font? CreateFont(ExcelCellStyleDefinition definition)
    {
        if (definition.FontName is null && definition.FontSizePoints is null && !definition.Bold && !definition.Italic
            && !definition.Underline && definition.FontColorArgb is null) return null;
        // SpreadsheetML font properties are serialized in the order used by Excel:
        // emphasis flags, size, color, then the font name and remaining descriptors.
        var font = new Font();
        if (definition.Bold) font.Append(new Bold());
        if (definition.Italic) font.Append(new Italic());
        if (definition.Underline) font.Append(new Underline { Val = UnderlineValues.Single });
        if (definition.FontSizePoints is not null) font.Append(new FontSize { Val = definition.FontSizePoints.Value });
        if (definition.FontColorArgb is not null) font.Append(new Color { Rgb = NormalizeArgb(definition.FontColorArgb) });
        if (definition.FontName is not null) font.Append(new FontName { Val = definition.FontName });
        return font;
    }

    private static Fill? CreateFill(ExcelCellStyleDefinition definition)
    {
        if (definition.FillColorArgb is null) return null;
        return new Fill(new PatternFill(
            new ForegroundColor { Rgb = NormalizeArgb(definition.FillColorArgb) },
            new BackgroundColor { Indexed = 64U }) { PatternType = PatternValues.Solid });
    }

    private static Border? CreateBorder(ExcelCellStyleDefinition definition)
    {
        if (definition.BorderStyle == ExcelBorderStyle.None) return null;
        var style = definition.BorderStyle switch
        {
            ExcelBorderStyle.Thin => BorderStyleValues.Thin,
            ExcelBorderStyle.Medium => BorderStyleValues.Medium,
            ExcelBorderStyle.Dashed => BorderStyleValues.Dashed,
            ExcelBorderStyle.Dotted => BorderStyleValues.Dotted,
            ExcelBorderStyle.Double => BorderStyleValues.Double,
            _ => throw new ExcelWorkbookException("Unsupported cell border style.")
        };
        var color = definition.BorderColorArgb is null ? null : new Color { Rgb = NormalizeArgb(definition.BorderColorArgb) };
        return new Border(
            new LeftBorder { Style = style, Color = color?.CloneNode(true) as Color },
            new RightBorder { Style = style, Color = color?.CloneNode(true) as Color },
            new TopBorder { Style = style, Color = color?.CloneNode(true) as Color },
            new BottomBorder { Style = style, Color = color?.CloneNode(true) as Color },
            new DiagonalBorder());
    }

    private static uint GetOrCreateNumberFormat(NumberingFormats formats, string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return 0;
        var existing = formats.Elements<NumberingFormat>().FirstOrDefault(item =>
            string.Equals(item.FormatCode?.Value, code, StringComparison.Ordinal));
        if (existing?.NumberFormatId?.Value is uint existingId) return existingId;
        var next = Math.Max(163U, formats.Elements<NumberingFormat>()
            .Select(item => item.NumberFormatId?.Value ?? 163U).DefaultIfEmpty(163U).Max()) + 1U;
        formats.Append(new NumberingFormat { NumberFormatId = next, FormatCode = code });
        formats.Count = (uint)formats.Elements<NumberingFormat>().Count();
        return next;
    }

    private static HorizontalAlignmentValues MapHorizontal(ExcelCellHorizontalAlignment value) => value switch
    {
        ExcelCellHorizontalAlignment.General => HorizontalAlignmentValues.General,
        ExcelCellHorizontalAlignment.Left => HorizontalAlignmentValues.Left,
        ExcelCellHorizontalAlignment.Center => HorizontalAlignmentValues.Center,
        ExcelCellHorizontalAlignment.Right => HorizontalAlignmentValues.Right,
        ExcelCellHorizontalAlignment.Fill => HorizontalAlignmentValues.Fill,
        ExcelCellHorizontalAlignment.Justify => HorizontalAlignmentValues.Justify,
        ExcelCellHorizontalAlignment.CenterContinuous => HorizontalAlignmentValues.CenterContinuous,
        ExcelCellHorizontalAlignment.Distributed => HorizontalAlignmentValues.Distributed,
        _ => throw new ExcelWorkbookException("Unsupported horizontal alignment.")
    };

    private static VerticalAlignmentValues MapVertical(ExcelCellVerticalAlignment value) => value switch
    {
        ExcelCellVerticalAlignment.Top => VerticalAlignmentValues.Top,
        ExcelCellVerticalAlignment.Center => VerticalAlignmentValues.Center,
        ExcelCellVerticalAlignment.Bottom => VerticalAlignmentValues.Bottom,
        ExcelCellVerticalAlignment.Justify => VerticalAlignmentValues.Justify,
        ExcelCellVerticalAlignment.Distributed => VerticalAlignmentValues.Distributed,
        _ => throw new ExcelWorkbookException("Unsupported vertical alignment.")
    };

    private static void ValidateStyle(ExcelCellStyleDefinition definition)
    {
        if (definition.FontName is not null
            && (string.IsNullOrWhiteSpace(definition.FontName)
                || definition.FontName.Length > MaximumFontNameLength
                || definition.FontName.Any(char.IsControl)))
            throw new ExcelWorkbookException("Font name is invalid or exceeds 128 characters.");
        if (definition.FontSizePoints is not null && (!double.IsFinite(definition.FontSizePoints.Value)
            || definition.FontSizePoints.Value is < 1 or > 409))
            throw new ExcelWorkbookException("Font size must be between 1 and 409 points.");
        if (definition.FontColorArgb is not null) _ = NormalizeArgb(definition.FontColorArgb);
        if (definition.FillColorArgb is not null) _ = NormalizeArgb(definition.FillColorArgb);
        if (definition.BorderColorArgb is not null)
        {
            _ = NormalizeArgb(definition.BorderColorArgb);
            if (definition.BorderStyle == ExcelBorderStyle.None)
                throw new ExcelWorkbookException("A border color requires a non-None border style.");
        }
        if (definition.NumberFormatCode is not null
            && (string.IsNullOrWhiteSpace(definition.NumberFormatCode)
                || definition.NumberFormatCode.Length > MaximumNumberFormatLength
                || definition.NumberFormatCode.Any(char.IsControl)))
            throw new ExcelWorkbookException("Custom number format is invalid or exceeds 256 characters.");
    }

    private static string NormalizeArgb(string value)
    {
        var normalized = value.Trim().TrimStart('#');
        if (normalized.Length == 6) normalized = "FF" + normalized;
        if (!Regex.IsMatch(normalized, "^[0-9A-Fa-f]{8}$", RegexOptions.CultureInvariant))
            throw new ExcelWorkbookException("Colors must be six-digit RGB or eight-digit ARGB hexadecimal values.");
        return normalized.ToUpperInvariant();
    }

    private static IReadOnlyList<string> ExpandRange(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ExcelWorkbookException("A cell reference or range is required.");
        var segments = text.Split(':');
        if (segments.Length is < 1 or > 2) throw new ExcelWorkbookException("Only one rectangular A1 range is accepted.");
        var first = ParseCellReference(segments[0]);
        var last = segments.Length == 1 ? first : ParseCellReference(segments[1]);
        var minRow = Math.Min(first.Row, last.Row);
        var maxRow = Math.Max(first.Row, last.Row);
        var minColumn = Math.Min(first.Column, last.Column);
        var maxColumn = Math.Max(first.Column, last.Column);
        var count = (long)(maxRow - minRow + 1) * (maxColumn - minColumn + 1);
        if (count > MaximumStyledCells) throw new ExcelWorkbookException("A style operation may target at most 100,000 cells.");
        var result = new List<string>((int)count);
        for (var row = minRow; row <= maxRow; row++)
            for (var column = minColumn; column <= maxColumn; column++)
                result.Add(FormatCellReference(column, row));
        return result;
    }

    private static (int Column, int Row, string Reference) ParseCellReference(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) throw new ExcelWorkbookException("Cell reference is required.");
        var match = CellReferencePattern.Match(reference.Trim());
        if (!match.Success) throw new ExcelWorkbookException("Cell reference is not valid A1 notation.");
        var column = 0;
        foreach (var letter in match.Groups[1].Value.ToUpperInvariant())
            column = checked(column * 26 + letter - 'A' + 1);
        if (column is < 1 or > 16_384
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            || row is < 1 or > 1_048_576)
            throw new ExcelWorkbookException("Cell reference is outside the Excel worksheet grid.");
        return (column, row, FormatCellReference(column, row));
    }

    private static string FormatCellReference(int column, int row)
    {
        var letters = new StringBuilder();
        var current = column;
        while (current > 0)
        {
            current--;
            letters.Insert(0, (char)('A' + current % 26));
            current /= 26;
        }
        return letters.Append(row.ToString(CultureInfo.InvariantCulture)).ToString();
    }

    private static Row FindOrInsertRow(SheetData sheetData, int rowIndex)
    {
        var existing = sheetData.Elements<Row>().FirstOrDefault(row => row.RowIndex?.Value == (uint)rowIndex);
        if (existing is not null) return existing;
        var created = new Row { RowIndex = (uint)rowIndex };
        var following = sheetData.Elements<Row>().FirstOrDefault(row => row.RowIndex?.Value > (uint)rowIndex);
        if (following is null) sheetData.Append(created);
        else sheetData.InsertBefore(created, following);
        return created;
    }

    private static Cell FindOrInsertCell(Row row, int columnIndex, int rowIndex)
    {
        var existing = row.Elements<Cell>().FirstOrDefault(cell =>
        {
            var parsed = ParseCellReference(cell.CellReference?.Value ?? string.Empty);
            return parsed.Column == columnIndex && parsed.Row == rowIndex;
        });
        if (existing is not null) return existing;
        var created = new Cell { CellReference = FormatCellReference(columnIndex, rowIndex) };
        var following = row.Elements<Cell>().FirstOrDefault(cell =>
            ParseCellReference(cell.CellReference?.Value ?? string.Empty).Column > columnIndex);
        if (following is null) row.Append(created);
        else row.InsertBefore(created, following);
        return created;
    }

    private static string? NormalizeToken(string? value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return char.ToUpperInvariant(value[0]) + value[1..];
    }

    private static IReadOnlyList<string> ValidatePackage(string path)
    {
        using var document = SpreadsheetDocument.Open(path, false, new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
        return new OpenXmlValidator().Validate(document).Take(20)
            .Select(error =>
                $"{error.Description ?? "Unknown Open XML validation error."} "
                + $"[Part: {error.Part?.Uri?.ToString() ?? "unknown"}, Path: {error.Path?.XPath ?? "unknown"}, Node: {error.Node?.LocalName ?? "unknown"}]")
            .ToArray();
    }

    private void ValidateExistingPackage(string path)
    {
        var errors = workbookService.Validate(path);
        if (errors.Count > 0)
            throw new ExcelWorkbookException(
                "Source workbook failed package validation before style processing: "
                + string.Join(" | ", errors.Take(10)));
    }

    private static void ValidateWorksheetName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 31 || name.Any(char.IsControl)
            || name.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) >= 0
            || name[0] == '\'' || name[^1] == '\'')
            throw new ExcelWorkbookException("Worksheet name is invalid under Excel's 31-character naming rules.");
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

public sealed record ExcelCellStyleSnapshot(
    string CellReference, uint StyleIndex, string? FontName, string? FontSize, bool Bold, bool Italic,
    bool Underline, string? FontColorArgb, string? FillColorArgb, string? LeftBorderStyle,
    string? BorderColorArgb, uint NumberFormatId, string? HorizontalAlignment,
    string? VerticalAlignment, bool WrapText);