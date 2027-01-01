using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using D = DocumentFormat.OpenXml.Drawing;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;

namespace PersonalOfficeSuite.Excel;

public enum ExcelChartType
{
    Column,
    Line
}

public sealed record ExcelChartInfo(
    string Name,
    string WorksheetName,
    ExcelChartType Type,
    string DataRange,
    int SeriesCount);

/// <summary>
/// Creates editable native column and line charts whose series reference worksheet cells.
/// This slice does not calculate formulas or render chart previews.
/// </summary>
public sealed class ExcelChartService
{
    private const long MaximumXmlCharacters = 8_000_000;
    private const int MaximumChartCells = 10_000;
    private const int MaximumChartSeries = 16;
    private const int MaximumChartPoints = 1_000;
    private const string ChartGraphicDataUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private readonly ExcelWorkbookService workbookService = new();

    public ExcelChartInfo CreateChart(
        string workbookPath,
        string worksheetName,
        string chartName,
        string dataRange,
        ExcelChartType chartType,
        int anchorColumn = 5,
        int anchorRow = 1,
        int widthColumns = 8,
        int heightRows = 16)
    {
        ValidateChartName(chartName);
        ValidateAnchor(anchorColumn, anchorRow, widthColumns, heightRows);
        var normalizedRange = NormalizeRange(dataRange);
        var bounds = ParseRange(normalizedRange);
        var rowCount = bounds.LastRow - bounds.FirstRow + 1;
        var seriesCount = bounds.LastColumn - bounds.FirstColumn;
        var cells = (long)rowCount * (bounds.LastColumn - bounds.FirstColumn + 1);
        if (rowCount < 2 || seriesCount < 1)
            throw new ExcelWorkbookException("Chart data must include a header row, category column and at least one data row.");
        if (seriesCount > MaximumChartSeries || rowCount - 1 > MaximumChartPoints || cells > MaximumChartCells)
            throw new ExcelWorkbookException("Chart source exceeds the configured series, point or cell limit.");
        if (chartType is not (ExcelChartType.Column or ExcelChartType.Line))
            throw new ExcelWorkbookException("Only column and line charts are supported in this release.");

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
                var (worksheetPart, worksheet) = GetWorksheet(workbookPart, worksheetName);
                ValidateNumericSeries(worksheet, bounds);

                var drawingsPart = worksheetPart.DrawingsPart ?? worksheetPart.AddNewPart<DrawingsPart>();
                if (!worksheet.Elements<Drawing>().Any())
                {
                    var drawing = new Drawing { Id = worksheetPart.GetIdOfPart(drawingsPart) };
                    InsertDrawingInWorksheetOrder(worksheet, drawing);
                }

                var drawingRoot = drawingsPart.WorksheetDrawing ??= new Xdr.WorksheetDrawing();
                if (drawingRoot.Descendants<Xdr.GraphicFrame>().Any(frame =>
                    string.Equals(
                        frame.NonVisualGraphicFrameProperties?.NonVisualDrawingProperties?.Name?.Value,
                        chartName,
                        StringComparison.OrdinalIgnoreCase)))
                    throw new ExcelWorkbookException($"A chart named '{chartName}' already exists on worksheet '{worksheetName}'.");

                var chartPart = drawingsPart.AddNewPart<ChartPart>();
                BuildChartPart(chartPart, worksheetName, bounds, chartType);

                var frameId = NextDrawingId(drawingRoot);
                var anchor = BuildAnchor(
                    drawingsPart,
                    chartPart,
                    chartName,
                    frameId,
                    anchorColumn,
                    anchorRow,
                    widthColumns,
                    heightRows);
                drawingRoot.Append(anchor);

                var chartSpace = chartPart.ChartSpace
                    ?? throw new ExcelWorkbookException("ChartSpace could not be initialized.");
                chartSpace.Save();
                drawingRoot.Save();
                worksheet.Save();
            }

