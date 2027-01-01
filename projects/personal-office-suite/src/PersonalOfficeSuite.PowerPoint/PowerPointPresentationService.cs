using System.IO.Compression;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using D = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace PersonalOfficeSuite.PowerPoint;

/// <summary>
/// Creates and mutates bounded, editable PresentationML (.pptx) packages.
/// The first supported profile is text-only: presentation metadata, slide order,
/// slide titles and body paragraphs. Unknown parts are preserved by copy-on-write
/// mutation; unsupported semantic features are not flattened or rewritten.
/// </summary>
public sealed class PowerPointPresentationService
{
    public const long MaximumInputFileBytes = 64L * 1024 * 1024;
    public const long MaximumExpandedPackageBytes = 256L * 1024 * 1024;
    public const int MaximumPackageEntries = 4096;
    public const int MaximumSlides = 1000;
    public const int MaximumBodyParagraphsPerSlide = 6;
    public const int MaximumTitleCharacters = 1000;
    public const int MaximumParagraphCharacters = 20_000;
    public const int MaximumTotalTextCharacters = 1_000_000;

    private const long SlideWidthEmu = 9_144_000;
    private const long SlideHeightEmu = 5_143_500;

    /// <summary>
    /// Creates a new 16:9 PPTX presentation with at least one slide.
    /// The destination is replaced only when overwrite is explicitly true.
    /// </summary>
    public void Create(
        string destinationPath,
        PowerPointPresentationDefinition definition,
        bool overwrite = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ValidateDefinition(definition);

        var fullPath = NormalizePptxPath(destinationPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new PowerPointPresentationException("The destination directory is invalid.");
        Directory.CreateDirectory(directory);

        if (File.Exists(fullPath) && !overwrite)
        {
            throw new PowerPointPresentationException(
                "The destination already exists. Set overwrite=true to replace it.");
        }

        var temporaryPath = CreateTemporaryPath(fullPath);
        try
        {
            using (var document = PresentationDocument.Create(
                temporaryPath,
                PresentationDocumentType.Presentation))
            {
                var presentationPart = document.AddPresentationPart();
                presentationPart.Presentation = new P.Presentation();
                CreatePresentationParts(presentationPart, definition.Slides[0]);

                var properties = document.PackageProperties;
                properties.Title = definition.Title;
                properties.Creator = "Personal Office Suite";
                properties.Description = "Created by the bounded Personal Office Suite PowerPoint Engine.";

                foreach (var slide in definition.Slides.Skip(1))
                {
                    AppendSlide(document, slide);
                }
            }

            ValidateWithOpenXmlSdk(temporaryPath);
            var actual = ReadPresentation(temporaryPath);
            if (actual.SlideCount != definition.Slides.Count
                || !string.Equals(actual.Title, definition.Title, StringComparison.Ordinal))
            {
                throw new PowerPointPresentationException(
                    "The newly created presentation failed its save/reopen contract.");
            }

            File.Move(temporaryPath, fullPath, overwrite);
        }
        catch (PowerPointPresentationException)
        {
            throw;
        }
        catch (Exception exception) when (IsPackageException(exception))
        {
            throw new PowerPointPresentationException(
                "The PPTX presentation could not be created. The destination was not replaced.",
                exception);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    /// <summary>
    /// Adds one text-only slide. The source package is copied to a same-directory
    /// temporary file and replaced only after reopen and schema validation succeed.
    /// </summary>
    public void AddSlide(string presentationPath, PowerPointSlideDefinition slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ValidateSlide(slide);

        MutateSafely(
            presentationPath,
            "The slide could not be added. The original presentation was retained.",
            document => AppendSlide(document, slide));
    }

    /// <summary>
    /// Reads slide order, titles and text paragraphs from a PPTX package.
    /// Text from each shape is returned as one paragraph in shape order.
    /// </summary>
    public PowerPointPresentationInfo ReadPresentation(string sourcePath)
    {
        var fullPath = NormalizePptxPath(sourcePath);
        EnsureSafePptxPackage(fullPath);

        try
        {
            using var document = PresentationDocument.Open(
                fullPath,
                false,
                CreateOpenSettings());

            var presentationPart = document.PresentationPart
                ?? throw new PowerPointPresentationException("The PPTX package has no presentation part.");
            var presentation = presentationPart.Presentation
                ?? throw new PowerPointPresentationException("The PPTX package has no presentation root.");
            var slideIdList = presentation.SlideIdList
                ?? throw new PowerPointPresentationException("The presentation has no slide list.");

            var slides = new List<PowerPointSlideInfo>();
            var index = 0;
            foreach (var slideId in slideIdList.Elements<P.SlideId>())
            {
                if (slideId.RelationshipId?.Value is not { Length: > 0 } relationshipId)
                {
                    throw new PowerPointPresentationException("A slide entry has no relationship ID.");
                }

                if (presentationPart.GetPartById(relationshipId) is not SlidePart slidePart)
                {
                    throw new PowerPointPresentationException(
                        "A presentation slide relationship points to a non-slide part.");
                }

                var shapes = slidePart.Slide?.CommonSlideData?.ShapeTree?
                    .Elements<P.Shape>()
                    .Where(shape => shape.TextBody is not null)
                    .ToArray() ?? [];

                var text = shapes
                    .Select(shape => shape.TextBody?.InnerText ?? string.Empty)
                    .ToArray();

                var title = text.FirstOrDefault() ?? string.Empty;
                var body = text.Skip(1).ToArray();

                slides.Add(new PowerPointSlideInfo(index, title, body));
                index++;
            }

            var width = presentation.SlideSize?.Cx?.Value ?? SlideWidthEmu;
            var height = presentation.SlideSize?.Cy?.Value ?? SlideHeightEmu;
            var titleText = document.PackageProperties.Title ?? string.Empty;

            return new PowerPointPresentationInfo(
                titleText,
                slides.Count,
                width,
                height,
                slides);
        }
        catch (PowerPointPresentationException)
        {
            throw;
        }
        catch (Exception exception) when (IsPackageException(exception))
        {
            throw new PowerPointPresentationException("The PPTX presentation could not be read.", exception);
        }
    }

    /// <summary>
    /// Runs the Open XML SDK validator against the entire package.
    /// A clean result is schema/relationship validation for the selected SDK version,
    /// not proof of visual parity with Microsoft PowerPoint.
    /// </summary>
    public IReadOnlyList<string> ValidatePackage(string presentationPath)
    {
        var fullPath = NormalizePptxPath(presentationPath);
        EnsureSafePptxPackage(fullPath);

        try
        {
            using var document = PresentationDocument.Open(
                fullPath,
                false,
                CreateOpenSettings());

            var presentationPart = document.PresentationPart
                ?? throw new PowerPointPresentationException("The PPTX package has no presentation part.");
            _ = presentationPart.Presentation
                ?? throw new PowerPointPresentationException("The PPTX package has no presentation root.");

            return new OpenXmlValidator()
                .Validate(document)
                .Select(error => $"{error.Path}: {error.Description}")
                .ToArray();
        }
        catch (PowerPointPresentationException)
        {
            throw;
        }
        catch (Exception exception) when (IsPackageException(exception))
        {
            throw new PowerPointPresentationException("The PPTX package could not be validated.", exception);
        }
    }

    private static void CreatePresentationParts(
        PresentationPart presentationPart,
        PowerPointSlideDefinition firstSlide)
    {
        var masterIds = new P.SlideMasterIdList(
            new P.SlideMasterId
            {
                Id = 2_147_483_648U,
                RelationshipId = "rId1"
            });
        var slideIds = new P.SlideIdList(
            new P.SlideId
            {
                Id = 256U,
                RelationshipId = "rId2"
            });
        var slideSize = new P.SlideSize
        {
            Cx = SlideWidthEmu,
            Cy = SlideHeightEmu,
            Type = P.SlideSizeValues.Screen16x9
        };
        var notesSize = new P.NotesSize
        {
            Cx = 6_858_000,
            Cy = 9_144_000
        };

        presentationPart.Presentation!.Append(
            masterIds,
            slideIds,
            slideSize,
            notesSize,
            new P.DefaultTextStyle());

        var slidePart = CreateSlidePart(presentationPart, firstSlide);
        var slideLayoutPart = CreateSlideLayoutPart(slidePart);
        var slideMasterPart = CreateSlideMasterPart(slideLayoutPart);
        var themePart = CreateTheme(slideMasterPart);

        slideMasterPart.AddPart(slideLayoutPart, "rId1");
        presentationPart.AddPart(slideMasterPart, "rId1");
        presentationPart.AddPart(themePart, "rId5");

        presentationPart.Presentation.Save();
        slidePart.Slide.Save();
        slideLayoutPart.SlideLayout.Save();
        slideMasterPart.SlideMaster.Save();
    }

    private static SlidePart CreateSlidePart(
        PresentationPart presentationPart,
        PowerPointSlideDefinition definition)
    {
        var slidePart = presentationPart.AddNewPart<SlidePart>("rId2");
        slidePart.Slide = CreateSlide(definition);
        return slidePart;
    }

    private static SlideLayoutPart CreateSlideLayoutPart(SlidePart slidePart)
    {
        var slideLayoutPart = slidePart.AddNewPart<SlideLayoutPart>("rId1");
        slideLayoutPart.SlideLayout = new P.SlideLayout(
            new P.CommonSlideData(
                new P.ShapeTree(
                    new P.NonVisualGroupShapeProperties(
                        new P.NonVisualDrawingProperties { Id = 1U, Name = string.Empty },
                        new P.NonVisualGroupShapeDrawingProperties(),
                        new P.ApplicationNonVisualDrawingProperties()),
                    new P.GroupShapeProperties(new D.TransformGroup()),
                    new P.Shape(
                        new P.NonVisualShapeProperties(
                            new P.NonVisualDrawingProperties { Id = 2U, Name = "Title Placeholder" },
                            new P.NonVisualShapeDrawingProperties(new P.ShapeLocks { NoGrouping = true }),
                            new P.ApplicationNonVisualDrawingProperties(new P.PlaceholderShape())),
                        new P.ShapeProperties(),
                        new P.TextBody(
                            new D.BodyProperties(),
                            new D.ListStyle(),
                            new D.Paragraph(new D.EndParagraphRunProperties()))))),
            new P.ColorMapOverride(new P.MasterColorMapping()));
        return slideLayoutPart;
    }

    private static SlideMasterPart CreateSlideMasterPart(SlideLayoutPart slideLayoutPart)
    {
        var slideMasterPart = slideLayoutPart.AddNewPart<SlideMasterPart>("rId1");
        slideMasterPart.SlideMaster = new P.SlideMaster(
            new P.CommonSlideData(
                new P.ShapeTree(
                    new P.NonVisualGroupShapeProperties(
                        new P.NonVisualDrawingProperties { Id = 1U, Name = string.Empty },
                        new P.NonVisualGroupShapeDrawingProperties(),
                        new P.ApplicationNonVisualDrawingProperties()),
                    new P.GroupShapeProperties(new D.TransformGroup()),
                    new P.Shape(
                        new P.NonVisualShapeProperties(
                            new P.NonVisualDrawingProperties { Id = 2U, Name = "Title Placeholder 1" },
                            new P.NonVisualShapeDrawingProperties(new P.ShapeLocks { NoGrouping = true }),
                            new P.ApplicationNonVisualDrawingProperties(
                                new P.PlaceholderShape { Type = P.PlaceholderValues.Title })),
                        new P.ShapeProperties(),
                        new P.TextBody(
                            new D.BodyProperties(),
                            new D.ListStyle(),
                            new D.Paragraph())))),
            new P.ColorMap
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
            },
            new P.SlideLayoutIdList(
                new P.SlideLayoutId { Id = 2_147_483_649U, RelationshipId = "rId1" }),
            new P.TextStyles(new P.TitleStyle(), new P.BodyStyle(), new P.OtherStyle()));
        return slideMasterPart;
    }

    private static ThemePart CreateTheme(SlideMasterPart slideMasterPart)
    {
        var themePart = slideMasterPart.AddNewPart<ThemePart>("rId5");
        var theme = new D.Theme { Name = "Personal Office Suite" };
        var elements = new D.ThemeElements(
            new D.ColorScheme(
                new D.Dark1Color(new D.SystemColor { Val = D.SystemColorValues.WindowText, LastColor = "000000" }),
                new D.Light1Color(new D.SystemColor { Val = D.SystemColorValues.Window, LastColor = "FFFFFF" }),
                new D.Dark2Color(new D.RgbColorModelHex { Val = "1F497D" }),
                new D.Light2Color(new D.RgbColorModelHex { Val = "EEECE1" }),
                new D.Accent1Color(new D.RgbColorModelHex { Val = "4472C4" }),
                new D.Accent2Color(new D.RgbColorModelHex { Val = "ED7D31" }),
                new D.Accent3Color(new D.RgbColorModelHex { Val = "A5A5A5" }),
                new D.Accent4Color(new D.RgbColorModelHex { Val = "FFC000" }),
                new D.Accent5Color(new D.RgbColorModelHex { Val = "5B9BD5" }),
                new D.Accent6Color(new D.RgbColorModelHex { Val = "70AD47" }),
                new D.Hyperlink(new D.RgbColorModelHex { Val = "0563C1" }),
                new D.FollowedHyperlinkColor(new D.RgbColorModelHex { Val = "954F72" }))
            { Name = "Personal Office Suite" },
            new D.FontScheme(
                new D.MajorFont(
                    new D.LatinFont { Typeface = "Aptos Display" },
                    new D.EastAsianFont { Typeface = string.Empty },
                    new D.ComplexScriptFont { Typeface = string.Empty }),
                new D.MinorFont(
                    new D.LatinFont { Typeface = "Aptos" },
                    new D.EastAsianFont { Typeface = string.Empty },
                    new D.ComplexScriptFont { Typeface = string.Empty }))
            { Name = "Personal Office Suite" },
            new D.FormatScheme(
                new D.FillStyleList(
                    new D.SolidFill(new D.SchemeColor { Val = D.SchemeColorValues.PhColor }),
                    new D.GradientFill(
                        new D.GradientStopList(
                            new D.GradientStop(
                                new D.SchemeColor(
                                    new D.Tint { Val = 50000 },
                                    new D.SaturationModulation { Val = 300000 })
                                { Val = D.SchemeColorValues.PhColor })
                            { Position = 0 },
                            new D.GradientStop(
                                new D.SchemeColor(
                                    new D.Tint { Val = 37000 },
                                    new D.SaturationModulation { Val = 300000 })
                                { Val = D.SchemeColorValues.PhColor })
                            { Position = 35000 },
                            new D.GradientStop(
                                new D.SchemeColor(
                                    new D.Tint { Val = 15000 },
                                    new D.SaturationModulation { Val = 350000 })
                                { Val = D.SchemeColorValues.PhColor })
                            { Position = 100000 }),
                        new D.LinearGradientFill { Angle = 16200000, Scaled = true }),
                    new D.NoFill(),
                    new D.PatternFill(),
                    new D.GroupFill()),
                new D.LineStyleList(
                    CreateThemeOutline(),
                    CreateThemeOutline(),
                    CreateThemeOutline()),
                new D.EffectStyleList(
                    new D.EffectStyle(new D.EffectList()),
                    new D.EffectStyle(new D.EffectList()),
                    new D.EffectStyle(new D.EffectList())),
                new D.BackgroundFillStyleList(
                    new D.SolidFill(new D.SchemeColor { Val = D.SchemeColorValues.PhColor }),
                    new D.GradientFill(
                        new D.GradientStopList(
                            new D.GradientStop(
                                new D.SchemeColor(
                                    new D.Tint { Val = 50000 },
                                    new D.SaturationModulation { Val = 300000 })
                                { Val = D.SchemeColorValues.PhColor })
                            { Position = 0 },
                            new D.GradientStop(
                                new D.SchemeColor(
                                    new D.Tint { Val = 37000 },
                                    new D.SaturationModulation { Val = 300000 })
                                { Val = D.SchemeColorValues.PhColor })
                            { Position = 100000 }),
                        new D.LinearGradientFill { Angle = 16200000, Scaled = true }),
                    new D.GradientFill(
                        new D.GradientStopList(
                            new D.GradientStop(
                                new D.SchemeColor(
                                    new D.Tint { Val = 50000 },
                                    new D.SaturationModulation { Val = 300000 })
                                { Val = D.SchemeColorValues.PhColor })
                            { Position = 0 },
                            new D.GradientStop(
                                new D.SchemeColor(
                                    new D.Tint { Val = 37000 },
                                    new D.SaturationModulation { Val = 300000 })
                                { Val = D.SchemeColorValues.PhColor })
                            { Position = 100000 }),
                        new D.LinearGradientFill { Angle = 16200000, Scaled = true })))
            { Name = "Personal Office Suite" });

        theme.Append(elements);
        theme.Append(new D.ObjectDefaults());
        theme.Append(new D.ExtraColorSchemeList());
        themePart.Theme = theme;
        return themePart;
    }

    private static D.Outline CreateThemeOutline() =>
        new(
            new D.SolidFill(
                new D.SchemeColor(
                    new D.Shade { Val = 95000 },
                    new D.SaturationModulation { Val = 105000 })
                { Val = D.SchemeColorValues.PhColor }),
            new D.PresetDash { Val = D.PresetLineDashValues.Solid })
        {
            Width = 9525,
            CapType = D.LineCapValues.Flat,
            CompoundLineType = D.CompoundLineValues.Single,
            Alignment = D.PenAlignmentValues.Center
        };

    private static P.Slide CreateSlide(PowerPointSlideDefinition definition)
    {
        var shapeTree = new P.ShapeTree(
            new P.NonVisualGroupShapeProperties(
                new P.NonVisualDrawingProperties { Id = 1U, Name = string.Empty },
                new P.NonVisualGroupShapeDrawingProperties(),
                new P.ApplicationNonVisualDrawingProperties()),
            new P.GroupShapeProperties(new D.TransformGroup()));

        shapeTree.Append(CreateTextShape(
            2U,
            "Slide Title",
            definition.Title,
            457_200,
            457_200,
            8_229_600,
            914_400,
            3_200,
            bold: true));

        for (var i = 0; i < definition.BodyParagraphs.Count; i++)
        {
            var y = 1_600_000L + (i * 530_000L);
            shapeTree.Append(CreateTextShape(
                (uint)(3 + i),
                $"Body {i + 1}",
                definition.BodyParagraphs[i],
                685_800,
                y,
                7_772_400,
                470_000,
                1_800,
                bold: false));
        }

        return new P.Slide(
            new P.CommonSlideData(shapeTree),
            new P.ColorMapOverride(new P.MasterColorMapping()));
    }

    private static P.Shape CreateTextShape(
        uint id,
        string name,
        string text,
        long x,
        long y,
        long width,
        long height,
        int fontSize,
        bool bold)
    {
        var runProperties = new D.RunProperties
        {
            Language = "en-US",
            FontSize = fontSize,
            Bold = bold
        };

        var paragraph = new D.Paragraph(
            new D.ParagraphProperties { Alignment = D.TextAlignmentTypeValues.Left },
            new D.Run(runProperties, new D.Text(text)
            {
                Space = SpaceProcessingModeValues.Preserve
            }),
            new D.EndParagraphRunProperties { Language = "en-US" });

        return new P.Shape(
            new P.NonVisualShapeProperties(
                new P.NonVisualDrawingProperties { Id = id, Name = name },
                new P.NonVisualShapeDrawingProperties(new P.ShapeLocks { NoGrouping = true }),
                new P.ApplicationNonVisualDrawingProperties()),
            new P.ShapeProperties(
                new D.Transform2D(
                    new D.Offset { X = x, Y = y },
                    new D.Extents { Cx = width, Cy = height }),
                new D.PresetGeometry(new D.AdjustValueList())
                {
                    Preset = D.ShapeTypeValues.Rectangle
                },
                new D.NoFill(),
                new D.Outline(new D.NoFill())),
            new P.TextBody(
                new D.BodyProperties(),
                new D.ListStyle(),
                paragraph));
    }

    private static void AppendSlide(
        PresentationDocument document,
        PowerPointSlideDefinition definition)
    {
        var presentationPart = document.PresentationPart
            ?? throw new PowerPointPresentationException("The presentation part is missing.");
        var presentation = presentationPart.Presentation
            ?? throw new PowerPointPresentationException("The presentation root is missing.");
        var slideIdList = presentation.SlideIdList
            ?? throw new PowerPointPresentationException("The presentation slide list is missing.");

        var existingSlides = slideIdList.Elements<P.SlideId>().ToArray();
        if (existingSlides.Length >= MaximumSlides)
        {
            throw new PowerPointPresentationException(
                $"A presentation cannot contain more than {MaximumSlides} slides in this profile.");
        }

        var slideMasterPart = presentationPart.SlideMasterParts.SingleOrDefault()
            ?? throw new PowerPointPresentationException("The presentation does not have exactly one supported slide master.");
        var layoutPart = slideMasterPart.SlideLayoutParts.SingleOrDefault()
            ?? throw new PowerPointPresentationException("The presentation does not have exactly one supported slide layout.");

        var slidePart = presentationPart.AddNewPart<SlidePart>();
        slidePart.AddPart(layoutPart);
        slidePart.Slide = CreateSlide(definition);
        slidePart.Slide.Save();

        var nextId = existingSlides.Length == 0
            ? 256U
            : checked(existingSlides.Max(item => item.Id!.Value) + 1U);

        slideIdList.Append(new P.SlideId
        {
            Id = nextId,
            RelationshipId = presentationPart.GetIdOfPart(slidePart)
        });

        presentation.Save();
    }

    private void MutateSafely(
        string presentationPath,
        string failureMessage,
        Action<PresentationDocument> mutation)
    {
        ArgumentNullException.ThrowIfNull(mutation);

        var fullPath = NormalizePptxPath(presentationPath);
        EnsureSafePptxPackage(fullPath);
        var temporaryPath = CreateTemporaryPath(fullPath);

        try
        {
            File.Copy(fullPath, temporaryPath, overwrite: false);
            using (var document = PresentationDocument.Open(
                temporaryPath,
                true,
                CreateOpenSettings()))
            {
                mutation(document);
            }

            ValidateWithOpenXmlSdk(temporaryPath);
            _ = ReadPresentation(temporaryPath);
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        catch (PowerPointPresentationException)
        {
            throw;
        }
        catch (Exception exception) when (IsPackageException(exception))
        {
            throw new PowerPointPresentationException(failureMessage, exception);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    private static void ValidateDefinition(PowerPointPresentationDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Title))
        {
            throw new PowerPointPresentationException("A presentation title is required.");
        }

        if (definition.Title.Length > MaximumTitleCharacters)
        {
            throw new PowerPointPresentationException("The presentation title exceeds the supported limit.");
        }

        if (definition.Slides is null || definition.Slides.Count is < 1 or > MaximumSlides)
        {
            throw new PowerPointPresentationException(
                $"The presentation must contain between 1 and {MaximumSlides} slides.");
        }

        long totalCharacters = definition.Title.Length;
        foreach (var slide in definition.Slides)
        {
            ValidateSlide(slide);
            totalCharacters += slide.Title.Length;
            totalCharacters += slide.BodyParagraphs.Sum(paragraph => (long)paragraph.Length);
            if (totalCharacters > MaximumTotalTextCharacters)
            {
                throw new PowerPointPresentationException("The presentation exceeds the supported total text limit.");
            }
        }
    }

    private static void ValidateSlide(PowerPointSlideDefinition slide)
    {
        if (string.IsNullOrWhiteSpace(slide.Title))
        {
            throw new PowerPointPresentationException("Every slide requires a non-empty title.");
        }

        if (slide.Title.Length > MaximumTitleCharacters)
        {
            throw new PowerPointPresentationException("A slide title exceeds the supported character limit.");
        }

        if (slide.BodyParagraphs is null
            || slide.BodyParagraphs.Count > MaximumBodyParagraphsPerSlide)
        {
            throw new PowerPointPresentationException(
                $"A slide may contain at most {MaximumBodyParagraphsPerSlide} body paragraphs.");
        }

        foreach (var paragraph in slide.BodyParagraphs)
        {
            if (paragraph is null || paragraph.Length > MaximumParagraphCharacters)
            {
                throw new PowerPointPresentationException(
                    "A slide paragraph is null or exceeds the supported character limit.");
            }

            if (paragraph.Any(char.IsControl))
            {
                throw new PowerPointPresentationException(
                    "Slide text contains control characters. Use separate body paragraphs for line breaks.");
            }
        }
    }

    private static string NormalizePptxPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new PowerPointPresentationException("A presentation path is required.");
        }

        var fullPath = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(fullPath), ".pptx", StringComparison.OrdinalIgnoreCase))
        {
            throw new PowerPointPresentationException("Only .pptx files are supported by this capability.");
        }

