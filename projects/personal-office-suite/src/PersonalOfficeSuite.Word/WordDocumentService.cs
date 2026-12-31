using System.IO.Compression;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;

namespace PersonalOfficeSuite.Word;

/// <summary>
/// Provides the first independently usable DOCX authoring capability.
/// Operations preserve package parts not explicitly modified by this service.
/// </summary>
public sealed class WordDocumentService
{
    public const long MaximumInputFileBytes = 32L * 1024 * 1024;
    public const long MaximumExpandedPackageBytes = 128L * 1024 * 1024;
    public const int MaximumPackageEntries = 4096;
    public const long MaximumCharactersPerXmlPart = 8_000_000;
    public const int MaximumParagraphCount = 5000;
    public const int MaximumParagraphCharacters = 100_000;
    public const int MaximumTotalTextCharacters = 1_000_000;

    private const string FontFamily = "Arial";

    /// <summary>
    /// Creates a new DOCX document. Existing files are not overwritten unless explicitly requested.
    /// The file is written to a same-directory temporary file and moved into place after validation.
    /// </summary>
    public void Create(
        string destinationPath,
        WordDocumentDefinition definition,
        bool overwrite = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ValidateDefinition(definition);

        var fullPath = NormalizeDocxPath(destinationPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new WordDocumentException("The destination directory is invalid.");

        Directory.CreateDirectory(directory);

        if (File.Exists(fullPath) && !overwrite)
        {
            throw new WordDocumentException("The destination already exists. Set overwrite=true to replace it.");
        }

        var temporaryPath = CreateTemporaryPath(fullPath);
        try
        {
            using (var document = WordprocessingDocument.Create(
                temporaryPath,
                WordprocessingDocumentType.Document))
            {
                var mainPart = document.AddMainDocumentPart();
                var body = new Body();

                body.Append(CreateTitleParagraph(definition.Title));
                foreach (var paragraph in definition.Paragraphs)
                {
                    body.Append(CreateBodyParagraph(paragraph));
                }

                body.Append(CreateSectionProperties());
                mainPart.Document = new Document(body);
                mainPart.Document.Save();
            }

            EnsureValidDocxPackage(temporaryPath);
            ValidateWithOpenXmlSdk(temporaryPath);
            File.Move(temporaryPath, fullPath, overwrite);
        }
        catch (WordDocumentException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or ArgumentException
            or InvalidOperationException)
        {
            throw new WordDocumentException("The DOCX document could not be created.", exception);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    /// <summary>
    /// Returns document paragraphs in document order, including paragraphs nested in tables.
    /// </summary>
    public IReadOnlyList<string> ReadParagraphs(string sourcePath)
    {
        var fullPath = NormalizeDocxPath(sourcePath);
        EnsureValidDocxPackage(fullPath);

        try
        {
            using var document = WordprocessingDocument.Open(
                fullPath,
                false,
                CreateOpenSettings());

            var body = GetDocxMainBody(document);

            return body.Descendants<Paragraph>()
                .Select(paragraph => string.Concat(
                    paragraph.Descendants<Text>().Select(text => text.Text)))
                .ToArray();
        }
        catch (WordDocumentException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or ArgumentException
            or InvalidOperationException)
        {
            throw new WordDocumentException("The DOCX document could not be read.", exception);
        }
    }

    /// <summary>
    /// Appends one paragraph while preserving unrelated package parts.
    /// The source is copied to a temporary file first; the original is replaced only after save succeeds.
    /// </summary>
    public void AppendParagraph(string documentPath, WordParagraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ValidateParagraph(paragraph);

        var fullPath = NormalizeDocxPath(documentPath);
        EnsureValidDocxPackage(fullPath);

        var temporaryPath = CreateTemporaryPath(fullPath);
        try
        {
            File.Copy(fullPath, temporaryPath, overwrite: false);

            using (var document = WordprocessingDocument.Open(
                temporaryPath,
                true,
                CreateOpenSettings()))
            {
                var body = GetDocxMainBody(document);

                var sectionProperties = body.Elements<SectionProperties>().LastOrDefault();
                var newParagraph = CreateBodyParagraph(paragraph);

                if (sectionProperties is null)
                {
                    body.Append(newParagraph);
                }
                else
                {
                    body.InsertBefore(newParagraph, sectionProperties);
                }

                document.MainDocumentPart!.Document!.Save();
            }

            EnsureValidDocxPackage(temporaryPath);
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        catch (WordDocumentException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or ArgumentException
            or InvalidOperationException)
        {
            throw new WordDocumentException("The paragraph could not be appended. The original file was retained.", exception);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    /// <summary>
    /// Runs the Open XML SDK validator against the complete package.
    /// This is intended for explicit validation and tests; it is not run automatically
    /// against arbitrary existing files because valid advanced features may be outside this engine's scope.
    /// </summary>
    public IReadOnlyList<string> ValidatePackage(string documentPath)
    {
        var fullPath = NormalizeDocxPath(documentPath);
        EnsureValidDocxPackage(fullPath);

        try
        {
            using var document = WordprocessingDocument.Open(
                fullPath,
                false,
                CreateOpenSettings());

            _ = GetDocxMainBody(document);
            var validator = new OpenXmlValidator();
            return validator.Validate(document)
                .Select(error => $"{error.Path}: {error.Description}")
                .ToArray();
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or OpenXmlPackageException
            or ArgumentException
            or InvalidOperationException)
        {
            throw new WordDocumentException("The DOCX package could not be validated.", exception);
        }
    }

    private static void ValidateDefinition(WordDocumentDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Title))
        {
            throw new WordDocumentException("A document title is required.");
        }

        if (definition.Title.Length > MaximumParagraphCharacters)
        {
            throw new WordDocumentException("The document title exceeds the supported character limit.");
        }

        if (definition.Paragraphs is null)
        {
            throw new WordDocumentException("The paragraph collection cannot be null.");
        }

        if (definition.Paragraphs.Count > MaximumParagraphCount)
        {
            throw new WordDocumentException("The document exceeds the supported paragraph count.");
        }

        long totalCharacters = definition.Title.Length;
        foreach (var paragraph in definition.Paragraphs)
        {
            ValidateParagraph(paragraph);
            totalCharacters += paragraph.Text.Length;
            if (totalCharacters > MaximumTotalTextCharacters)
            {
                throw new WordDocumentException("The document exceeds the supported total text limit.");
            }
        }
    }

    private static void ValidateParagraph(WordParagraph paragraph)
    {
        if (paragraph.Text is null)
        {
            throw new WordDocumentException("Paragraph text cannot be null.");
        }

        if (paragraph.Text.Length > MaximumParagraphCharacters)
        {
            throw new WordDocumentException("A paragraph exceeds the supported character limit.");
        }

        if (paragraph.Text.Any(char.IsControl))
        {
            throw new WordDocumentException("Paragraph text contains control characters. Use separate paragraphs for line breaks.");
        }
    }

    private static string NormalizeDocxPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new WordDocumentException("A document path is required.");
        }

        var fullPath = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(fullPath), ".docx", StringComparison.OrdinalIgnoreCase))
        {
            throw new WordDocumentException("Only .docx files are supported by this capability. Macro-enabled and legacy formats are not accepted.");
        }

        return fullPath;
    }