            ValidatePackage(temporary);
            File.Move(temporary, source, overwrite: true);
            return new ExcelChartInfo(chartName, worksheetName, chartType, normalizedRange, seriesCount);
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new ExcelWorkbookException("Chart creation failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public IReadOnlyList<ExcelChartInfo> ListCharts(string workbookPath, string worksheetName)
    {
        var source = NormalizeExisting(workbookPath);
        ValidatePackage(source);
        try
        {
            using var document = SpreadsheetDocument.Open(
                source, false, new OpenSettings { MaxCharactersInPart = MaximumXmlCharacters });
            var workbookPart = document.WorkbookPart
                ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var (worksheetPart, _) = GetWorksheet(workbookPart, worksheetName);
            var drawingsPart = worksheetPart.DrawingsPart;
            var drawingRoot = drawingsPart?.WorksheetDrawing;
            if (drawingsPart is null || drawingRoot is null) return [];

            var result = new List<ExcelChartInfo>();
            foreach (var frame in drawingRoot.Descendants<Xdr.GraphicFrame>())
            {
                var name = frame.NonVisualGraphicFrameProperties?.NonVisualDrawingProperties?.Name?.Value;
                var chartReference = frame.Graphic?.GraphicData?.GetFirstChild<C.ChartReference>();
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(chartReference?.Id?.Value))
                    continue;
                if (drawingsPart.GetPartById(chartReference.Id.Value) is not ChartPart chartPart)
                    continue;

                var chartSpace = chartPart.ChartSpace;
                var chart = chartSpace?.GetFirstChild<C.Chart>();
                var plotArea = chart?.GetFirstChild<C.PlotArea>();
                var bar = plotArea?.Elements<C.BarChart>().FirstOrDefault();
                var line = plotArea?.Elements<C.LineChart>().FirstOrDefault();
                var type = bar is not null ? ExcelChartType.Column : ExcelChartType.Line;
                var seriesCount = bar?.Elements<C.BarChartSeries>().Count()
                    ?? line?.Elements<C.LineChartSeries>().Count()
                    ?? 0;
                var dataRange = FindFirstSeriesRange(bar, line) ?? string.Empty;
                result.Add(new ExcelChartInfo(name, worksheetName, type, dataRange, seriesCount));
            }

            return result.OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();
        }
        catch (ExcelWorkbookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException)
        {
            throw new ExcelWorkbookException("Chart inventory failed.", exception);
        }
    }

    public void RemoveChart(string workbookPath, string worksheetName, string chartName)
    {
        if (string.IsNullOrWhiteSpace(chartName))
            throw new ExcelWorkbookException("Chart name is required.");
        Mutate(workbookPath, document =>
        {
            var workbookPart = document.WorkbookPart
                ?? throw new ExcelWorkbookException("Workbook part is missing.");
            var (worksheetPart, worksheet) = GetWorksheet(workbookPart, worksheetName);
            var drawingsPart = worksheetPart.DrawingsPart
                ?? throw new ExcelWorkbookException("Worksheet has no drawing part.");
            var drawingRoot = drawingsPart.WorksheetDrawing
                ?? throw new ExcelWorkbookException("Worksheet drawing XML is missing.");

            var frame = drawingRoot.Descendants<Xdr.GraphicFrame>().SingleOrDefault(item =>
                string.Equals(
                    item.NonVisualGraphicFrameProperties?.NonVisualDrawingProperties?.Name?.Value,
                    chartName,
                    StringComparison.OrdinalIgnoreCase))
                ?? throw new ExcelWorkbookException($"Chart '{chartName}' was not found on worksheet '{worksheetName}'.");
            var chartReference = frame.Graphic?.GraphicData?.GetFirstChild<C.ChartReference>()
                ?? throw new ExcelWorkbookException("Chart frame relationship is missing.");
            var relationId = chartReference.Id?.Value
                ?? throw new ExcelWorkbookException("Chart relationship ID is missing.");
            if (drawingsPart.GetPartById(relationId) is not ChartPart chartPart)
                throw new ExcelWorkbookException("Chart relationship does not resolve to a chart part.");

            var anchor = frame.Ancestors<Xdr.TwoCellAnchor>().FirstOrDefault()
                ?? throw new ExcelWorkbookException("Chart anchor is missing.");
            anchor.Remove();
            drawingsPart.DeletePart(chartPart);
            drawingRoot.Save();
            worksheet.Save();
        });
    }

