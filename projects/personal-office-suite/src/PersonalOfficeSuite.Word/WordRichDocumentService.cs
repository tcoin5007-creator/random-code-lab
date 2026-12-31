using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;

namespace PersonalOfficeSuite.Word;

/// <summary>
/// Creates structured DOCX documents using WordprocessingML parts.
/// This service is intentionally separate from the first-slice service so its richer
/// object model can evolve without changing the original simple paragraph contract.
/// </summary>
public sealed class WordRichDocumentService
{
    private const int TwipsPerInch = 1440;
    private const int TwipsPerPoint = 20;
    private const long MaximumImageBytes = 20L * 1024 * 1024;
    private const int MaximumBlocks = 5000;
    private const int MaximumRunsPerParagraph = 1000;
    private const int MaximumTableRows = 2000;
    private const int MaximumTableColumns = 64;

    private readonly WordDocumentService packageGuard = new();

    public void Create(
        string destinationPath,
        WordRichDocumentDefinition definition,
        bool overwrite = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ValidateDefinition(definition);

        var fullPath = NormalizeDestination(destinationPath);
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
                mainPart.Document = new Document(body);

                EnsureBuiltInStyles(mainPart);

                var bulletNumberId = CreateNumberingDefinition(mainPart, WordListKind.Bullet);
                var numberedNumberId = CreateNumberingDefinition(mainPart, WordListKind.Numbered);

                body.Append(CreateParagraph(
                    mainPart,
                    new WordRichParagraph(definition.Title, StyleId: "Title"),
                    bulletNumberId,
                    numberedNumberId));

                if (definition.IncludeTableOfContents)
                {
                    body.Append(CreateTableOfContentsField());
                }

                foreach (var paragraph in definition.Paragraphs)
                {
                    body.Append(CreateParagraph(mainPart, paragraph, bulletNumberId, numberedNumberId));
                }

                foreach (var table in definition.Tables ?? Array.Empty<WordTableDefinition>())
                {
                    body.Append(CreateTable(table));
                }

                var sectionProperties = CreateSectionProperties(
                    mainPart,
                    definition.PageLayout ?? new WordPageLayout(),
                    definition.HeaderText,
                    definition.FooterText,
                    definition.IncludePageNumber);

                body.Append(sectionProperties);
                mainPart.Document.Save();
                ConfigureFieldsToUpdate(mainPart);
                SetDocumentProperties(document, definition);
            }

            using (var validationDocument = WordprocessingDocument.Open(temporaryPath, false))
            {
                var validationErrors = new OpenXmlValidator()
                    .Validate(validationDocument)
                    .Take(10)
                    .ToArray();

                if (validationErrors.Length > 0)
                {
                    throw new WordDocumentException(
                        "The generated rich DOCX failed Open XML validation: "
                        + string.Join(
                            " | ",
                            validationErrors.Select(error =>
                                $"{error.Path?.XPath}: {error.Description}")));
                }
            }

