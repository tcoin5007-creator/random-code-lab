using System.IO.Compression;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using D = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace PersonalOfficeSuite.PowerPoint;

public sealed record PowerPointSlideDefinition(
    string Title,
    IReadOnlyList<string> Paragraphs);

public sealed record PowerPointPresentationDefinition(
    string Title,
    IReadOnlyList<PowerPointSlideDefinition> Slides);

public sealed record PowerPointSlideSnapshot(
    int Position,
    IReadOnlyList<string> Paragraphs)
{
    public string Title => Paragraphs.FirstOrDefault() ?? string.Empty;
}

public sealed record PowerPointPresentationSnapshot(
    string Title,
    int SlideCount,
    IReadOnlyList<PowerPointSlideSnapshot> Slides);

public sealed class PowerPointDocumentException : Exception
{
    public PowerPointDocumentException(string message) : base(message) { }
    public PowerPointDocumentException(string message, Exception innerException)
        : base(message, innerException) { }
}

/// <summary>
/// Bounded native PPTX package authoring and inspection.
/// Unknown package parts are not deliberately rewritten; every mutation is staged,
/// reopened, schema-validated, and promoted atomically.
/// </summary>
public sealed class PowerPointPresentationService
{
    private const int MaximumSlides = 1_000;
    private const int MaximumParagraphsPerSlide = 200;
    private const int MaximumTextLength = 20_000;
    private const long MaximumPackageBytes = 100L * 1024 * 1024;
    private const long MaximumExpandedBytes = 300L * 1024 * 1024;
    private const int MaximumPackageEntries = 20_000;
    private const double MaximumCompressionRatio = 200;
    private const int SlideWidth = 12_192_000;
    private const int SlideHeight = 6_858_000;
    private readonly OpenXmlValidator validator = new(FileFormatVersions.Office2019);