    private static void EnsureValidDocxPackage(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            throw new WordDocumentException("The DOCX file does not exist.");
        }

        if (file.Length <= 0 || file.Length > MaximumInputFileBytes)
        {
            throw new WordDocumentException($"The DOCX file must be between 1 byte and {MaximumInputFileBytes} bytes.");
        }

        try
        {
            using var archive = ZipFile.OpenRead(path);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaximumPackageEntries)
            {
                throw new WordDocumentException("The DOCX package has an unsupported number of ZIP entries.");
            }

            long expandedBytes = 0;
            var packageEntryNames = new HashSet<string>(StringComparer.Ordinal);

            foreach (var entry in archive.Entries)
            {
                var normalizedName = entry.FullName.Replace('\\', '/');
                if (normalizedName.StartsWith("/", StringComparison.Ordinal)
                    || normalizedName.Split('/').Any(segment => segment == ".."))
                {
                    throw new WordDocumentException("The DOCX package contains an unsafe ZIP entry path.");
                }

                if (!packageEntryNames.Add(normalizedName))
                {
                    throw new WordDocumentException("The DOCX package contains a duplicate ZIP entry path.");
                }

                if (entry.Length > MaximumExpandedPackageBytes - expandedBytes)
                {
                    throw new WordDocumentException("The DOCX package exceeds the expanded-size limit.");
                }

                if (entry.CompressedLength == 0 && entry.Length > 0)
                {
                    throw new WordDocumentException("The DOCX package contains an invalid compressed entry.");
                }

                if (entry.CompressedLength > 0
                    && entry.Length / (double)entry.CompressedLength > 200.0)
                {
                    throw new WordDocumentException("The DOCX package contains an excessive compression ratio.");
                }

                expandedBytes += entry.Length;
            }