    private static void BuildChartPart(
        ChartPart chartPart,
        string worksheetName,
        (int FirstColumn, int FirstRow, int LastColumn, int LastRow) bounds,
        ExcelChartType chartType)
    {
        var chartSpace = new C.ChartSpace();
        chartSpace.Append(new C.EditingLanguage { Val = "en-US" });

        var chart = new C.Chart();
        chart.Append(new C.AutoTitleDeleted { Val = true });
        var plotArea = new C.PlotArea();
        plotArea.Append(new C.Layout());

        var categoryAxisId = 48_650_112U;
        var valueAxisId = 48_672_768U;
        var escapedSheet = "'" + worksheetName.Replace("'", "''", StringComparison.Ordinal) + "'";
        var categoryRange = BuildSheetRange(
            escapedSheet,
            bounds.FirstColumn,
            bounds.FirstRow + 1,
            bounds.FirstColumn,
            bounds.LastRow);

        if (chartType == ExcelChartType.Column)
        {
            var barChart = new C.BarChart(
                new C.BarDirection { Val = C.BarDirectionValues.Column },
                new C.BarGrouping { Val = C.BarGroupingValues.Clustered },
                new C.VaryColors { Val = false });

            for (var index = 0; index < bounds.LastColumn - bounds.FirstColumn; index++)
            {
                var column = bounds.FirstColumn + index + 1;
                var headerRange = BuildSheetCell(escapedSheet, column, bounds.FirstRow);
                var valueRange = BuildSheetRange(escapedSheet, column, bounds.FirstRow + 1, column, bounds.LastRow);
                var series = new C.BarChartSeries(
                    new C.Index { Val = (uint)index },
                    new C.Order { Val = (uint)index },
                    new C.SeriesText(new C.StringReference(new C.Formula(headerRange))));
                series.Append(new C.CategoryAxisData(
                    new C.StringReference(new C.Formula(categoryRange))));
                series.Append(new C.Values(
                    new C.NumberReference(new C.Formula(valueRange))));
                barChart.Append(series);
            }

            barChart.Append(new C.AxisId { Val = categoryAxisId });
            barChart.Append(new C.AxisId { Val = valueAxisId });
            plotArea.Append(barChart);
        }
        else
        {
            var lineChart = new C.LineChart(
                new C.Grouping { Val = C.GroupingValues.Standard },
                new C.VaryColors { Val = false });

            for (var index = 0; index < bounds.LastColumn - bounds.FirstColumn; index++)
            {
                var column = bounds.FirstColumn + index + 1;
                var headerRange = BuildSheetCell(escapedSheet, column, bounds.FirstRow);
                var valueRange = BuildSheetRange(escapedSheet, column, bounds.FirstRow + 1, column, bounds.LastRow);
                var series = new C.LineChartSeries(
                    new C.Index { Val = (uint)index },
                    new C.Order { Val = (uint)index },
                    new C.SeriesText(new C.StringReference(new C.Formula(headerRange))));
                series.Append(new C.Marker(new C.Symbol { Val = C.MarkerStyleValues.Circle }));
                series.Append(new C.CategoryAxisData(
                    new C.StringReference(new C.Formula(categoryRange))));
                series.Append(new C.Values(
                    new C.NumberReference(new C.Formula(valueRange))));
                series.Append(new C.Smooth { Val = false });
                lineChart.Append(series);
            }

            lineChart.Append(new C.AxisId { Val = categoryAxisId });
            lineChart.Append(new C.AxisId { Val = valueAxisId });
            plotArea.Append(lineChart);
        }

        plotArea.Append(BuildCategoryAxis(categoryAxisId, valueAxisId));
        plotArea.Append(BuildValueAxis(valueAxisId, categoryAxisId));
        chart.Append(plotArea);
        chart.Append(new C.Legend(
            new C.LegendPosition { Val = C.LegendPositionValues.Bottom },
            new C.Layout()));
        chart.Append(new C.PlotVisibleOnly { Val = true });
        chart.Append(new C.DisplayBlanksAs { Val = C.DisplayBlanksAsValues.Gap });
        chartSpace.Append(chart);
        chartPart.ChartSpace = chartSpace;
    }