            packageGuard.ReadParagraphs(temporaryPath);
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
            or InvalidOperationException
            or UriFormatException)
        {
            throw new WordDocumentException("The rich DOCX document could not be created.", exception);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    public void AppendParagraph(string documentPath, WordRichParagraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ValidateRichParagraph(paragraph);

        MutateSafely(documentPath, "The rich paragraph could not be appended.", document =>
        {
            var mainPart = GetMainPart(document);
            EnsureBuiltInStyles(mainPart);
            var bulletId = paragraph.ListKind == WordListKind.Bullet
                ? CreateNumberingDefinition(mainPart, WordListKind.Bullet)
                : 0;
            var numberedId = paragraph.ListKind == WordListKind.Numbered
                ? CreateNumberingDefinition(mainPart, WordListKind.Numbered)
                : 0;

            var body = mainPart.Document!.Body!;
            var sectionProperties = body.Elements<SectionProperties>().LastOrDefault();
            var appended = CreateParagraph(mainPart, paragraph, bulletId, numberedId);
            if (sectionProperties is null)
            {
                body.Append(appended);
            }
            else
            {
                body.InsertBefore(appended, sectionProperties);
            }

            mainPart.Document.Save();
        });
    }

    public void AppendTable(string documentPath, WordTableDefinition table)
    {
        ArgumentNullException.ThrowIfNull(table);
        ValidateRichTable(table);

        MutateSafely(documentPath, "The table could not be appended.", document =>
        {
            var body = GetMainPart(document).Document!.Body!;
            var sectionProperties = body.Elements<SectionProperties>().LastOrDefault();
            var appended = CreateTable(table);
            if (sectionProperties is null)
            {
                body.Append(appended);
            }
            else
            {
                body.InsertBefore(appended, sectionProperties);
            }

            GetMainPart(document).Document!.Save();
        });
    }

    public void InsertPageBreak(string documentPath)
    {
        AppendParagraph(
            documentPath,
            new WordRichParagraph(
                string.Empty,
                StyleId: "Normal",
                PageBreakBefore: true));
    }

    public void UpdatePageLayout(string documentPath, WordPageLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ValidatePageLayout(layout);

        MutateSafely(documentPath, "The page layout could not be updated.", document =>
        {
            var body = GetMainPart(document).Document!.Body!;
            var section = body.Elements<SectionProperties>().LastOrDefault();
            if (section is null)
            {
                section = new SectionProperties();
                body.Append(section);
            }

            var width = ToTwips(layout.WidthInches);
            var height = ToTwips(layout.HeightInches);
            var pageSize = section.GetFirstChild<PageSize>();
            if (pageSize is null)
            {
                pageSize = new PageSize();
                var pageMarginBeforeInsert = section.GetFirstChild<PageMargin>();
                if (pageMarginBeforeInsert is null) section.Append(pageSize);
                else section.InsertBefore(pageSize, pageMarginBeforeInsert);
            }

            pageSize.Width = (uint)(layout.Landscape ? Math.Max(width, height) : Math.Min(width, height));
            pageSize.Height = (uint)(layout.Landscape ? Math.Min(width, height) : Math.Max(width, height));
            pageSize.Orient = layout.Landscape
                ? PageOrientationValues.Landscape
                : PageOrientationValues.Portrait;

            var pageMargin = section.GetFirstChild<PageMargin>();
            if (pageMargin is null)
            {
                pageMargin = new PageMargin();
                section.Append(pageMargin);
            }

            pageMargin.Top = ToTwips(layout.TopMarginInches);
            pageMargin.Right = (uint)ToTwips(layout.RightMarginInches);
            pageMargin.Bottom = ToTwips(layout.BottomMarginInches);
            pageMargin.Left = (uint)ToTwips(layout.LeftMarginInches);
            pageMargin.Header = 720U;
            pageMargin.Footer = 720U;
            pageMargin.Gutter = 0U;

            GetMainPart(document).Document!.Save();
        });
    }

    public void SetDefaultHeader(string documentPath, string? text)
    {
        if (text?.Length is > 20_000 || text?.Any(char.IsControl) == true)
        {
            throw new WordDocumentException("Header text is invalid or too long.");
        }

        MutateSafely(documentPath, "The default header could not be updated.", document =>
        {
            var mainPart = GetMainPart(document);
            var body = mainPart.Document!.Body!;
            var section = body.Elements<SectionProperties>().LastOrDefault();
            if (section is null)
            {
                section = new SectionProperties();
                body.Append(section);
            }

            var existing = section.Elements<HeaderReference>()
                .Where(reference => reference.Type?.Value == HeaderFooterValues.Default)
                .ToList();
            foreach (var reference in existing)
            {
                var relationId = reference.Id?.Value;
                reference.Remove();
                if (relationId is not null
                    && !mainPart.Document!.Descendants<HeaderReference>()
                        .Any(other => other.Id?.Value == relationId))
                {
                    mainPart.DeletePart(relationId);
                }
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                var part = mainPart.AddNewPart<HeaderPart>();
                part.Header = new Header(new Paragraph(
                    new ParagraphProperties(new Justification { Val = JustificationValues.Left }),
                    new Run(new Text(text) { Space = SpaceProcessingModeValues.Preserve })));
                part.Header.Save();

                var reference = new HeaderReference
                {
                    Type = HeaderFooterValues.Default,
                    Id = mainPart.GetIdOfPart(part)
                };
                var firstFooterReference = section.Elements<FooterReference>().FirstOrDefault();
                var pageSize = section.GetFirstChild<PageSize>();
                if (firstFooterReference is not null)
                {
                    section.InsertBefore(reference, firstFooterReference);
                }
                else if (pageSize is not null)
                {
                    section.InsertBefore(reference, pageSize);
                }
                else
                {
                    section.Append(reference);
                }
            }

            mainPart.Document.Save();
        });
    }

    public void SetDefaultFooter(
        string documentPath,
        string? text,
        bool includePageNumber = false)
    {
        if (text?.Length is > 20_000 || text?.Any(char.IsControl) == true)
        {
            throw new WordDocumentException("Footer text is invalid or too long.");
        }

        MutateSafely(documentPath, "The default footer could not be updated.", document =>
        {
            var mainPart = GetMainPart(document);
            var body = mainPart.Document!.Body!;
            var section = body.Elements<SectionProperties>().LastOrDefault();
            if (section is null)
            {
                section = new SectionProperties();
                body.Append(section);
            }

            var existing = section.Elements<FooterReference>()
                .Where(reference => reference.Type?.Value == HeaderFooterValues.Default)
                .ToList();
            foreach (var reference in existing)
            {
                var relationId = reference.Id?.Value;
                reference.Remove();
                if (relationId is not null
                    && !mainPart.Document!.Descendants<FooterReference>()
                        .Any(other => other.Id?.Value == relationId))
                {
                    mainPart.DeletePart(relationId);
                }
            }

            if (!string.IsNullOrWhiteSpace(text) || includePageNumber)
            {
                var part = mainPart.AddNewPart<FooterPart>();
                var paragraph = new Paragraph(
                    new ParagraphProperties(new Justification { Val = JustificationValues.Right }));
                if (!string.IsNullOrWhiteSpace(text))
                {
                    paragraph.Append(new Run(new Text(text)
                    {
                        Space = SpaceProcessingModeValues.Preserve
                    }));
                }

                if (includePageNumber)
                {
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        paragraph.Append(new Run(new Text(" ")
                        {
                            Space = SpaceProcessingModeValues.Preserve
                        }));
                    }

                    paragraph.Append(CreatePageNumberField());
                }

                part.Footer = new Footer(paragraph);
                part.Footer.Save();

                var reference = new FooterReference
                {
                    Type = HeaderFooterValues.Default,
                    Id = mainPart.GetIdOfPart(part)
                };
                var pageSize = section.GetFirstChild<PageSize>();
                if (pageSize is not null) section.InsertBefore(reference, pageSize);
                else section.Append(reference);
            }

            mainPart.Document.Save();
        });
    }

    public WordDocumentInspection Inspect(string documentPath)
    {
        var fullPath = NormalizeExistingDocx(documentPath);

        try
        {
            using var document = WordprocessingDocument.Open(
                fullPath,
                false,
                new OpenSettings { MaxCharactersInPart = WordDocumentService.MaximumCharactersPerXmlPart });

            var mainPart = document.MainDocumentPart
                ?? throw new WordDocumentException("The package has no main document part.");
            var mainDocument = mainPart.Document
                ?? throw new WordDocumentException("The package has no main document XML.");
            var body = mainDocument.Body
                ?? throw new WordDocumentException("The package has no document body.");

            return new WordDocumentInspection(
                mainPart.ContentType,
                body.Descendants<Paragraph>()
                    .Select(paragraph => string.Concat(paragraph.Descendants<Text>().Select(text => text.Text)))
                    .ToArray(),
                body.Descendants<Table>().Count(),
                mainDocument.Descendants<Hyperlink>().Count(),
                mainDocument.Descendants<BookmarkStart>().Count(),
                mainPart.WordprocessingCommentsPart?.Comments?.Elements<Comment>().Count() ?? 0,
                mainPart.FootnotesPart?.Footnotes?.Elements<Footnote>().Count(note => note.Id?.Value is > 0) ?? 0,
                mainPart.EndnotesPart?.Endnotes?.Elements<Endnote>().Count(note => note.Id?.Value is > 0) ?? 0,
                mainPart.ImageParts.Count(),
                mainPart.HeaderParts.Count(),
                mainPart.FooterParts.Count(),
                mainDocument.Descendants<InsertedRun>().Count(),
                mainDocument.Descendants<DeletedRun>().Count(),
                mainDocument.Descendants<FieldCode>().Any(field =>
                    field.Text.Contains("TOC", StringComparison.OrdinalIgnoreCase)));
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
            throw new WordDocumentException("The rich DOCX document could not be inspected.", exception);
        }
    }

    public void AddCommentToFirstParagraph(
        string documentPath,
        string author,
        string initials,
        string commentText)
    {
        if (string.IsNullOrWhiteSpace(author) || string.IsNullOrWhiteSpace(commentText))
        {
            throw new WordDocumentException("Comment author and text are required.");
        }

        if (author.Length > 255 || initials.Length > 9 || commentText.Length > 20_000)
        {
            throw new WordDocumentException("Comment metadata or text exceeds the supported limit.");
        }

        MutateSafely(documentPath, "The comment could not be added.", document =>
        {
            var mainPart = GetMainPart(document);
            var paragraph = mainPart.Document!.Body!.Descendants<Paragraph>().FirstOrDefault()
                ?? throw new WordDocumentException("The document contains no paragraph to annotate.");

            var commentsPart = mainPart.WordprocessingCommentsPart
                ?? mainPart.AddNewPart<WordprocessingCommentsPart>();
            var comments = commentsPart.Comments ??= new Comments();

            var id = NextCommentId(comments).ToString(CultureInfo.InvariantCulture);
            var comment = new Comment
            {
                Id = id,
                Author = author,
                Initials = initials,
                Date = DateTime.UtcNow
            };
            comment.AppendChild(new Paragraph(new Run(new Text(commentText)
            {
                Space = SpaceProcessingModeValues.Preserve
            })));
            comments.AppendChild(comment);

            var firstRun = paragraph.Elements<Run>().FirstOrDefault();
            if (firstRun is null)
            {
                firstRun = new Run(new Text(string.Empty));
                paragraph.Append(firstRun);
            }

            paragraph.InsertBefore(new CommentRangeStart { Id = id }, firstRun);
            var lastRun = paragraph.Elements<Run>().Last();
            var rangeEnd = paragraph.InsertAfter(new CommentRangeEnd { Id = id }, lastRun);
            paragraph.InsertAfter(new Run(new CommentReference { Id = id }), rangeEnd);

            comments.Save();
            mainPart.Document.Save();
        });
    }

    public void AddFootnoteToFirstParagraph(string documentPath, string footnoteText)
    {
        AddNoteToFirstParagraph(documentPath, footnoteText, isEndnote: false);
    }

    public void AddEndnoteToFirstParagraph(string documentPath, string endnoteText)
    {
        AddNoteToFirstParagraph(documentPath, endnoteText, isEndnote: true);
    }

    public int ReplaceText(string documentPath, string find, string replacement)
    {
        if (string.IsNullOrEmpty(find))
        {
            throw new WordDocumentException("The search text cannot be empty.");
        }

        if (replacement is null || replacement.Length > WordDocumentService.MaximumParagraphCharacters)
        {
            throw new WordDocumentException("The replacement text is invalid or too long.");
        }

        if (replacement.Any(char.IsControl))
        {
            throw new WordDocumentException("Replacement text cannot contain control characters.");
        }

        var replaced = 0;
        MutateSafely(documentPath, "Text replacement failed.", document =>
        {
            var mainPart = GetMainPart(document);
            foreach (var paragraph in mainPart.Document!.Body!.Descendants<Paragraph>())
            {
                replaced += ReplaceTextAcrossRuns(paragraph, find, replacement);
            }

            mainPart.Document.Save();
        });

        return replaced;
    }

    public void AddTrackedInsertionToFirstParagraph(
        string documentPath,
        string text,
        string author,
        DateTimeOffset? timestamp = null)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > WordDocumentService.MaximumParagraphCharacters)
        {
            throw new WordDocumentException("Tracked insertion text is empty or too long.");
        }

        if (text.Any(char.IsControl))
        {
            throw new WordDocumentException("Tracked insertion text contains control characters.");
        }

        MutateSafely(documentPath, "The tracked insertion could not be added.", document =>
        {
            var mainPart = GetMainPart(document);
            var paragraph = mainPart.Document!.Body!.Descendants<Paragraph>().FirstOrDefault()
                ?? throw new WordDocumentException("The document contains no paragraph to edit.");

            var nextId = NextRevisionId(mainPart.Document);
            var insertion = new InsertedRun
            {
                Id = nextId.ToString(CultureInfo.InvariantCulture),
                Author = string.IsNullOrWhiteSpace(author) ? "Personal Office Suite" : author,
                Date = (timestamp ?? DateTimeOffset.UtcNow).UtcDateTime
            };
            insertion.AppendChild(new Run(new Text(text)
            {
                Space = SpaceProcessingModeValues.Preserve
            }));
            paragraph.Append(insertion);

            EnableTrackRevisions(mainPart);
            mainPart.Document.Save();
        });
    }

    public bool ReplaceFirstTextWithTrackedChanges(
        string documentPath,
        string find,
        string replacement,
        string author,
        DateTimeOffset? timestamp = null)
    {
        if (string.IsNullOrEmpty(find))
        {
            throw new WordDocumentException("The tracked-change search text cannot be empty.");
        }

        if (replacement is null || replacement.Length > WordDocumentService.MaximumParagraphCharacters
            || replacement.Any(char.IsControl))
        {
            throw new WordDocumentException("Tracked-change replacement text is invalid or too long.");
        }

        if (author?.Length > 255)
        {
            throw new WordDocumentException("Revision author must be at most 255 characters.");
        }

        var replaced = false;
        MutateSafely(documentPath, "The tracked replacement could not be applied.", document =>
        {
            var mainPart = GetMainPart(document);
            var root = mainPart.Document!;
            foreach (var paragraph in root.Body!.Descendants<Paragraph>())
            {
                foreach (var textNode in paragraph.Descendants<Text>().ToArray())
                {
                    var source = textNode.Text ?? string.Empty;
                    var matchIndex = source.IndexOf(find, StringComparison.Ordinal);
                    if (matchIndex < 0)
                    {
                        continue;
                    }

                    var run = textNode.Ancestors<Run>().FirstOrDefault();
                    if (run is null || run.Parent != paragraph
                        || run.Descendants<Text>().Count() != 1
                        || run.ChildElements.Any(child => child is not RunProperties and not Text))
                    {
                        throw new WordDocumentException(
                            "Tracked replacement is limited to a single plain-text run; the original document was retained.");
                    }

                    var prefix = source[..matchIndex];
                    var matchedText = source.Substring(matchIndex, find.Length);
                    var suffix = source[(matchIndex + find.Length)..];
                    var properties = run.RunProperties?.CloneNode(true) as RunProperties;

                    if (prefix.Length > 0)
                    {
                        paragraph.InsertBefore(CreateRunWithText(properties, prefix), run);
                    }

                    var revisionId = NextRevisionId(root);
                    var deleted = new DeletedRun
                    {
                        Id = revisionId.ToString(CultureInfo.InvariantCulture),
                        Author = string.IsNullOrWhiteSpace(author) ? "Personal Office Suite" : author,
                        Date = (timestamp ?? DateTimeOffset.UtcNow).UtcDateTime
                    };
                    var deletedContent = new Run();
                    if (properties is not null)
                    {
                        deletedContent.Append(properties.CloneNode(true));
                    }
                    deletedContent.Append(new DeletedText(matchedText)
                    {
                        Space = SpaceProcessingModeValues.Preserve
                    });
                    deleted.AppendChild(deletedContent);
                    paragraph.InsertBefore(deleted, run);

                    var inserted = new InsertedRun
                    {
                        Id = (revisionId + 1).ToString(CultureInfo.InvariantCulture),
                        Author = string.IsNullOrWhiteSpace(author) ? "Personal Office Suite" : author,
                        Date = (timestamp ?? DateTimeOffset.UtcNow).UtcDateTime
                    };
                    inserted.AppendChild(CreateRunWithText(properties, replacement));
                    paragraph.InsertBefore(inserted, run);

                    if (suffix.Length > 0)
                    {
                        paragraph.InsertBefore(CreateRunWithText(properties, suffix), run);
                    }

                    run.Remove();
                    EnableTrackRevisions(mainPart);
                    root.Save();
                    replaced = true;
                    return;
                }
            }
        });

        return replaced;
    }

    private static Run CreateRunWithText(RunProperties? properties, string text)
    {
        var run = new Run();
        if (properties is not null)
        {
            run.Append(properties.CloneNode(true));
        }

        run.Append(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        return run;
    }

    private static void EnableTrackRevisions(MainDocumentPart mainPart)
    {
        var settingsPart = mainPart.DocumentSettingsPart
            ?? mainPart.AddNewPart<DocumentSettingsPart>();
        var settings = settingsPart.Settings ??= new Settings();
        if (settings.GetFirstChild<TrackRevisions>() is null)
        {
            var updateFields = settings.GetFirstChild<UpdateFieldsOnOpen>();
            var trackRevisions = new TrackRevisions();
            if (updateFields is null)
            {
                settings.Append(trackRevisions);
            }
            else
            {
                // TrackRevisions precedes UpdateFieldsOnOpen in the CT_Settings sequence.
                settings.InsertBefore(trackRevisions, updateFields);
            }
        }
        settings.Save();
    }

    public int AcceptAllTrackedChanges(string documentPath)
    {
        var changed = 0;
        MutateSafely(documentPath, "Tracked changes could not be accepted.", document =>
        {
            var root = GetMainPart(document).Document!;
            foreach (var insertion in root.Descendants<InsertedRun>().ToList())
            {
                var parent = insertion.Parent;
                if (parent is null) continue;
                foreach (var child in insertion.ChildElements.ToList())
                {
                    parent.InsertBefore(child.CloneNode(true), insertion);
                }
                insertion.Remove();
                changed++;
            }

            foreach (var deletion in root.Descendants<DeletedRun>().ToList())
            {
                deletion.Remove();
                changed++;
            }

            foreach (var moveFrom in root.Descendants<MoveFromRun>().ToList())
            {
                moveFrom.Remove();
                changed++;
            }

            foreach (var moveTo in root.Descendants<MoveToRun>().ToList())
            {
                var parent = moveTo.Parent;
                if (parent is null) continue;
                foreach (var child in moveTo.ChildElements.ToList())
                {
                    parent.InsertBefore(child.CloneNode(true), moveTo);
                }
                moveTo.Remove();
                changed++;
            }

            root.Save();
        });

        return changed;
    }

    public int RejectAllTrackedChanges(string documentPath)
    {
        var changed = 0;
        MutateSafely(documentPath, "Tracked changes could not be rejected.", document =>
        {
            var root = GetMainPart(document).Document!;
            foreach (var insertion in root.Descendants<InsertedRun>().ToList())
            {
                insertion.Remove();
                changed++;
            }

            foreach (var deletion in root.Descendants<DeletedRun>().ToList())
            {
                var parent = deletion.Parent;
                if (parent is null) continue;

                foreach (var child in deletion.ChildElements.ToList())
                {
                    if (child is Run deletedContent)
                    {
                        var replacement = (Run)deletedContent.CloneNode(true);
                        foreach (var deletedText in replacement.Descendants<DeletedText>().ToList())
                        {
                            var text = new Text(deletedText.Text)
                            {
                                Space = deletedText.Space
                            };
                            deletedText.InsertAfterSelf(text);
                            deletedText.Remove();
                        }
                        parent.InsertBefore(replacement, deletion);
                    }
                    else
                    {
                        throw new WordDocumentException(
                            "Rejecting this revision requires unsupported deleted-run content; the original document was retained.");
                    }
                }

                deletion.Remove();
                changed++;
            }

            foreach (var moveFrom in root.Descendants<MoveFromRun>().ToList())
            {
                var parent = moveFrom.Parent;
                if (parent is null) continue;
                foreach (var child in moveFrom.ChildElements.ToList())
                {
                    parent.InsertBefore(child.CloneNode(true), moveFrom);
                }
                moveFrom.Remove();
                changed++;
            }

            foreach (var moveTo in root.Descendants<MoveToRun>().ToList())
            {
                moveTo.Remove();
                changed++;
            }

            root.Save();
        });

        return changed;
    }

    public void AddBookmarkToFirstParagraph(string documentPath, string bookmarkName)
    {
        if (!Regex.IsMatch(bookmarkName, "^[A-Za-z_][A-Za-z0-9_]{0,39}$", RegexOptions.CultureInvariant))
        {
            throw new WordDocumentException("Bookmark name must start with a letter or underscore and contain only letters, digits and underscores.");
        }

        MutateSafely(documentPath, "The bookmark could not be added.", document =>
        {
            var mainPart = GetMainPart(document);
            var paragraph = mainPart.Document!.Body!.Descendants<Paragraph>().FirstOrDefault()
                ?? throw new WordDocumentException("The document contains no paragraph to bookmark.");

            var id = (mainPart.Document.Descendants<BookmarkStart>()
                .Select(item => int.TryParse(item.Id?.Value, out var value) ? value : 0)
                .DefaultIfEmpty(0)
                .Max() + 1).ToString(CultureInfo.InvariantCulture);

            var bookmarkStart = new BookmarkStart { Id = id, Name = bookmarkName };
            if (paragraph.ParagraphProperties is not null)
            {
                paragraph.InsertAfter(bookmarkStart, paragraph.ParagraphProperties);
            }
            else
            {
                paragraph.PrependChild(bookmarkStart);
            }
            paragraph.Append(new BookmarkEnd { Id = id });
            mainPart.Document.Save();
        });
    }

    public void AddExternalHyperlinkToFirstParagraph(
        string documentPath,
        string displayText,
        string targetUrl)
    {
        if (string.IsNullOrWhiteSpace(displayText) || displayText.Length > 10_000)
        {
            throw new WordDocumentException("Hyperlink display text is required and must be at most 10,000 characters.");
        }

        if (!Uri.TryCreate(targetUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("https" or "http"))
        {
            throw new WordDocumentException("Only absolute HTTP and HTTPS hyperlinks are accepted.");
        }

        MutateSafely(documentPath, "The hyperlink could not be added.", document =>
        {
            var mainPart = GetMainPart(document);
            var paragraph = mainPart.Document!.Body!.Descendants<Paragraph>().FirstOrDefault()
                ?? throw new WordDocumentException("The document contains no paragraph for the hyperlink.");

            var relationship = mainPart.AddHyperlinkRelationship(uri, isExternal: true);
            var hyperlink = new Hyperlink(
                new Run(
                    new RunProperties(
                        new Color { Val = "0563C1" },
                        new Underline { Val = UnderlineValues.Single }),
                    new Text(displayText) { Space = SpaceProcessingModeValues.Preserve }))
            {
                Id = relationship.Id,
                History = true
            };

            paragraph.Append(hyperlink);
            mainPart.Document.Save();
        });
    }

    public void AddImageToFirstParagraph(
        string documentPath,
        string imagePath,
        string altText,
        double widthInches,
        double heightInches)
    {
        if (string.IsNullOrWhiteSpace(altText) || altText.Length > 1000)
        {
            throw new WordDocumentException("Image alternative text is required and must be at most 1,000 characters.");
        }

        if (!double.IsFinite(widthInches) || !double.IsFinite(heightInches)
            || widthInches is < 0.1 or > 10
            || heightInches is < 0.1 or > 10)
        {
            throw new WordDocumentException("Image dimensions must be between 0.1 and 10 inches.");
        }

        var fullImagePath = Path.GetFullPath(imagePath);
        var info = new FileInfo(fullImagePath);
        if (!info.Exists || info.Length <= 0 || info.Length > MaximumImageBytes)
        {
            throw new WordDocumentException($"Image files must exist and be no larger than {MaximumImageBytes} bytes.");
        }

        var header = new byte[8];
        using (var source = File.OpenRead(fullImagePath))
        {
            var read = source.Read(header, 0, header.Length);
            if (read < 3)
            {
                throw new WordDocumentException("The image file is truncated or unsupported.");
            }
        }

        PartTypeInfo imageType;
        if (header.SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            imageType = ImagePartType.Png;
        }
        else if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            imageType = ImagePartType.Jpeg;
        }
        else
        {
            throw new WordDocumentException("Only PNG and JPEG images are accepted. SVG and active formats are not supported.");
        }

        MutateSafely(documentPath, "The image could not be inserted.", document =>
        {
            var mainPart = GetMainPart(document);
            var paragraph = mainPart.Document!.Body!.Descendants<Paragraph>().FirstOrDefault()
                ?? throw new WordDocumentException("The document contains no paragraph for the image.");

            var imagePart = mainPart.AddImagePart(imageType);
            using (var imageStream = File.OpenRead(fullImagePath))
            {
                imagePart.FeedData(imageStream);
            }

            var relationshipId = mainPart.GetIdOfPart(imagePart);
            var cx = checked((long)Math.Round(widthInches * 914400, MidpointRounding.AwayFromZero));
            var cy = checked((long)Math.Round(heightInches * 914400, MidpointRounding.AwayFromZero));
            var drawingId = mainPart.Document.Descendants<DW.DocProperties>()
                .Select(item => item.Id?.Value ?? 0U)
                .DefaultIfEmpty(0U)
                .Max() + 1U;

            var picture = new PIC.Picture(
                new PIC.NonVisualPictureProperties(
                    new PIC.NonVisualDrawingProperties
                    {
                        Id = 0U,
                        Name = Path.GetFileName(fullImagePath),
                        Description = altText
                    },
                    new PIC.NonVisualPictureDrawingProperties()),
                new PIC.BlipFill(
                    new A.Blip { Embed = relationshipId },
                    new A.Stretch(new A.FillRectangle())),
                new PIC.ShapeProperties(
                    new A.Transform2D(
                        new A.Offset { X = 0L, Y = 0L },
                        new A.Extents { Cx = cx, Cy = cy }),
                    new A.PresetGeometry(new A.AdjustValueList())
                    {
                        Preset = A.ShapeTypeValues.Rectangle
                    }));

            var drawing = new Drawing(
                new DW.Inline(
                    new DW.Extent { Cx = cx, Cy = cy },
                    new DW.EffectExtent
                    {
                        LeftEdge = 0L,
                        TopEdge = 0L,
                        RightEdge = 0L,
                        BottomEdge = 0L
                    },
                    new DW.DocProperties
                    {
                        Id = drawingId,
                        Name = Path.GetFileName(fullImagePath),
                        Description = altText
                    },
                    new DW.NonVisualGraphicFrameDrawingProperties(
                        new A.GraphicFrameLocks { NoChangeAspect = true }),
                    new A.Graphic(
                        new A.GraphicData(picture)
                        {
                            Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture"
                        }))
                {
                    DistanceFromTop = 0U,
                    DistanceFromBottom = 0U,
                    DistanceFromLeft = 0U,
                    DistanceFromRight = 0U
                });

            paragraph.Append(new Run(drawing));
            mainPart.Document.Save();
        });
    }

    private static void AddNoteToFirstParagraph(
        string documentPath,
        string noteText,
        bool isEndnote)
    {
        if (string.IsNullOrWhiteSpace(noteText) || noteText.Length > 20_000)
        {
            throw new WordDocumentException("Footnote or endnote text is required and must be at most 20,000 characters.");
        }

        MutateSafely(documentPath, "The note could not be added.", document =>
        {
            var mainPart = GetMainPart(document);
            EnsureBuiltInStyles(mainPart);
            var paragraph = mainPart.Document!.Body!.Descendants<Paragraph>().FirstOrDefault()
                ?? throw new WordDocumentException("The document contains no paragraph for the note.");

            if (isEndnote)
            {
                var part = mainPart.EndnotesPart ?? mainPart.AddNewPart<EndnotesPart>();
                var endnotes = part.Endnotes ??= new Endnotes();

                var id = NextNoteId(endnotes.Elements<Endnote>().Select(note => checked((int)(note.Id?.Value ?? 0))));
                endnotes.Append(new Endnote(
                    new Paragraph(
                        new ParagraphProperties(new ParagraphStyleId { Val = "FootnoteText" }),
                        new Run(
                            new RunProperties(new RunStyle { Val = "EndnoteReference" }),
                            new EndnoteReferenceMark()),
                        new Run(new Text(noteText) { Space = SpaceProcessingModeValues.Preserve })))
                {
                    Id = id
                });
                paragraph.Append(new Run(
                    new RunProperties(new RunStyle { Val = "EndnoteReference" }),
                    new EndnoteReference { Id = id }));
                endnotes.Save();
            }
            else
            {
                var part = mainPart.FootnotesPart ?? mainPart.AddNewPart<FootnotesPart>();
                var footnotes = part.Footnotes ??= new Footnotes();

                var id = NextNoteId(footnotes.Elements<Footnote>().Select(note => checked((int)(note.Id?.Value ?? 0))));
                footnotes.Append(new Footnote(
                    new Paragraph(
                        new ParagraphProperties(new ParagraphStyleId { Val = "FootnoteText" }),
                        new Run(
                            new RunProperties(new RunStyle { Val = "FootnoteReference" }),
                            new FootnoteReferenceMark()),
                        new Run(new Text(noteText) { Space = SpaceProcessingModeValues.Preserve })))
                {
                    Id = id
                });
                paragraph.Append(new Run(
                    new RunProperties(new RunStyle { Val = "FootnoteReference" }),
                    new FootnoteReference { Id = id }));
                footnotes.Save();
            }

            mainPart.Document.Save();
        });
    }

    private static void MutateSafely(
        string documentPath,
        string operationError,
        Action<WordprocessingDocument> mutation)
    {
        var fullPath = NormalizeExistingDocx(documentPath);
        var packageGuard = new WordDocumentService();
        _ = packageGuard.ReadParagraphs(fullPath);

        var temporaryPath = CreateTemporaryPath(fullPath);
        try
        {
            File.Copy(fullPath, temporaryPath, overwrite: false);
            using (var document = WordprocessingDocument.Open(
                temporaryPath,
                true,
                new OpenSettings
                {
                    AutoSave = false,
                    MaxCharactersInPart = WordDocumentService.MaximumCharactersPerXmlPart
                }))
            {
                var mainPart = GetMainPart(document);
                if (!string.Equals(
                    mainPart.ContentType,
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml",
                    StringComparison.Ordinal))
                {
                    throw new WordDocumentException("Only macro-free DOCX documents can be edited.");
                }

                mutation(document);
            }

            var errors = packageGuard.ValidatePackage(temporaryPath);
            if (errors.Count > 0)
            {
                throw new WordDocumentException(
                    "The edited DOCX failed Open XML validation: " + string.Join(" | ", errors.Take(10)));
            }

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
            or InvalidOperationException
            or UriFormatException)
        {
            throw new WordDocumentException(operationError + " The original document was retained.", exception);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    private static Paragraph CreateParagraph(
        MainDocumentPart mainPart,
        WordRichParagraph model,
        int bulletNumberId,
        int numberedNumberId)
    {
        var paragraph = new Paragraph();
        var properties = new ParagraphProperties();

        if (!string.IsNullOrWhiteSpace(model.StyleId))
        {
            properties.Append(new ParagraphStyleId { Val = model.StyleId });
        }

        if (model.KeepWithNext)
        {
            properties.Append(new KeepNext());
        }

        if (model.PageBreakBefore)
        {
            properties.Append(new PageBreakBefore());
        }

        if (model.ListKind != WordListKind.None)
        {
            var numberId = model.ListKind == WordListKind.Bullet ? bulletNumberId : numberedNumberId;
            properties.Append(new NumberingProperties(
                new NumberingLevelReference { Val = 0 },
                new NumberingId { Val = numberId }));
        }

        if (model.SpacingBeforePoints.HasValue || model.SpacingAfterPoints.HasValue)
        {
            properties.Append(new SpacingBetweenLines
            {
                Before = model.SpacingBeforePoints.HasValue
                    ? (model.SpacingBeforePoints.Value * TwipsPerPoint).ToString(CultureInfo.InvariantCulture)
                    : null,
                After = model.SpacingAfterPoints.HasValue
                    ? (model.SpacingAfterPoints.Value * TwipsPerPoint).ToString(CultureInfo.InvariantCulture)
                    : null
            });
        }

        properties.Append(new Justification
        {
            Val = model.Alignment switch
            {
                WordParagraphAlignment.Center => JustificationValues.Center,
                WordParagraphAlignment.Right => JustificationValues.Right,
                WordParagraphAlignment.Justify => JustificationValues.Both,
                _ => JustificationValues.Left
            }
        });

        if (model.OutlineLevel.HasValue)
        {
            if (model.OutlineLevel.Value is < 0 or > 8)
            {
                throw new WordDocumentException("Outline level must be between 0 and 8.");
            }

            properties.Append(new OutlineLevel { Val = model.OutlineLevel.Value });
        }

        paragraph.Append(properties);

        if (model.OutlineLevel is < 0 or > 8)
        {
            throw new WordDocumentException("Outline level must be between 0 and 8.");
        }

        if (model.Runs is { Count: > 0 })
        {
            if (model.Runs.Count > MaximumRunsPerParagraph)
            {
                throw new WordDocumentException("A paragraph contains too many rich-text runs.");
            }

            foreach (var run in model.Runs)
            {
                paragraph.Append(CreateRichRun(mainPart, run));
            }
        }
        else
        {
            paragraph.Append(new Run(new Text(model.Text ?? string.Empty)
            {
                Space = SpaceProcessingModeValues.Preserve
            }));
        }

        return paragraph;
    }

    private static OpenXmlElement CreateRichRun(MainDocumentPart mainPart, WordRichRun model)
    {
        if (model.Text is null)
        {
            throw new WordDocumentException("Rich run text cannot be null.");
        }

        if (model.Text.Length > WordDocumentService.MaximumParagraphCharacters || model.Text.Any(char.IsControl))
        {
            throw new WordDocumentException("Rich run text is invalid or too long.");
        }

        var runProperties = new RunProperties();

        if (model.FontFamily is not null)
        {
            if (model.FontFamily.Length > 128)
            {
                throw new WordDocumentException("Font family name exceeds 128 characters.");
            }

            runProperties.Append(new RunFonts
            {
                Ascii = model.FontFamily,
                HighAnsi = model.FontFamily,
                EastAsia = model.FontFamily,
                ComplexScript = model.FontFamily
            });
        }

        if (model.Bold) runProperties.Append(new Bold());
        if (model.Italic) runProperties.Append(new Italic());
        if (model.Strike) runProperties.Append(new Strike());

        if (model.ColorHex is not null)
        {
            runProperties.Append(new Color { Val = NormalizeHexColor(model.ColorHex) });
        }

        if (model.FontSizePoints.HasValue)
        {
            if (model.FontSizePoints.Value is < 1 or > 200)
            {
                throw new WordDocumentException("Font size must be between 1 and 200 points.");
            }

            var halfPoints = (int)Math.Round(model.FontSizePoints.Value * 2, MidpointRounding.AwayFromZero);
            runProperties.Append(new FontSize { Val = halfPoints.ToString(CultureInfo.InvariantCulture) });
        }

        if (model.Highlight is not null)
        {
            runProperties.Append(new Highlight { Val = ParseHighlight(model.Highlight) });
        }

        if (model.Underline) runProperties.Append(new Underline { Val = UnderlineValues.Single });

        if (model.Superscript || model.Subscript)
        {
            if (model.Superscript && model.Subscript)
            {
                throw new WordDocumentException("A run cannot be both superscript and subscript.");
            }

            runProperties.Append(new VerticalTextAlignment
            {
                Val = model.Superscript
                    ? VerticalPositionValues.Superscript
                    : VerticalPositionValues.Subscript
            });
        }

        var run = new Run();
        if (runProperties.ChildElements.Count > 0)
        {
            run.Append(runProperties);
        }

        run.Append(new Text(model.Text) { Space = SpaceProcessingModeValues.Preserve });

        if (model.HyperlinkUrl is null)
        {
            return run;
        }

        if (!Uri.TryCreate(model.HyperlinkUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https" or "mailto"))
        {
            throw new WordDocumentException("Rich-text hyperlinks must use HTTP, HTTPS or mailto.");
        }

        var relationship = mainPart.AddHyperlinkRelationship(uri, isExternal: true);
        return new Hyperlink(run)
        {
            Id = relationship.Id,
            History = true
        };
    }

    private static Table CreateTable(WordTableDefinition definition)
    {
        if (definition.Rows.Count == 0)
        {
            throw new WordDocumentException("A Word table must contain at least one row.");
        }

        if (definition.Rows.Count > MaximumTableRows)
        {
            throw new WordDocumentException("The table exceeds the maximum row count.");
        }

        var columnCount = definition.Rows.Max(row => row.Cells.Count);
        if (columnCount is < 1 or > MaximumTableColumns
            || definition.Rows.Any(row => row.Cells.Count != columnCount))
        {
            throw new WordDocumentException("Every table row must have the same number of columns (1–64).");
        }

        var widths = definition.ColumnWidthsTwips?.ToArray()
            ?? Enumerable.Repeat(9000 / columnCount, columnCount).ToArray();

        if (widths.Length != columnCount || widths.Any(width => width <= 0))
        {
            throw new WordDocumentException("Table column widths must be positive and match the number of columns.");
        }

        var table = new Table();
        var properties = new TableProperties();
        if (!string.IsNullOrWhiteSpace(definition.StyleId))
        {
            properties.Append(new TableStyle { Val = definition.StyleId });
        }
        properties.Append(new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct });
        properties.Append(new TableBorders(
            new TopBorder { Val = BorderValues.Single, Color = "B4C6E7", Size = 6 },
            new LeftBorder { Val = BorderValues.Single, Color = "B4C6E7", Size = 6 },
            new BottomBorder { Val = BorderValues.Single, Color = "B4C6E7", Size = 6 },
            new RightBorder { Val = BorderValues.Single, Color = "B4C6E7", Size = 6 },
            new InsideHorizontalBorder { Val = BorderValues.Single, Color = "D9E2F3", Size = 4 },
            new InsideVerticalBorder { Val = BorderValues.Single, Color = "D9E2F3", Size = 4 }));
        properties.Append(new TableLayout { Type = TableLayoutValues.Fixed });

        table.Append(properties);
        table.Append(new TableGrid(widths.Select(width => new GridColumn { Width = width.ToString(CultureInfo.InvariantCulture) })));

        for (var rowIndex = 0; rowIndex < definition.Rows.Count; rowIndex++)
        {
            var sourceRow = definition.Rows[rowIndex];
            var row = new TableRow();
            if (definition.FirstRowIsHeader && rowIndex == 0)
            {
                row.Append(new TableRowProperties(new TableHeader()));
            }

            for (var columnIndex = 0; columnIndex < columnCount; columnIndex++)
            {
                var cell = new TableCell();
                var cellProperties = new TableCellProperties(
                    new TableCellWidth
                    {
                        Type = TableWidthUnitValues.Dxa,
                        Width = widths[columnIndex].ToString(CultureInfo.InvariantCulture)
                    });

                if (definition.FirstRowIsHeader && rowIndex == 0)
                {
                    cellProperties.Append(new Shading
                    {
                        Val = ShadingPatternValues.Clear,
                        Fill = "1F4E78"
                    });
                }

                cellProperties.Append(new TableCellVerticalAlignment
                {
                    Val = TableVerticalAlignmentValues.Center
                });
                cell.Append(cellProperties);

                var text = sourceRow.Cells[columnIndex] ?? string.Empty;
                var run = new Run(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
                if (definition.FirstRowIsHeader && rowIndex == 0)
                {
                    run.RunProperties = new RunProperties(
                        new Bold(),
                        new Color { Val = "FFFFFF" });
                }

                cell.Append(new Paragraph(run));
                row.Append(cell);
            }

            table.Append(row);
        }

        return table;
    }

    private static int CreateNumberingDefinition(MainDocumentPart mainPart, WordListKind kind)
    {
        var part = mainPart.NumberingDefinitionsPart ?? mainPart.AddNewPart<NumberingDefinitionsPart>();
        var numbering = part.Numbering ??= new Numbering();
        var abstractId = numbering.Elements<AbstractNum>()
            .Select(item => item.AbstractNumberId?.Value ?? 0)
            .DefaultIfEmpty(-1)
            .Max() + 1;

        var numberId = numbering.Elements<NumberingInstance>()
            .Select(item => item.NumberID?.Value ?? 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

        var level = new Level
        {
            LevelIndex = 0
        };
        level.Append(new StartNumberingValue { Val = 1 });
        level.Append(new NumberingFormat
        {
            Val = kind == WordListKind.Bullet ? NumberFormatValues.Bullet : NumberFormatValues.Decimal
        });
        level.Append(new LevelText { Val = kind == WordListKind.Bullet ? "•" : "%1." });
        level.Append(new LevelJustification { Val = LevelJustificationValues.Left });
        level.Append(new ParagraphProperties(new Indentation { Left = "720", Hanging = "360" }));
        if (kind == WordListKind.Bullet)
        {
            level.Append(new RunProperties(new RunFonts { Ascii = "Symbol", HighAnsi = "Symbol" }));
        }

        var abstractNumber = new AbstractNum
        {
            AbstractNumberId = abstractId
        };
        abstractNumber.Append(new MultiLevelType { Val = MultiLevelValues.SingleLevel });
        abstractNumber.Append(level);
        var firstNumberingInstance = numbering.Elements<NumberingInstance>().FirstOrDefault();
        if (firstNumberingInstance is null)
        {
            numbering.Append(abstractNumber);
        }
        else
        {
            numbering.InsertBefore(abstractNumber, firstNumberingInstance);
        }

        numbering.Append(new NumberingInstance
        {
            AbstractNumId = new AbstractNumId { Val = abstractId },
            NumberID = numberId
        });

        numbering.Save();
        return numberId;
    }

    private static SectionProperties CreateSectionProperties(
        MainDocumentPart mainPart,
        WordPageLayout layout,
        string? headerText,
        string? footerText,
        bool includePageNumber)
    {
        var width = ToTwips(layout.WidthInches);
        var height = ToTwips(layout.HeightInches);
        var top = ToTwips(layout.TopMarginInches);
        var right = ToTwips(layout.RightMarginInches);
        var bottom = ToTwips(layout.BottomMarginInches);
        var left = ToTwips(layout.LeftMarginInches);

        var section = new SectionProperties();

        if (!string.IsNullOrWhiteSpace(headerText))
        {
            var headerPart = mainPart.AddNewPart<HeaderPart>();
            headerPart.Header = new Header(new Paragraph(
                new ParagraphProperties(new Justification { Val = JustificationValues.Left }),
                new Run(new Text(headerText) { Space = SpaceProcessingModeValues.Preserve })));
            headerPart.Header.Save();

            section.Append(new HeaderReference
            {
                Type = HeaderFooterValues.Default,
                Id = mainPart.GetIdOfPart(headerPart)
            });
        }

        if (!string.IsNullOrWhiteSpace(footerText) || includePageNumber)
        {
            var footerPart = mainPart.AddNewPart<FooterPart>();
            var footerParagraph = new Paragraph(
                new ParagraphProperties(new Justification { Val = JustificationValues.Right }));

            if (!string.IsNullOrWhiteSpace(footerText))
            {
                footerParagraph.Append(new Run(new Text(footerText)
                {
                    Space = SpaceProcessingModeValues.Preserve
                }));
            }

            if (includePageNumber)
            {
                footerParagraph.Append(new Run(new Text(" ")
                {
                    Space = SpaceProcessingModeValues.Preserve
                }));
                footerParagraph.Append(CreatePageNumberField());
            }

            footerPart.Footer = new Footer(footerParagraph);
            footerPart.Footer.Save();

            section.Append(new FooterReference
            {
                Type = HeaderFooterValues.Default,
                Id = mainPart.GetIdOfPart(footerPart)
            });
        }

        section.Append(new PageSize
        {
            Width = (uint)(layout.Landscape ? Math.Max(width, height) : Math.Min(width, height)),
            Height = (uint)(layout.Landscape ? Math.Min(width, height) : Math.Max(width, height)),
            Orient = layout.Landscape ? PageOrientationValues.Landscape : PageOrientationValues.Portrait
        });
        section.Append(new PageMargin
        {
            Top = top,
            Right = (uint)right,
            Bottom = bottom,
            Left = (uint)left,
            Header = 720U,
            Footer = 720U,
            Gutter = 0U
        });

        return section;
    }

    private static Run[] CreatePageNumberField()
    {
        var runBegin = new Run(new FieldChar { FieldCharType = FieldCharValues.Begin });
        var runCode = new Run(new FieldCode(" PAGE ") { Space = SpaceProcessingModeValues.Preserve });
        var runSeparate = new Run(new FieldChar { FieldCharType = FieldCharValues.Separate });
        var runResult = new Run(new Text("1"));
        var runEnd = new Run(new FieldChar { FieldCharType = FieldCharValues.End });

        // A footer already owns a paragraph. Insert the field's runs into it rather than
        // nesting a second Paragraph element inside a Paragraph (invalid WordprocessingML).
        return [runBegin, runCode, runSeparate, runResult, runEnd];
    }

    private static Paragraph CreateTableOfContentsField()
    {
        return new Paragraph(
            new ParagraphProperties(new ParagraphStyleId { Val = "TOCHeading" }),
            new Run(new FieldChar { FieldCharType = FieldCharValues.Begin }),
            new Run(new FieldCode(" TOC \\o \"1-3\" \\h \\z \\u ")
            {
                Space = SpaceProcessingModeValues.Preserve
            }),
            new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }),
            new Run(new Text("Update this table of contents in your word processor.")),
            new Run(new FieldChar { FieldCharType = FieldCharValues.End }));
    }

    private static void EnsureBuiltInStyles(MainDocumentPart mainPart)
    {
        var part = mainPart.StyleDefinitionsPart ?? mainPart.AddNewPart<StyleDefinitionsPart>();
        var styles = part.Styles ??= new Styles();

        EnsureNormalStyle(styles);
        AddParagraphStyle(styles, "Title", "Title", 36, "1F1F1F", bold: true, before: 0, after: 240);
        AddParagraphStyle(styles, "Subtitle", "Subtitle", 24, "666666", bold: false, before: 0, after: 160);
        AddParagraphStyle(styles, "Heading1", "Heading 1", 32, "1F4E78", bold: true, before: 360, after: 160, outlineLevel: 0);
        AddParagraphStyle(styles, "Heading2", "Heading 2", 28, "2F5597", bold: true, before: 280, after: 120, outlineLevel: 1);
        AddParagraphStyle(styles, "Heading3", "Heading 3", 24, "44546A", bold: true, before: 200, after: 80, outlineLevel: 2);
        AddParagraphStyle(styles, "Quote", "Quote", 22, "595959", bold: false, before: 120, after: 120, italic: true);
        AddParagraphStyle(styles, "Code", "Code", 20, "333333", bold: false, before: 80, after: 80, fontFamily: "Consolas");
        AddParagraphStyle(styles, "TOCHeading", "Table of Contents", 28, "1F4E78", bold: true, before: 160, after: 120);
        AddParagraphStyle(styles, "FootnoteText", "Footnote Text", 18, "404040", bold: false, before: 0, after: 0);
        AddCharacterStyle(styles, "FootnoteReference", "Footnote Reference");
        AddCharacterStyle(styles, "EndnoteReference", "Endnote Reference");

        styles.Save();
    }

    private static void EnsureNormalStyle(Styles styles)
    {
        if (styles.Elements<Style>().Any(style => style.StyleId?.Value == "Normal"))
        {
            return;
        }

        styles.Append(new Style(
            new StyleName { Val = "Normal" },
            new RunProperties(
                new RunFonts { Ascii = "Arial", HighAnsi = "Arial" },
                new FontSize { Val = "22" }))
        {
            Type = StyleValues.Paragraph,
            StyleId = "Normal",
            Default = true
        });
    }

    private static void AddCharacterStyle(Styles styles, string id, string name)
    {
        if (styles.Elements<Style>().Any(style => style.StyleId?.Value == id))
        {
            return;
        }

        styles.Append(new Style(new StyleName { Val = name })
        {
            Type = StyleValues.Character,
            StyleId = id
        });
    }

    private static void AddParagraphStyle(
        Styles styles,
        string id,
        string name,
        int fontSizeHalfPoints,
        string color,
        bool bold,
        int before,
        int after,
        int? outlineLevel = null,
        bool italic = false,
        string fontFamily = "Arial")
    {
        if (styles.Elements<Style>().Any(style => style.StyleId?.Value == id))
        {
            return;
        }

        var runProperties = new RunProperties(
            new RunFonts { Ascii = fontFamily, HighAnsi = fontFamily });

        if (bold) runProperties.Append(new Bold());
        if (italic) runProperties.Append(new Italic());
        runProperties.Append(new Color { Val = color });
        runProperties.Append(new FontSize { Val = fontSizeHalfPoints.ToString(CultureInfo.InvariantCulture) });

        var paragraphProperties = new ParagraphProperties();
        if (outlineLevel.HasValue)
        {
            paragraphProperties.Append(new KeepNext());
        }

        paragraphProperties.Append(new SpacingBetweenLines
        {
            Before = before.ToString(CultureInfo.InvariantCulture),
            After = after.ToString(CultureInfo.InvariantCulture)
        });

        if (outlineLevel.HasValue)
        {
            paragraphProperties.Append(new OutlineLevel { Val = outlineLevel.Value });
        }

        styles.Append(new Style(
            new StyleName { Val = name },
            new BasedOn { Val = "Normal" },
            paragraphProperties,
            runProperties)
        {
            Type = StyleValues.Paragraph,
            StyleId = id
        });
    }

    private static void ConfigureFieldsToUpdate(MainDocumentPart mainPart)
    {
        var settingsPart = mainPart.DocumentSettingsPart ?? mainPart.AddNewPart<DocumentSettingsPart>();
        var settings = settingsPart.Settings ??= new Settings();
        settings.AppendChild(new UpdateFieldsOnOpen { Val = true });
        settings.Save();
    }

    private static void SetDocumentProperties(
        WordprocessingDocument document,
        WordRichDocumentDefinition definition)
    {
        var properties = document.PackageProperties;
        properties.Title = definition.Title;
        if (definition.Metadata is null) return;

        properties.Subject = definition.Metadata.Subject;
        properties.Creator = definition.Metadata.Author;
        properties.Keywords = definition.Metadata.Keywords;
        properties.Description = definition.Metadata.Description;
    }

    private static int NextCommentId(Comments comments)
    {
        return comments.Elements<Comment>()
            .Select(comment => int.TryParse(comment.Id?.Value, out var id) ? id : 0)
            .DefaultIfEmpty(-1)
            .Max() + 1;
    }

    private static int NextNoteId(IEnumerable<int> existingIds) =>
        Math.Max(1, existingIds.DefaultIfEmpty(0).Max() + 1);

    private static int NextRevisionId(Document document) =>
        document.Descendants<InsertedRun>()
            .Select(item => int.TryParse(item.Id?.Value, out var id) ? id : 0)
            .Concat(document.Descendants<DeletedRun>()
                .Select(item => int.TryParse(item.Id?.Value, out var id) ? id : 0))
            .DefaultIfEmpty(0)
            .Max() + 1;

    private static int ReplaceTextAcrossRuns(
        Paragraph paragraph,
        string find,
        string replacement)
    {
        var nodes = paragraph.Descendants<Text>().ToArray();
        if (nodes.Length == 0)
        {
            return 0;
        }

        var originalValues = nodes.Select(node => node.Text ?? string.Empty).ToArray();
        var flattened = string.Concat(originalValues);
        if (!flattened.Contains(find, StringComparison.Ordinal))
        {
            return 0;
        }

        var matches = new List<(int Start, int End)>();
        var position = 0;
        while ((position = flattened.IndexOf(find, position, StringComparison.Ordinal)) >= 0)
        {
            matches.Add((position, position + find.Length));
            position += find.Length;
        }

        var globalOffset = 0;
        for (var nodeIndex = 0; nodeIndex < nodes.Length; nodeIndex++)
        {
            var source = originalValues[nodeIndex];
            var nodeStart = globalOffset;
            var nodeEnd = nodeStart + source.Length;
            var cursor = 0;
            var builder = new System.Text.StringBuilder();

            foreach (var match in matches)
            {
                if (match.End <= nodeStart || match.Start >= nodeEnd)
                {
                    continue;
                }

                var localStart = Math.Max(0, match.Start - nodeStart);
                var localEnd = Math.Min(source.Length, match.End - nodeStart);

                if (localStart > cursor)
                {
                    builder.Append(source, cursor, localStart - cursor);
                }

                if (match.Start >= nodeStart && match.Start < nodeEnd)
                {
                    builder.Append(replacement);
                }

                cursor = Math.Max(cursor, localEnd);
            }

            if (cursor < source.Length)
            {
                builder.Append(source, cursor, source.Length - cursor);
            }

            nodes[nodeIndex].Text = builder.ToString();
            nodes[nodeIndex].Space = SpaceProcessingModeValues.Preserve;
            globalOffset = nodeEnd;
        }

        return matches.Count;
    }

    private static int CountOccurrences(string source, string value)
    {
        var count = 0;
        var position = 0;
        while ((position = source.IndexOf(value, position, StringComparison.Ordinal)) >= 0)
        {
            count++;
            position += value.Length;
        }

        return count;
    }

    private static HighlightColorValues ParseHighlight(string value) =>
        value.Trim().ToLowerInvariant() switch
        {
            "yellow" => HighlightColorValues.Yellow,
            "green" => HighlightColorValues.Green,
            "cyan" => HighlightColorValues.Cyan,
            "magenta" => HighlightColorValues.Magenta,
            "blue" => HighlightColorValues.Blue,
            "red" => HighlightColorValues.Red,
            "darkblue" => HighlightColorValues.DarkBlue,
            "darkcyan" => HighlightColorValues.DarkCyan,
            "darkgreen" => HighlightColorValues.DarkGreen,
            "darkmagenta" => HighlightColorValues.DarkMagenta,
            "darkred" => HighlightColorValues.DarkRed,
            "darkyellow" => HighlightColorValues.DarkYellow,
            "darkgray" => HighlightColorValues.DarkGray,
            "lightgray" => HighlightColorValues.LightGray,
            "black" => HighlightColorValues.Black,
            "white" => HighlightColorValues.White,
            _ => throw new WordDocumentException("Unsupported highlight color.")
        };

    private static string NormalizeHexColor(string color)
    {
        var normalized = color.Trim().TrimStart('#');
        if (!Regex.IsMatch(normalized, "^[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant))
        {
            throw new WordDocumentException("Text color must be a six-digit hexadecimal RGB value.");
        }

        return normalized.ToUpperInvariant();
    }

    private static void ValidateRichParagraph(WordRichParagraph paragraph)
    {
        if (paragraph.Text is null || paragraph.Text.Length > WordDocumentService.MaximumParagraphCharacters
            || paragraph.Text.Any(char.IsControl))
        {
            throw new WordDocumentException("Paragraph text is invalid or too long.");
        }

        if (paragraph.Runs is { Count: > MaximumRunsPerParagraph })
        {
            throw new WordDocumentException("A paragraph contains too many rich-text runs.");
        }

        if (paragraph.SpacingBeforePoints is < 0 or > 1000
            || paragraph.SpacingAfterPoints is < 0 or > 1000)
        {
            throw new WordDocumentException("Paragraph spacing must be between 0 and 1,000 points.");
        }

        if (paragraph.OutlineLevel is < 0 or > 8)
        {
            throw new WordDocumentException("Outline level must be between 0 and 8.");
        }

        foreach (var run in paragraph.Runs ?? Array.Empty<WordRichRun>())
        {
            if (run.Text is null || run.Text.Length > WordDocumentService.MaximumParagraphCharacters
                || run.Text.Any(char.IsControl))
            {
                throw new WordDocumentException("Rich-text run content is invalid or too long.");
            }
        }
    }

    private static void ValidateRichTable(WordTableDefinition table)
    {
        if (table.Rows is null || table.Rows.Count is < 1 or > MaximumTableRows)
        {
            throw new WordDocumentException($"A table must contain between 1 and {MaximumTableRows} rows.");
        }

        var columns = table.Rows[0].Cells.Count;
        if (columns is < 1 or > MaximumTableColumns
            || table.Rows.Any(row => row.Cells is null || row.Cells.Count != columns))
        {
            throw new WordDocumentException("Every table row must have the same column count between 1 and 64.");
        }

        if (table.Rows.Any(row => row.Cells.Any(cell =>
            cell is null || cell.Length > 50_000 || cell.Any(char.IsControl))))
        {
            throw new WordDocumentException("Table cell text is invalid or too long.");
        }

        if (table.ColumnWidthsTwips is not null
            && (table.ColumnWidthsTwips.Count != columns
                || table.ColumnWidthsTwips.Any(width => width is < 100 or > 20_000)))
        {
            throw new WordDocumentException("Table widths must match the number of columns and be between 100 and 20,000 twips.");
        }
    }

    private static void ValidateDefinition(WordRichDocumentDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Title) || definition.Title.Length > WordDocumentService.MaximumParagraphCharacters)
        {
            throw new WordDocumentException("A valid document title is required.");
        }

        if (definition.Paragraphs is null || definition.Paragraphs.Count > MaximumBlocks)
        {
            throw new WordDocumentException("The document must contain a paragraph collection of at most 5,000 items.");
        }

        if ((definition.Tables?.Count ?? 0) > 200)
        {
            throw new WordDocumentException("A rich document may contain at most 200 tables in this release.");
        }

        foreach (var paragraph in definition.Paragraphs)
        {
            if (paragraph.Text is null || paragraph.Text.Length > WordDocumentService.MaximumParagraphCharacters)
            {
                throw new WordDocumentException("Paragraph text is null or exceeds the supported limit.");
            }

            if (paragraph.Text.Any(char.IsControl))
            {
                throw new WordDocumentException("Paragraph text cannot contain control characters.");
            }

            if (paragraph.Runs?.Count > MaximumRunsPerParagraph)
            {
                throw new WordDocumentException("A paragraph contains too many runs.");
            }

            if (paragraph.SpacingBeforePoints is < 0 or > 1000
                || paragraph.SpacingAfterPoints is < 0 or > 1000)
            {
                throw new WordDocumentException("Paragraph spacing must be between 0 and 1,000 points.");
            }
        }

        if (definition.PageLayout is not null)
        {
            ValidatePageLayout(definition.PageLayout);
        }

        foreach (var table in definition.Tables ?? Array.Empty<WordTableDefinition>())
        {
            if (table.Rows is null || table.Rows.Any(row => row.Cells is null))
            {
                throw new WordDocumentException("Table rows and cells cannot be null.");
            }

            if (table.Rows.Count is < 1 or > MaximumTableRows
                || table.Rows.Any(row => row.Cells.Count is < 1 or > MaximumTableColumns
                    || row.Cells.Any(cell => cell is null || cell.Length > 50_000
                        || cell.Any(char.IsControl))))
            {
                throw new WordDocumentException("Table row count, column count, or cell text is outside supported limits.");
            }

            var expectedColumns = table.Rows[0].Cells.Count;
            if (table.Rows.Any(row => row.Cells.Count != expectedColumns))
            {
                throw new WordDocumentException("Every table row must have exactly the same column count.");
            }

            if (table.ColumnWidthsTwips is not null
                && (table.ColumnWidthsTwips.Count != expectedColumns
                    || table.ColumnWidthsTwips.Any(width => width is < 100 or > 20_000)))
            {
                throw new WordDocumentException("Table column widths must be between 100 and 20,000 twips and match the number of columns.");
            }
        }

        if (definition.HeaderText?.Length is > 20_000 || definition.FooterText?.Length is > 20_000)
        {
            throw new WordDocumentException("Header or footer text exceeds the supported limit.");
        }
    }

    private static void ValidatePageLayout(WordPageLayout layout)
    {
        var dimensions = new[]
        {
            layout.WidthInches,
            layout.HeightInches,
            layout.TopMarginInches,
            layout.RightMarginInches,
            layout.BottomMarginInches,
            layout.LeftMarginInches
        };

        if (dimensions.Any(value => !double.IsFinite(value)))
        {
            throw new WordDocumentException("Page dimensions and margins must be finite numbers.");
        }

        if (layout.WidthInches is < 3 or > 22
            || layout.HeightInches is < 3 or > 22
            || dimensions.Skip(2).Any(value => value is < 0 or > 5))
        {
            throw new WordDocumentException("Page dimensions or margins are outside supported limits.");
        }

        if (layout.LeftMarginInches + layout.RightMarginInches >= layout.WidthInches
            || layout.TopMarginInches + layout.BottomMarginInches >= layout.HeightInches)
        {
            throw new WordDocumentException("Page margins leave no printable content area.");
        }
    }

    private static int ToTwips(double inches) =>
        checked((int)Math.Round(inches * TwipsPerInch, MidpointRounding.AwayFromZero));

    private static MainDocumentPart GetMainPart(WordprocessingDocument document) =>
        document.MainDocumentPart
        ?? throw new WordDocumentException("The package has no main document part.");

    private static string NormalizeDestination(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new WordDocumentException("A destination path is required.");
        }

        var fullPath = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(fullPath), ".docx", StringComparison.OrdinalIgnoreCase))
        {
            throw new WordDocumentException("The rich document writer accepts .docx files only.");
        }

        return fullPath;
    }

    private static string NormalizeExistingDocx(string path)
    {
        var fullPath = NormalizeDestination(path);
        if (!File.Exists(fullPath))
        {
            throw new WordDocumentException("The DOCX document does not exist.");
        }

        return fullPath;
    }

    private static string CreateTemporaryPath(string fullPath)
    {
        var directory = Path.GetDirectoryName(fullPath)!;
        return Path.Combine(directory, $".{Path.GetFileNameWithoutExtension(fullPath)}.{Guid.NewGuid():N}.tmp.docx");
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