        return fullPath;
    }

    private static void EnsureSafePptxPackage(string path)
    {
        if (!File.Exists(path))
        {
            throw new PowerPointPresentationException("The PPTX file does not exist.");
        }

        var fileInfo = new FileInfo(path);
        if (fileInfo.Length is <= 0 or > MaximumInputFileBytes)
        {
            throw new PowerPointPresentationException("The PPTX file is empty or exceeds the configured input size limit.");
        }

        try
        {
            using var archive = ZipFile.OpenRead(path);
            if (archive.Entries.Count is 0 or > MaximumPackageEntries)
            {
                throw new PowerPointPresentationException("The PPTX archive has an unsupported number of entries.");
            }

            long expandedBytes = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                var normalizedName = entry.FullName.Replace('\\', '/');
                if (normalizedName.StartsWith('/')
                    || normalizedName.Split('/').Any(segment => segment is "." or "..")
                    || !names.Add(normalizedName))
                {
                    throw new PowerPointPresentationException(
                        "The PPTX archive contains an unsafe or duplicate package entry.");
                }

                expandedBytes = checked(expandedBytes + entry.Length);
                if (expandedBytes > MaximumExpandedPackageBytes)
                {
                    throw new PowerPointPresentationException(
                        "The PPTX archive exceeds the configured expanded-size limit.");
                }

                if (entry.Length > 0
                    && (entry.CompressedLength == 0
                        || entry.Length / Math.Max(1, entry.CompressedLength) > 1000))
                {
                    throw new PowerPointPresentationException(
                        "The PPTX archive contains an unsupported compression ratio.");
                }
            }

            if (!names.Contains("[Content_Types].xml")
                || !names.Contains("ppt/presentation.xml"))
            {
                throw new PowerPointPresentationException("The package is not a valid PPTX presentation archive.");
            }
        }
        catch (PowerPointPresentationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            throw new PowerPointPresentationException("The PPTX archive is malformed or cannot be inspected.", exception);
        }
    }

    private static void ValidateWithOpenXmlSdk(string path)
    {
        using var document = PresentationDocument.Open(path, false, CreateOpenSettings());
        var errors = new OpenXmlValidator()
            .Validate(document)
            .Take(10)
            .ToArray();

        if (errors.Length > 0)
        {
            throw new PowerPointPresentationException(
                "The PPTX package failed Open XML validation: "
                + string.Join(" | ", errors.Select(error => $"{error.Path}: {error.Description}")));
        }
    }

    private static OpenSettings CreateOpenSettings() => new()
    {
        AutoSave = false,
        MaxCharactersInPart = 8_000_000
    };

    private static bool IsPackageException(Exception exception) =>
        exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or ArgumentException
            or InvalidOperationException
            or InvalidDataException
            or OverflowException
            or UriFormatException;

    private static string CreateTemporaryPath(string fullPath)
    {
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new PowerPointPresentationException("The destination directory is invalid.");
        return Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Cleanup is best effort; the original package is never deleted here.
        }
    }
}