    public void Create(
        string destinationPath,
        PowerPointPresentationDefinition definition,
        bool overwrite = false)
    {
        ValidateDefinition(definition);
        var destination = NormalizeDestination(destinationPath);
        var directory = Path.GetDirectoryName(destination)
            ?? throw new PowerPointDocumentException("The destination directory is invalid.");
        Directory.CreateDirectory(directory);

        if (File.Exists(destination) && !overwrite)
            throw new PowerPointDocumentException("The destination already exists. Set overwrite=true to replace it.");

        var temporary = CreateTemporaryPath(destination);
        try
        {
            using (var document = PresentationDocument.Create(temporary, PresentationDocumentType.Presentation))
            {
                var presentationPart = document.AddPresentationPart();
                var layoutPart = CreatePresentationParts(presentationPart);
                presentationPart.Presentation!.SlideIdList ??= new P.SlideIdList();

                foreach (var slide in definition.Slides)
                    AppendSlideCore(presentationPart, layoutPart, slide);

                document.PackageProperties.Title = definition.Title;
                document.PackageProperties.Creator = "Personal Office Suite";
                document.PackageProperties.Description = "Created by the Personal Office Suite PowerPoint Engine.";
                presentationPart.Presentation.Save();
            }

            ValidatePackage(temporary);
            File.Move(temporary, destination, overwrite);
        }
        catch (PowerPointDocumentException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new PowerPointDocumentException("The PPTX presentation could not be created; the destination was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public PowerPointPresentationSnapshot Inspect(string presentationPath)
    {
        var source = NormalizeExisting(presentationPath);
        ValidatePackage(source);
        try
        {
            using var document = PresentationDocument.Open(
                source, false, new OpenSettings { MaxCharactersInPart = 8_000_000 });
            var presentationPart = document.PresentationPart
                ?? throw new PowerPointDocumentException("The package has no presentation part.");
            var presentation = presentationPart.Presentation
                ?? throw new PowerPointDocumentException("The presentation XML is missing.");
            var ids = presentation.SlideIdList?.Elements<P.SlideId>().ToArray() ?? [];
            if (ids.Length > MaximumSlides)
                throw new PowerPointDocumentException("The presentation exceeds the supported slide limit.");

            var slides = new List<PowerPointSlideSnapshot>(ids.Length);
            for (var index = 0; index < ids.Length; index++)
            {
                var relationshipId = ids[index].RelationshipId?.Value
                    ?? throw new PowerPointDocumentException("A slide relationship ID is missing.");
                if (presentationPart.GetPartById(relationshipId) is not SlidePart slidePart)
                    throw new PowerPointDocumentException("A slide relationship points to an unsupported part.");

                var paragraphs = slidePart.Slide?.Descendants<D.Paragraph>()
                    .Select(paragraph => string.Concat(paragraph.Descendants<D.Text>().Select(text => text.Text)))
                    .Where(text => !string.IsNullOrEmpty(text))
                    .ToArray() ?? [];
                slides.Add(new PowerPointSlideSnapshot(index, paragraphs));
            }

            return new PowerPointPresentationSnapshot(
                document.PackageProperties.Title ?? string.Empty,
                slides.Count,
                slides);
        }
        catch (PowerPointDocumentException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException)
        {
            throw new PowerPointDocumentException("The PPTX presentation could not be inspected.", exception);
        }
    }

    public void AppendSlide(string presentationPath, PowerPointSlideDefinition slide)
    {
        ValidateSlide(slide);
        Mutate(presentationPath, presentationPart =>
        {
            var layoutId = presentationPart.Presentation?.SlideMasterIdList?
                .Elements<P.SlideMasterId>().SingleOrDefault()
                ?? throw new PowerPointDocumentException("The presentation has no slide master.");
            var masterRelationshipId = layoutId.RelationshipId?.Value
                ?? throw new PowerPointDocumentException("The slide master relationship ID is missing.");
            var masterPart = presentationPart.GetPartById(masterRelationshipId) as SlideMasterPart
                ?? throw new PowerPointDocumentException("The slide master relationship is invalid.");
            var layoutReference = masterPart.SlideMaster?.SlideLayoutIdList?
                .Elements<P.SlideLayoutId>().SingleOrDefault()
                ?? throw new PowerPointDocumentException("The slide master has no slide layout.");
            var layoutRelationshipId = layoutReference.RelationshipId?.Value
                ?? throw new PowerPointDocumentException("The slide layout relationship ID is missing.");
            var layoutPart = masterPart.GetPartById(layoutRelationshipId) as SlideLayoutPart
                ?? throw new PowerPointDocumentException("The slide layout relationship is invalid.");
            AppendSlideCore(presentationPart, layoutPart, slide);
        });
    }

    public void RemoveSlide(string presentationPath, int zeroBasedPosition)
    {
        if (zeroBasedPosition < 0)
            throw new PowerPointDocumentException("Slide position must be zero or greater.");

        Mutate(presentationPath, presentationPart =>
        {
            var slideIds = presentationPart.Presentation?.SlideIdList
                ?? throw new PowerPointDocumentException("The slide list is missing.");
            var items = slideIds.Elements<P.SlideId>().ToArray();
            if (zeroBasedPosition >= items.Length)
                throw new PowerPointDocumentException("Slide position is outside the presentation.");
            if (items.Length <= 1)
                throw new PowerPointDocumentException("A presentation must retain at least one slide.");

            var selected = items[zeroBasedPosition];
            var relationshipId = selected.RelationshipId?.Value
                ?? throw new PowerPointDocumentException("The selected slide relationship ID is missing.");
            selected.Remove();
            presentationPart.DeletePart(relationshipId);
            presentationPart.Presentation!.Save();
        });
    }

    public IReadOnlyList<string> Validate(string presentationPath)
    {
        var source = NormalizeExisting(presentationPath);
        ValidateZipEnvelope(source);
        try
        {
            using var document = PresentationDocument.Open(
                source, false, new OpenSettings { MaxCharactersInPart = 8_000_000 });
            return validator.Validate(document)
                .Take(20)
                .Select(error => $"{error.Path?.XPath}: {error.Description}")
                .ToArray();
        }
        catch (PowerPointDocumentException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException)
        {
            throw new PowerPointDocumentException("The PPTX package could not be validated.", exception);
        }
    }

    private static SlideLayoutPart CreatePresentationParts(PresentationPart presentationPart)
    {
        var presentation = presentationPart.Presentation ??= new P.Presentation();

        var slideMasterPart = presentationPart.AddNewPart<SlideMasterPart>();
        var slideLayoutPart = slideMasterPart.AddNewPart<SlideLayoutPart>();

        slideLayoutPart.SlideLayout = new P.SlideLayout(
            new P.CommonSlideData(CreateShapeTree()),
            new P.ColorMapOverride(new D.MasterColorMapping()))
        {
            Type = P.SlideLayoutValues.Blank,
            Preserve = true
        };
        slideLayoutPart.SlideLayout.Save();

        slideMasterPart.SlideMaster = new P.SlideMaster(
            new P.CommonSlideData(CreateShapeTree()),
            CreateColorMap(),
            new P.SlideLayoutIdList(new P.SlideLayoutId
            {
                Id = 2_147_483_649U,
                RelationshipId = slideMasterPart.GetIdOfPart(slideLayoutPart)
            }),
            new P.TextStyles(new P.TitleStyle(), new P.BodyStyle(), new P.OtherStyle()));
        slideMasterPart.SlideMaster.Save();

        var themePart = slideMasterPart.AddNewPart<ThemePart>();
        themePart.Theme = CreateTheme();
        themePart.Theme.Save();

        presentation.SlideMasterIdList = new P.SlideMasterIdList(new P.SlideMasterId
        {
            Id = 2_147_483_648U,
            RelationshipId = presentationPart.GetIdOfPart(slideMasterPart)
        });
        presentation.SlideIdList = new P.SlideIdList();
        presentation.SlideSize = new P.SlideSize
        {
            Cx = SlideWidth,
            Cy = SlideHeight,
            Type = P.SlideSizeValues.Screen16x9
        };
        presentation.NotesSize = new P.NotesSize
        {
            Cx = 6_858_000,
            Cy = 9_144_000
        };
        presentation.DefaultTextStyle = new P.DefaultTextStyle();
        presentation.Save();
        return slideLayoutPart;
    }

    private static P.ShapeTree CreateShapeTree() => new(
        new P.NonVisualGroupShapeProperties(
            new P.NonVisualDrawingProperties { Id = 1U, Name = string.Empty },
            new P.NonVisualGroupShapeDrawingProperties(),
            new P.ApplicationNonVisualDrawingProperties()),
        new P.GroupShapeProperties(new D.TransformGroup()));

    private static P.ColorMap CreateColorMap() => new()
    {
        Background1 = D.ColorSchemeIndexValues.Light1,
        Text1 = D.ColorSchemeIndexValues.Dark1,
        Background2 = D.ColorSchemeIndexValues.Light2,
        Text2 = D.ColorSchemeIndexValues.Dark2,
        Accent1 = D.ColorSchemeIndexValues.Accent1,
        Accent2 = D.ColorSchemeIndexValues.Accent2,
        Accent3 = D.ColorSchemeIndexValues.Accent3,
        Accent4 = D.ColorSchemeIndexValues.Accent4,
        Accent5 = D.ColorSchemeIndexValues.Accent5,
        Accent6 = D.ColorSchemeIndexValues.Accent6,
        Hyperlink = D.ColorSchemeIndexValues.Hyperlink,
        FollowedHyperlink = D.ColorSchemeIndexValues.FollowedHyperlink
    };

    private static D.Theme CreateTheme()
    {
        var colors = new D.ColorScheme(
            new D.Dark1Color(new D.RgbColorModelHex { Val = "000000" }),
            new D.Light1Color(new D.RgbColorModelHex { Val = "FFFFFF" }),
            new D.Dark2Color(new D.RgbColorModelHex { Val = "1F1F1F" }),
            new D.Light2Color(new D.RgbColorModelHex { Val = "F2F2F2" }),
            new D.Accent1Color(new D.RgbColorModelHex { Val = "4472C4" }),
            new D.Accent2Color(new D.RgbColorModelHex { Val = "ED7D31" }),
            new D.Accent3Color(new D.RgbColorModelHex { Val = "A5A5A5" }),
            new D.Accent4Color(new D.RgbColorModelHex { Val = "FFC000" }),
            new D.Accent5Color(new D.RgbColorModelHex { Val = "5B9BD5" }),
            new D.Accent6Color(new D.RgbColorModelHex { Val = "70AD47" }),
            new D.Hyperlink(new D.RgbColorModelHex { Val = "0563C1" }),
            new D.FollowedHyperlinkColor(new D.RgbColorModelHex { Val = "954F72" }))
        { Name = "Personal Office Suite" };

        var fonts = new D.FontScheme(
            new D.MajorFont(
                new D.LatinFont { Typeface = "Arial" },
                new D.EastAsianFont { Typeface = "Arial" },
                new D.ComplexScriptFont { Typeface = "Arial" }),
            new D.MinorFont(
                new D.LatinFont { Typeface = "Arial" },
                new D.EastAsianFont { Typeface = "Arial" },
                new D.ComplexScriptFont { Typeface = "Arial" }))
        { Name = "Personal Office Suite" };

        var fill = new D.SolidFill(new D.SchemeColor { Val = D.SchemeColorValues.PhColor });
        var line = new D.Outline(new D.SolidFill(new D.SchemeColor { Val = D.SchemeColorValues.PhColor }))
        { Width = 9_525 };

        var format = new D.FormatScheme(
            new D.FillStyleList(fill.CloneNode(true), fill.CloneNode(true), new D.NoFill()),
            new D.LineStyleList(line.CloneNode(true), line.CloneNode(true), line.CloneNode(true)),
            new D.EffectStyleList(
                new D.EffectStyle(new D.EffectList()),
                new D.EffectStyle(new D.EffectList()),
                new D.EffectStyle(new D.EffectList())),
            new D.BackgroundFillStyleList(fill.CloneNode(true), fill.CloneNode(true), fill.CloneNode(true)))
        { Name = "Personal Office Suite" };

        return new D.Theme(
            new D.ThemeElements(colors, fonts, format),
            new D.ObjectDefaults(),
            new D.ExtraColorSchemeList())
        { Name = "Personal Office Suite" };
    }

    private static void AppendSlideCore(
        PresentationPart presentationPart,
        SlideLayoutPart layoutPart,
        PowerPointSlideDefinition definition)
    {
        var slideIds = presentationPart.Presentation?.SlideIdList
            ?? throw new PowerPointDocumentException("The presentation slide list is missing.");
        if (slideIds.Elements<P.SlideId>().Count() >= MaximumSlides)
            throw new PowerPointDocumentException($"A presentation may contain at most {MaximumSlides} slides.");

        var slidePart = presentationPart.AddNewPart<SlidePart>();
        slidePart.AddPart(layoutPart);

        var tree = CreateShapeTree();
        tree.Append(CreateTextShape(2U, "Slide title", [definition.Title], 30_00, 914_400, 457_200, 10_058_400, 1_371_600));
        if (definition.Paragraphs.Count > 0)
            tree.Append(CreateTextShape(3U, "Slide body", definition.Paragraphs, 18_00, 914_400, 2_057_400, 10_058_400, 4_114_800));

        slidePart.Slide = new P.Slide(
            new P.CommonSlideData(tree),
            new P.ColorMapOverride(new D.MasterColorMapping()));
        slidePart.Slide.Save();

        var nextId = slideIds.Elements<P.SlideId>()
            .Select(item => item.Id?.Value ?? 255U)
            .DefaultIfEmpty(255U)
            .Max();
        if (nextId >= uint.MaxValue - 1)
            throw new PowerPointDocumentException("No additional slide IDs are available.");

        slideIds.Append(new P.SlideId
        {
            Id = nextId + 1,
            RelationshipId = presentationPart.GetIdOfPart(slidePart)
        });
        presentationPart.Presentation!.Save();
    }

    private static P.Shape CreateTextShape(
        uint id,
        string name,
        IReadOnlyList<string> paragraphs,
        int fontSize,
        long x,
        long y,
        long width,
        long height)
    {
        var body = new P.TextBody(
            new D.BodyProperties { Wrap = D.TextWrappingValues.Square },
            new D.ListStyle());

        foreach (var paragraph in paragraphs)
        {
            body.Append(new D.Paragraph(
                new D.ParagraphProperties { Alignment = D.TextAlignmentTypeValues.Left },
                new D.Run(
                    new D.RunProperties
                    {
                        Language = "en-US",
                        FontSize = fontSize,
                        Bold = fontSize >= 3_000
                    },
                    new D.Text(paragraph)),
                new D.EndParagraphRunProperties { Language = "en-US" }));
        }

        return new P.Shape(
            new P.NonVisualShapeProperties(
                new P.NonVisualDrawingProperties { Id = id, Name = name },
                new P.NonVisualShapeDrawingProperties(new D.ShapeLocks { NoGrouping = true }),
                new P.ApplicationNonVisualDrawingProperties()),
            new P.ShapeProperties(
                new D.Transform2D(
                    new D.Offset { X = x, Y = y },
                    new D.Extents { Cx = width, Cy = height })),
            body);
    }

    private void Mutate(string presentationPath, Action<PresentationPart> mutation)
    {
        var source = NormalizeExisting(presentationPath);
        var temporary = CreateTemporaryPath(source);
        try
        {
            File.Copy(source, temporary);
            using (var document = PresentationDocument.Open(
                temporary, true, new OpenSettings { AutoSave = false, MaxCharactersInPart = 8_000_000 }))
            {
                var presentationPart = document.PresentationPart
                    ?? throw new PowerPointDocumentException("The package has no presentation part.");
                mutation(presentationPart);
                presentationPart.Presentation?.Save();
            }

            ValidatePackage(temporary);
            File.Move(temporary, source, overwrite: true);
        }
        catch (PowerPointDocumentException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or OpenXmlPackageException
                or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new PowerPointDocumentException("The PPTX mutation failed; the original package was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    private void ValidatePackage(string path)
    {
        var errors = Validate(path);
        if (errors.Count > 0)
            throw new PowerPointDocumentException(
                "The PPTX package failed Open XML validation: " + string.Join(" | ", errors.Take(10)));
    }

    private static void ValidateDefinition(PowerPointPresentationDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (string.IsNullOrWhiteSpace(definition.Title) || definition.Title.Length > 255)
            throw new PowerPointDocumentException("Presentation title must contain between 1 and 255 characters.");
        if (definition.Title.Any(char.IsControl))
            throw new PowerPointDocumentException("Presentation title cannot contain control characters.");
        ArgumentNullException.ThrowIfNull(definition.Slides);
        if (definition.Slides.Count is < 1 or > MaximumSlides)
            throw new PowerPointDocumentException($"A presentation must contain between 1 and {MaximumSlides} slides.");
        foreach (var slide in definition.Slides)
            ValidateSlide(slide);
    }

    private static void ValidateSlide(PowerPointSlideDefinition slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (string.IsNullOrWhiteSpace(slide.Title) || slide.Title.Length > MaximumTextLength)
            throw new PowerPointDocumentException("Every slide requires a non-empty title within the supported text limit.");
        if (slide.Title.Any(char.IsControl) || slide.Title.Contains('\u0000'))
            throw new PowerPointDocumentException("Slide title contains unsupported control characters.");
        ArgumentNullException.ThrowIfNull(slide.Paragraphs);
        if (slide.Paragraphs.Count > MaximumParagraphsPerSlide)
            throw new PowerPointDocumentException($"A slide may contain at most {MaximumParagraphsPerSlide} paragraphs.");
        if (slide.Paragraphs.Any(text => text is null || text.Length > MaximumTextLength || text.Any(char.IsControl)))
            throw new PowerPointDocumentException("Slide paragraphs must be bounded and contain no control characters.");
    }

    private static string NormalizeDestination(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase))
            throw new PowerPointDocumentException("Destination must be a valid .pptx file path.");
        try { return Path.GetFullPath(path); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new PowerPointDocumentException("Destination path is invalid.", exception);
        }
    }

    private static string NormalizeExisting(string path)
    {
        var fullPath = NormalizeDestination(path);
        if (!File.Exists(fullPath))
            throw new PowerPointDocumentException("The PPTX presentation does not exist.");
        var info = new FileInfo(fullPath);
        if (info.Length is <= 0 || info.Length > MaximumPackageBytes)
            throw new PowerPointDocumentException($"PPTX package must be between 1 byte and {MaximumPackageBytes} bytes.");
        ValidateZipEnvelope(fullPath);
        return fullPath;
    }

    private static void ValidateZipEnvelope(string path)
    {
        try
        {
            using var archive = ZipFile.OpenRead(path);
            if (archive.Entries.Count is < 1 or > MaximumPackageEntries)
                throw new PowerPointDocumentException("PPTX package entry count is outside the supported limit.");

            long expanded = 0;
            foreach (var entry in archive.Entries)
            {
                var normalized = entry.FullName.Replace('\\', '/');
                if (normalized.StartsWith("/", StringComparison.Ordinal)
                    || Regex.IsMatch(normalized, @"^[A-Za-z]:", RegexOptions.CultureInvariant)
                    || normalized.Split('/').Any(segment => segment is "." or ".."))
                    throw new PowerPointDocumentException("PPTX package contains an unsafe part path.");

                expanded = checked(expanded + entry.Length);
                if (expanded > MaximumExpandedBytes)
                    throw new PowerPointDocumentException("PPTX package exceeds the expanded size limit.");

                if (entry.Length > 0 && entry.CompressedLength == 0)
                    throw new PowerPointDocumentException("PPTX package contains an invalid compressed entry.");
                if (entry.CompressedLength > 0
                    && entry.Length / (double)entry.CompressedLength > MaximumCompressionRatio)
                    throw new PowerPointDocumentException("PPTX package contains an excessive compression ratio.");
                var unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
                if (unixMode == 0xA000)
                    throw new PowerPointDocumentException("PPTX package contains a symbolic-link entry.");
            }
        }
        catch (PowerPointDocumentException) { throw; }
        catch (Exception exception) when (
            exception is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            throw new PowerPointDocumentException("PPTX ZIP package envelope is invalid.", exception);
        }
    }

    private static string CreateTemporaryPath(string target) =>
        Path.Combine(
            Path.GetDirectoryName(target)!,
            "." + Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N") + ".tmp.pptx");

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