    private static C.CategoryAxis BuildCategoryAxis(uint axisId, uint crossingAxisId) =>
        new(
            new C.AxisId { Val = axisId },
            new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
            new C.AxisPosition { Val = C.AxisPositionValues.Bottom },
            new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo },
            new C.CrossingAxis { Val = crossingAxisId },
            new C.Crosses { Val = C.CrossesValues.AutoZero },
            new C.AutoLabeled { Val = true },
            new C.LabelAlignment { Val = C.LabelAlignmentValues.Center },
            new C.LabelOffset { Val = 100 });

    private static C.ValueAxis BuildValueAxis(uint axisId, uint crossingAxisId) =>
        new(
            new C.AxisId { Val = axisId },
            new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
            new C.AxisPosition { Val = C.AxisPositionValues.Left },
            new C.MajorGridlines(),
            new C.NumberingFormat { FormatCode = "General", SourceLinked = true },
            new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo },
            new C.CrossingAxis { Val = crossingAxisId },
            new C.Crosses { Val = C.CrossesValues.AutoZero },
            new C.CrossBetween { Val = C.CrossBetweenValues.Between });

    private static Xdr.TwoCellAnchor BuildAnchor(
        DrawingsPart drawingsPart,
        ChartPart chartPart,
        string chartName,
        uint frameId,
        int anchorColumn,
        int anchorRow,
        int widthColumns,
        int heightRows)
    {
        var anchor = new Xdr.TwoCellAnchor();
        anchor.Append(new Xdr.FromMarker(
            new Xdr.ColumnId(anchorColumn.ToString(CultureInfo.InvariantCulture)),
            new Xdr.ColumnOffset("0"),
            new Xdr.RowId(anchorRow.ToString(CultureInfo.InvariantCulture)),
            new Xdr.RowOffset("0")));
        anchor.Append(new Xdr.ToMarker(
            new Xdr.ColumnId((anchorColumn + widthColumns).ToString(CultureInfo.InvariantCulture)),
            new Xdr.ColumnOffset("0"),
            new Xdr.RowId((anchorRow + heightRows).ToString(CultureInfo.InvariantCulture)),
            new Xdr.RowOffset("0")));

        var frame = anchor.AppendChild(new Xdr.GraphicFrame());
        frame.Macro = string.Empty;
        frame.Append(new Xdr.NonVisualGraphicFrameProperties(
            new Xdr.NonVisualDrawingProperties { Id = frameId, Name = chartName },
            new Xdr.NonVisualGraphicFrameDrawingProperties()));
        frame.Append(new Xdr.Transform(
            new D.Offset { X = 0L, Y = 0L },
            new D.Extents { Cx = 0L, Cy = 0L }));
        frame.Append(new D.Graphic(new D.GraphicData(
            new C.ChartReference { Id = drawingsPart.GetIdOfPart(chartPart) })
        {
            Uri = ChartGraphicDataUri
        }));
        anchor.Append(new Xdr.ClientData());
        return anchor;
    }

    private static uint NextDrawingId(Xdr.WorksheetDrawing drawingRoot)
    {
        var ids = drawingRoot.Descendants<Xdr.NonVisualDrawingProperties>()
            .Select(item => item.Id?.Value ?? 0U);
        var next = ids.DefaultIfEmpty(0U).Max();
        if (next == uint.MaxValue)
            throw new ExcelWorkbookException("No drawing identifiers remain available.");
        return next + 1U;
    }

    private static void InsertDrawingInWorksheetOrder(Worksheet worksheet, Drawing drawing)
    {
        var following = worksheet.ChildElements.FirstOrDefault(child => child.LocalName is
            "legacyDrawing" or "legacyDrawingHF" or "picture" or "oleObjects" or "controls"
            or "webPublishItems" or "tableParts" or "extLst");
        if (following is null) worksheet.Append(drawing);
        else worksheet.InsertBefore(drawing, following);
    }

    private static string? FindFirstSeriesRange(C.BarChart? bar, C.LineChart? line)
    {
        var formula = bar?.Elements<C.BarChartSeries>().FirstOrDefault()?
            .GetFirstChild<C.Values>()?.NumberReference?.Formula?.Text
            ?? line?.Elements<C.LineChartSeries>().FirstOrDefault()?
                .GetFirstChild<C.Values>()?.NumberReference?.Formula?.Text;
        return formula;
    }

    private static void ValidateNumericSeries(
        Worksheet worksheet,
        (int FirstColumn, int FirstRow, int LastColumn, int LastRow) bounds)
    {
        var data = worksheet.GetFirstChild<SheetData>();
        if (data is null) throw new ExcelWorkbookException("Chart source range has no worksheet data.");
        for (var rowIndex = bounds.FirstRow + 1; rowIndex <= bounds.LastRow; rowIndex++)
        {
            var row = data.Elements<Row>().SingleOrDefault(item => item.RowIndex?.Value == (uint)rowIndex);
            for (var column = bounds.FirstColumn + 1; column <= bounds.LastColumn; column++)
            {
                var cell = row?.Elements<Cell>().SingleOrDefault(item =>
                    string.Equals(item.CellReference?.Value, FormatReference(column, rowIndex), StringComparison.OrdinalIgnoreCase));
                if (cell is null || cell.CellFormula is not null)
                    continue;
                var dataType = cell.DataType?.Value;
                if (dataType == CellValues.InlineString
                    || dataType == CellValues.SharedString
                    || dataType == CellValues.Boolean
                    || dataType == CellValues.Error)
                    throw new ExcelWorkbookException(
                        $"Chart value cell {FormatReference(column, rowIndex)} must contain a number or a formula.");
                if (cell.CellValue?.Text is { Length: > 0 } text
                    && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    throw new ExcelWorkbookException(
                        $"Chart value cell {FormatReference(column, rowIndex)} is not numeric.");
            }
        }
    }

    private static (WorksheetPart Part, Worksheet Worksheet) GetWorksheet(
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
        return (part, worksheet);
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
            throw new ExcelWorkbookException("Chart operation failed; the original workbook was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    private void ValidatePackage(string path)
    {
        var errors = workbookService.Validate(path);
        if (errors.Count > 0)
            throw new ExcelWorkbookException("Workbook failed Open XML validation: " + string.Join(" | ", errors.Take(10)));
    }

    private static void ValidateChartName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(char.IsControl))
            throw new ExcelWorkbookException("Chart name must be non-empty, at most 128 characters and contain no control characters.");
    }

    private static void ValidateAnchor(int column, int row, int widthColumns, int heightRows)
    {
        // Validate the extents before subtracting so even Int32.MaxValue inputs cannot wrap.
        if (column < 0 || row < 0 || widthColumns < 2 || heightRows < 2
            || widthColumns > 16_384 || heightRows > 1_048_576
            || column > 16_384 - widthColumns
            || row > 1_048_576 - heightRows)
            throw new ExcelWorkbookException("Chart anchor must remain within the worksheet grid and have a visible positive size.");
    }

    private static string NormalizeRange(string range)
    {
        var bounds = ParseRange(range);
        var cells = (long)(bounds.LastRow - bounds.FirstRow + 1)
            * (bounds.LastColumn - bounds.FirstColumn + 1);
        if (cells > MaximumChartCells || range.Length > 64)
            throw new ExcelWorkbookException("Chart source range is limited to 10,000 cells.");
        return FormatReference(bounds.FirstColumn, bounds.FirstRow)
            + ":" + FormatReference(bounds.LastColumn, bounds.LastRow);
    }

    private static (int FirstColumn, int FirstRow, int LastColumn, int LastRow) ParseRange(string range)
    {
        if (string.IsNullOrWhiteSpace(range))
            throw new ExcelWorkbookException("Chart data range is required.");
        var parts = range.Split(':');
        if (parts.Length is < 1 or > 2)
            throw new ExcelWorkbookException("Chart data range must be one rectangular A1 range.");
        var first = ParseCellReference(parts[0]);
        var last = parts.Length == 1 ? first : ParseCellReference(parts[1]);
        return (
            Math.Min(first.Column, last.Column),
            Math.Min(first.Row, last.Row),
            Math.Max(first.Column, last.Column),
            Math.Max(first.Row, last.Row));
    }

    private static (int Column, int Row) ParseCellReference(string reference)
    {
        var match = Regex.Match(reference.Trim(), "^\\$?([A-Za-z]{1,3})\\$?([1-9][0-9]{0,6})$", RegexOptions.CultureInvariant);
        if (!match.Success) throw new ExcelWorkbookException("Invalid chart data A1 reference.");
        var column = 0;
        foreach (var letter in match.Groups[1].Value.ToUpperInvariant())
            column = checked(column * 26 + letter - 'A' + 1);
        if (column is < 1 or > 16_384
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            || row is < 1 or > 1_048_576)
            throw new ExcelWorkbookException("Chart data reference is outside the Excel worksheet grid.");
        return (column, row);
    }

    private static string BuildSheetCell(string sheet, int column, int row) =>
        sheet + "!" + "$" + ColumnLetters(column) + "$" + row.ToString(CultureInfo.InvariantCulture);

    private static string BuildSheetRange(string sheet, int firstColumn, int firstRow, int lastColumn, int lastRow) =>
        sheet + "!" + "$" + ColumnLetters(firstColumn) + "$" + firstRow.ToString(CultureInfo.InvariantCulture)
        + ":" + "$" + ColumnLetters(lastColumn) + "$" + lastRow.ToString(CultureInfo.InvariantCulture);

    private static string FormatReference(int column, int row) =>
        ColumnLetters(column) + row.ToString(CultureInfo.InvariantCulture);

    private static string ColumnLetters(int column)
    {
        var result = new System.Text.StringBuilder();
        while (column > 0)
        {
            column--;
            result.Insert(0, (char)('A' + column % 26));
            column /= 26;
        }
        return result.ToString();
    }

    private static string NormalizeExisting(string path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ExcelWorkbookException("Only .xlsx workbooks are supported.");
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new ExcelWorkbookException("Workbook does not exist.");
        if (new FileInfo(full).Length > 32L * 1024 * 1024)
            throw new ExcelWorkbookException("Workbook exceeds the 32 MiB limit.");
        return full;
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