            if (archive.GetEntry("[Content_Types].xml") is null)
            {
                throw new WordDocumentException("The package is missing the required content-types manifest.");
            }

            if (archive.Entries.Any(entry =>
                entry.FullName.EndsWith("/vbaProject.bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(entry.FullName, "vbaProject.bin", StringComparison.OrdinalIgnoreCase)
                || entry.FullName.EndsWith("/vbaProjectSignature.bin", StringComparison.OrdinalIgnoreCase)))
            {
                throw new WordDocumentException("Macro-enabled packages are not supported by the DOCX-only capability.");
            }
        }
        catch (InvalidDataException exception)
        {
            throw new WordDocumentException("The file is not a readable DOCX ZIP package.", exception);
        }
    }

    private static Body GetDocxMainBody(WordprocessingDocument document)
    {
        var mainPart = document.MainDocumentPart
            ?? throw new WordDocumentException("The package has no officeDocument main part.");

        const string docxMainPartContentType =
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";

        if (!string.Equals(mainPart.ContentType, docxMainPartContentType, StringComparison.Ordinal))
        {
            throw new WordDocumentException(
                "Only non-macro-enabled DOCX main document parts are supported.");
        }

        return mainPart.Document?.Body
            ?? throw new WordDocumentException("The DOCX package has no main document body.");
    }

    private static OpenSettings CreateOpenSettings() =>
        new()
        {
            AutoSave = false,
            MaxCharactersInPart = MaximumCharactersPerXmlPart
        };

    private static Paragraph CreateTitleParagraph(string title) =>
        new(
            new ParagraphProperties(
                new SpacingBetweenLines { After = "240" }),
            new Run(
                CreateRunProperties(bold: true, italic: false, fontSizeHalfPoints: 32),
                new Text(title) { Space = SpaceProcessingModeValues.Preserve }));

    private static Paragraph CreateBodyParagraph(WordParagraph paragraph) =>
        new(
            new ParagraphProperties(
                new SpacingBetweenLines { After = "160", Line = "276", LineRule = LineSpacingRuleValues.Auto }),
            new Run(
                CreateRunProperties(paragraph.Bold, paragraph.Italic, fontSizeHalfPoints: 22),
                new Text(paragraph.Text) { Space = SpaceProcessingModeValues.Preserve }));

    private static RunProperties CreateRunProperties(
        bool bold,
        bool italic,
        int fontSizeHalfPoints)
    {
        var elements = new List<OpenXmlElement>
        {
            new RunFonts
            {
                Ascii = FontFamily,
                HighAnsi = FontFamily,
                EastAsia = FontFamily,
                ComplexScript = FontFamily
            }
        };

        if (bold)
        {
            elements.Add(new Bold());
        }

        if (italic)
        {
            elements.Add(new Italic());
        }

        elements.Add(new FontSize
        {
            Val = fontSizeHalfPoints.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });

        return new RunProperties(elements.ToArray());
    }

    private static SectionProperties CreateSectionProperties() =>
        new(
            new PageSize { Width = 12240U, Height = 15840U },
            new PageMargin
            {
                Top = 1440,
                Right = 1440,
                Bottom = 1440,
                Left = 1440,
                Header = 720U,
                Footer = 720U,
                Gutter = 0U
            });

    private static string CreateTemporaryPath(string fullPath)
    {
        var directory = Path.GetDirectoryName(fullPath)!;
        var fileName = Path.GetFileName(fullPath);
        return Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");
    }

    private static void ValidateWithOpenXmlSdk(string path)
    {
        using var document = WordprocessingDocument.Open(path, false, CreateOpenSettings());
        _ = GetDocxMainBody(document);
        var errors = new OpenXmlValidator().Validate(document).Take(10).ToArray();
        if (errors.Length > 0)
        {
            var detail = string.Join(Environment.NewLine, errors.Select(error => error.Description));
            throw new WordDocumentException($"The generated DOCX failed Open XML validation:{Environment.NewLine}{detail}");
        }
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
        catch (IOException)
        {
            // Best-effort cleanup. The primary operation result takes precedence.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup. The primary operation result takes precedence.
        }
    }
}
