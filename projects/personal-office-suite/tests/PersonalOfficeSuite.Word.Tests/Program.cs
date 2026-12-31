using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using PersonalOfficeSuite.Word;

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void ExpectWordException(Action action, string message)
{
    try
    {
        action();
    }
    catch (WordDocumentException)
    {
        return;
    }

    throw new InvalidOperationException(message);
}

static byte[] HashFile(string path) => SHA256.HashData(File.ReadAllBytes(path));

var artifactDirectory = Path.GetFullPath(
    args.Length >= 2 && args[0] == "--artifacts"
        ? args[1]
        : Path.Combine(Environment.CurrentDirectory, "artifacts", "word"));

Directory.CreateDirectory(artifactDirectory);

var temporaryRoot = Path.Combine(
    Path.GetTempPath(),
    $"pos-word-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(temporaryRoot);

try
{
    var service = new WordDocumentService();
    var samplePath = Path.Combine(artifactDirectory, "word-engine-visual-sample.docx");
    var testPath = Path.Combine(temporaryRoot, "roundtrip.docx");
    var invalidPath = Path.Combine(temporaryRoot, "invalid.docx");
    var duplicatePath = Path.Combine(temporaryRoot, "existing.docx");

    var definition = new WordDocumentDefinition(
        "Personal Office Suite",
        [
            new WordParagraph("Word Engine DOCX round-trip fixture."),
            new WordParagraph("This document verifies text, styles, page layout and package preservation.")
        ]);

    service.Create(samplePath, definition, overwrite: true);
    Require(File.Exists(samplePath), "The visual sample DOCX was not created.");
    Require(service.ReadParagraphs(samplePath).SequenceEqual(
        [
            "Personal Office Suite",
            "Word Engine DOCX round-trip fixture.",
            "This document verifies text, styles, page layout and package preservation."
        ]), "The newly created DOCX did not round-trip its expected text.");

    using (var document = WordprocessingDocument.Open(samplePath, false))
    {
        var body = document.MainDocumentPart?.Document?.Body
            ?? throw new InvalidOperationException("The created DOCX has no body.");
        var titleRun = body.Elements<Paragraph>().First().Descendants<Run>().First();
        Require(titleRun.RunProperties?.Bold is not null, "The document title is not bold.");
        Require(
            titleRun.RunProperties?.FontSize?.Val?.Value == "32",
            "The title font size is not 16 points.");
    }

    Console.WriteLine("PASS: create DOCX, read paragraphs and verify title formatting.");

    File.Copy(samplePath, testPath);
    byte[] preservedPayload = Encoding.UTF8.GetBytes("<custom-data id=\"keep\">preserve</custom-data>");
    string originalCustomRelationshipId;

    using (var document = WordprocessingDocument.Open(testPath, true))
    {
        var mainPart = document.MainDocumentPart
            ?? throw new InvalidOperationException("MainDocumentPart was not created.");

        var customPart = mainPart.AddNewPart<CustomXmlPart>("application/xml");
        originalCustomRelationshipId = mainPart.GetIdOfPart(customPart);
        using var payloadStream = new MemoryStream(preservedPayload);
        customPart.FeedData(payloadStream);
    }

    service.AppendParagraph(testPath, new WordParagraph(
        "Appended paragraph survives save and reopen.",
        Bold: true));

    var paragraphsAfterEdit = service.ReadParagraphs(testPath);
    Require(paragraphsAfterEdit.Count == 4, "AppendParagraph did not add exactly one paragraph.");
    Require(
        paragraphsAfterEdit[^1] == "Appended paragraph survives save and reopen.",
        "The appended paragraph was not preserved after reopening.");

    using (var document = WordprocessingDocument.Open(testPath, false))
    {
        var mainPart = document.MainDocumentPart
            ?? throw new InvalidOperationException("MainDocumentPart disappeared after editing.");
        var customPart = mainPart.CustomXmlParts.SingleOrDefault()
            ?? throw new InvalidOperationException("The unrelated custom XML package part was not preserved.");
        Require(
            mainPart.GetIdOfPart(customPart) == originalCustomRelationshipId,
            "The unrelated custom XML relationship ID changed during the edit.");

        using var customStream = customPart.GetStream(FileMode.Open, FileAccess.Read);
        using var memory = new MemoryStream();
        customStream.CopyTo(memory);
        Require(
            SHA256.HashData(memory.ToArray()).SequenceEqual(SHA256.HashData(preservedPayload)),
            "The unrelated custom XML package part content changed during the edit.");
    }

    Console.WriteLine("PASS: append paragraph, save/reopen and preserve unrelated custom XML part.");

    var validationErrors = service.ValidatePackage(samplePath);
    Require(
        validationErrors.Count == 0,
        "The generated DOCX failed Open XML validation: " + string.Join(" | ", validationErrors));
    Console.WriteLine("PASS: generated DOCX passes OpenXmlValidator.");

    File.Copy(samplePath, duplicatePath);
    var duplicateHashBefore = HashFile(duplicatePath);
    ExpectWordException(
        () => service.Create(duplicatePath, definition),
        "Create must reject an existing destination unless overwrite is explicitly enabled.");
    Require(
        HashFile(duplicatePath).SequenceEqual(duplicateHashBefore),
        "A rejected overwrite attempt changed the existing destination.");
    Console.WriteLine("PASS: existing destination is protected from accidental overwrite.");

    await File.WriteAllBytesAsync(invalidPath, [0x00, 0x01, 0x02, 0x03, 0xff]);
    var invalidHashBefore = HashFile(invalidPath);
    ExpectWordException(
        () => service.AppendParagraph(invalidPath, new WordParagraph("must not be written")),
        "AppendParagraph must reject a non-DOCX package.");
    Require(
        HashFile(invalidPath).SequenceEqual(invalidHashBefore),
        "A failed edit modified the original invalid file.");
    Console.WriteLine("PASS: invalid package is rejected without changing source bytes.");

    ExpectWordException(
        () => service.ReadParagraphs(Path.Combine(temporaryRoot, "wrong-extension.doc")),
        "Legacy .doc must not be accepted by the DOCX-only first capability.");

    ExpectWordException(
        () => service.AppendParagraph(samplePath, new WordParagraph("bad\u0001control")),
        "Unsupported control characters must be rejected.");
    Console.WriteLine("PASS: unsupported format and invalid text inputs are rejected.");

    var traversalPath = Path.Combine(temporaryRoot, "unsafe-entry.docx");
    File.Copy(samplePath, traversalPath);
    using (var archive = ZipFile.Open(traversalPath, ZipArchiveMode.Update))
    {
        var unsafeEntry = archive.CreateEntry("../outside.txt");
        using var unsafeStream = unsafeEntry.Open();
        await unsafeStream.WriteAsync("unsafe"u8.ToArray());
    }

    var traversalHashBefore = HashFile(traversalPath);
    ExpectWordException(
        () => service.ReadParagraphs(traversalPath),
        "ZIP entries containing parent-directory traversal must be rejected.");
    Require(
        HashFile(traversalPath).SequenceEqual(traversalHashBefore),
        "Rejecting an unsafe ZIP package must not modify its source bytes.");
    Console.WriteLine("PASS: ZIP path traversal is rejected without changing source bytes.");

    var compressionPath = Path.Combine(temporaryRoot, "high-compression-ratio.docx");
    File.Copy(samplePath, compressionPath);
    using (var archive = ZipFile.Open(compressionPath, ZipArchiveMode.Update))
    {
        var compressedEntry = archive.CreateEntry("word/high-ratio-test.bin", CompressionLevel.Optimal);
        using var compressedStream = compressedEntry.Open();
        await compressedStream.WriteAsync(new byte[128 * 1024]);
    }

    ExpectWordException(
        () => service.ReadParagraphs(compressionPath),
        "ZIP entries exceeding the configured compression ratio must be rejected.");
    Console.WriteLine("PASS: excessive ZIP compression ratio is rejected.");

    var macroEnabledRenamedPath = Path.Combine(temporaryRoot, "macro-enabled-renamed.docx");
    using (var macroDocument = WordprocessingDocument.Create(
        macroEnabledRenamedPath,
        WordprocessingDocumentType.MacroEnabledDocument))
    {
        var macroMainPart = macroDocument.AddMainDocumentPart();
        macroMainPart.Document = new Document(
            new Body(new Paragraph(new Run(new Text("Macro-enabled fixture")))));
        macroMainPart.Document.Save();
    }

    ExpectWordException(
        () => service.ReadParagraphs(macroEnabledRenamedPath),
        "A macro-enabled Word package must be rejected even when its extension is renamed to .docx.");
    Console.WriteLine("PASS: macro-enabled package is rejected despite a .docx filename.");

    var duplicateEntryPath = Path.Combine(temporaryRoot, "duplicate-entry.docx");
    File.Copy(samplePath, duplicateEntryPath);
    using (var archive = ZipFile.Open(duplicateEntryPath, ZipArchiveMode.Update))
    {
        var duplicateEntry = archive.CreateEntry("word/document.xml");
        using var duplicateStream = duplicateEntry.Open();
        await duplicateStream.WriteAsync("<duplicate />"u8.ToArray());
    }

    var duplicateEntryHashBefore = HashFile(duplicateEntryPath);
    ExpectWordException(
        () => service.ReadParagraphs(duplicateEntryPath),
        "A DOCX package with duplicate ZIP part names must be rejected.");
    Require(
        HashFile(duplicateEntryPath).SequenceEqual(duplicateEntryHashBefore),
        "Rejecting duplicate ZIP entries must not modify source bytes.");
    Console.WriteLine("PASS: duplicate ZIP part names are rejected.");

    var richService = new WordRichDocumentService();
    var richPath = Path.Combine(temporaryRoot, "rich-document.docx");
    var richDefinition = new WordRichDocumentDefinition(
        "Advanced Word Engine Fixture",
        [
            new WordRichParagraph("Document overview", StyleId: "Heading1", OutlineLevel: 0, KeepWithNext: true),
            new WordRichParagraph(
                "Revenue improved across the quarter.",
                Runs:
                [
                    new WordRichRun("Revenue "),
                    new WordRichRun("improved", Bold: true, ColorHex: "008000", Highlight: "yellow"),
                    new WordRichRun(" across the quarter.", Italic: true)
                ],
                Alignment: WordParagraphAlignment.Justify),
            new WordRichParagraph("First list item", ListKind: WordListKind.Bullet),
            new WordRichParagraph("Second list item", ListKind: WordListKind.Numbered),
            new WordRichParagraph("Linked material", Runs:
            [
                new WordRichRun("Open the documentation", HyperlinkUrl: "https://learn.microsoft.com/")
            ])
        ],
        [
            new WordTableDefinition(
                [
                    new WordTableRow(["Metric", "Value"]),
                    new WordTableRow(["Revenue", "Improved"]),
                    new WordTableRow(["Quality", "Verified"])
                ],
                FirstRowIsHeader: true)
        ],
        new WordPageLayout(Landscape: true),
        HeaderText: "Confidential — Internal Use",
        FooterText: "Personal Office Suite",
        IncludePageNumber: true,
        IncludeTableOfContents: true,
        Metadata: new WordDocumentMetadata(
            Subject: "Word Engine integration fixture",
            Author: "Personal Office Suite QA",
            Keywords: "DOCX, WordprocessingML, quality"));

    richService.Create(richPath, richDefinition);
    var richInspection = richService.Inspect(richPath);
    Require(richInspection.TableCount == 1, "Rich document table was not created.");
    Require(richInspection.HyperlinkCount == 1, "Rich external hyperlink was not created.");
    Require(richInspection.HeaderPartCount == 1, "Document header part was not created.");
    Require(richInspection.FooterPartCount == 1, "Document footer part was not created.");
    Require(richInspection.HasTableOfContents, "TOC field was not inserted.");
    Require(
        richInspection.Paragraphs.Any(text => text.Contains("Revenue improved", StringComparison.Ordinal)),
        "Rich-text runs did not preserve paragraph text.");
    Console.WriteLine("PASS: rich paragraphs, run formatting, headings, lists, tables, header/footer, page number and TOC.");

    var imagePath = Path.Combine(temporaryRoot, "one-pixel.png");
    await File.WriteAllBytesAsync(
        imagePath,
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADUlEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC"));
    richService.AddImageToFirstParagraph(richPath, imagePath, "One pixel test image", 0.25, 0.25);
    richService.AddBookmarkToFirstParagraph(richPath, "DocumentStart");
    richService.AddCommentToFirstParagraph(
        richPath,
        "QA Author",
        "QA",
        "Review the document title and introductory section.");
    richService.AddFootnoteToFirstParagraph(richPath, "This is a verified footnote fixture.");
    richService.AddEndnoteToFirstParagraph(richPath, "This is a verified endnote fixture.");
    richService.AddExternalHyperlinkToFirstParagraph(
        richPath,
        "OpenAI",
        "https://openai.com/");
    var replacements = richService.ReplaceText(richPath, "improved across", "strengthened through");
    Require(replacements == 1, "Text replacement should work across adjacent styled runs.");
    richService.AddTrackedInsertionToFirstParagraph(
        richPath,
        " Tracked insertion.",
        "QA Author");

    var reviewedInspection = richService.Inspect(richPath);
    Require(reviewedInspection.ImageCount == 1, "The inline image part was not preserved.");
    Require(reviewedInspection.BookmarkCount == 1, "The document bookmark was not created.");
    Require(reviewedInspection.CommentCount == 1, "The document comment was not created.");
    Require(reviewedInspection.FootnoteCount == 1, "The footnote was not created.");
    Require(reviewedInspection.EndnoteCount == 1, "The endnote was not created.");
    Require(reviewedInspection.HyperlinkCount == 2, "Expected the original and newly inserted hyperlinks.");
    Require(
        reviewedInspection.Paragraphs.Any(text => text.Contains("strengthened through", StringComparison.Ordinal)),
        "Cross-run text replacement did not update the intended phrase.");
    Require(
        reviewedInspection.Paragraphs.Any(text => text.Contains("Tracked insertion.", StringComparison.Ordinal)),
        "Tracked insertion is not visible in the review document model.");
    Require(reviewedInspection.InsertedRevisionCount == 1, "Tracked insertion revision count is incorrect.");

    var acceptedChanges = richService.AcceptAllTrackedChanges(richPath);
    Require(acceptedChanges >= 1, "AcceptAllTrackedChanges did not accept the inserted run.");
    Require(
        richService.Inspect(richPath).Paragraphs.Any(text =>
            text.Contains("Tracked insertion.", StringComparison.Ordinal)),
        "Accepting changes removed accepted text.");
    Console.WriteLine("PASS: image, bookmark, comment, footnote, endnote, hyperlink, replace and accept tracked changes.");

    var rejectPath = Path.Combine(temporaryRoot, "tracked-reject.docx");
    File.Copy(richPath, rejectPath);
    richService.AddTrackedInsertionToFirstParagraph(rejectPath, " Must be rejected.", "QA Author");
    var rejectedChanges = richService.RejectAllTrackedChanges(rejectPath);
    Require(rejectedChanges >= 1, "RejectAllTrackedChanges did not remove the insertion.");
    Require(
        !richService.Inspect(rejectPath).Paragraphs.Any(text =>
            text.Contains("Must be rejected.", StringComparison.Ordinal)),
        "RejectAllTrackedChanges left rejected inserted text in the document.");
    Console.WriteLine("PASS: tracked-change rejection.");

    var trackedReplacePath = Path.Combine(temporaryRoot, "tracked-replace.docx");
    File.Copy(richPath, trackedReplacePath);
    Require(
        richService.ReplaceFirstTextWithTrackedChanges(
            trackedReplacePath,
            "strengthened through",
            "revised throughout",
            "QA Author"),
        "Tracked replace should create a revision.");
    var trackedReplaceInspection = richService.Inspect(trackedReplacePath);
    Require(trackedReplaceInspection.InsertedRevisionCount == 1, "Tracked replace insertion count is incorrect.");
    Require(trackedReplaceInspection.DeletedRevisionCount == 1, "Tracked replace deletion count is incorrect.");
    Require(
        richService.AcceptAllTrackedChanges(trackedReplacePath) == 2,
        "Accepting tracked replacement should accept both deletion and insertion.");
    Require(
        richService.Inspect(trackedReplacePath).Paragraphs.Any(text =>
            text.Contains("revised throughout", StringComparison.Ordinal)),
        "Accepted tracked replacement text is missing.");

    var trackedRejectReplacePath = Path.Combine(temporaryRoot, "tracked-replace-reject.docx");
    File.Copy(richPath, trackedRejectReplacePath);
    Require(
        richService.ReplaceFirstTextWithTrackedChanges(
            trackedRejectReplacePath,
            "strengthened through",
            "revised throughout",
            "QA Author"),
        "Tracked reject fixture could not be created.");
    Require(
        richService.RejectAllTrackedChanges(trackedRejectReplacePath) == 2,
        "Rejecting tracked replacement should reject both deletion and insertion.");
    Require(
        richService.Inspect(trackedRejectReplacePath).Paragraphs.Any(text =>
            text.Contains("strengthened through", StringComparison.Ordinal)),
        "Rejected tracked replacement did not restore original text.");

    richService.AppendParagraph(
        richPath,
        new WordRichParagraph("Appended rich paragraph", StyleId: "Heading2", KeepWithNext: true));
    richService.AppendTable(
        richPath,
        new WordTableDefinition(
            [
                new WordTableRow(["Stage", "Status"]),
                new WordTableRow(["Phase 2", "Verified"])
            ]));
    richService.InsertPageBreak(richPath);
    richService.UpdatePageLayout(
        richPath,
        new WordPageLayout(
            WidthInches: 8.5,
            HeightInches: 11,
            TopMarginInches: 0.75,
            RightMarginInches: 0.75,
            BottomMarginInches: 0.75,
            LeftMarginInches: 0.75));
    richService.SetDefaultHeader(richPath, "Updated header — Phase 2");
    richService.SetDefaultFooter(richPath, "Updated footer — Personal Office Suite", includePageNumber: true);

    using (var updatedDocument = WordprocessingDocument.Open(richPath, false))
    {
        var updatedSection = updatedDocument.MainDocumentPart!.Document!.Body!
            .Elements<SectionProperties>().LastOrDefault()
            ?? throw new InvalidOperationException("Updated section properties are missing.");
        Require(
            updatedSection.GetFirstChild<PageSize>()?.Width?.Value == 12240U,
            "Page layout update did not restore Letter page width.");
        Require(
            updatedSection.GetFirstChild<PageMargin>()?.Left?.Value == 1080,
            "Page layout update did not set 0.75-inch left margin.");
        var updatedFooter = updatedDocument.MainDocumentPart.FooterParts.Single().Footer!;
        var footerParagraph = updatedFooter.Elements<Paragraph>().Single();
        var footerTextRuns = footerParagraph.Elements<Run>()
            .SelectMany(run => run.Elements<Text>())
            .Select(text => text.Text)
            .ToArray();
        Require(
            footerTextRuns.Contains(" ", StringComparer.Ordinal),
            "Footer page-number field is missing its explicit separator run.");
        Require(
            updatedFooter.Descendants<FieldCode>().Any(field =>
                field.Text?.Contains("PAGE", StringComparison.OrdinalIgnoreCase) == true),
            "Footer PAGE field code is missing.");
    }

    var phaseTwoInspection = richService.Inspect(richPath);
    Require(phaseTwoInspection.TableCount == 2, "AppendTable did not add the second table.");
    Require(
        phaseTwoInspection.Paragraphs.Any(text => text.Contains("Appended rich paragraph", StringComparison.Ordinal)),
        "AppendParagraph did not append the rich paragraph.");
    Console.WriteLine("PASS: tracked replacement accept/reject, append paragraph/table, page break, page layout and header/footer updates.");

    ExpectWordException(
        () => richService.AddExternalHyperlinkToFirstParagraph(
            richPath,
            "Unsafe target",
            "javascript:alert(1)"),
        "Non-HTTP external links must be rejected.");
    Console.WriteLine("PASS: unsafe external hyperlink schemes are rejected.");

    var richValidationErrors = new WordDocumentService().ValidatePackage(richPath);
    Require(
        richValidationErrors.Count == 0,
        "Advanced DOCX package failed Open XML validation: " + string.Join(" | ", richValidationErrors));
    Console.WriteLine("PASS: advanced DOCX passes full Open XML validation.");

    var richSampleArtifact = Path.Combine(artifactDirectory, "word-engine-rich-sample.docx");
    File.Copy(richPath, richSampleArtifact, overwrite: true);
    Console.WriteLine($"RICH_VISUAL_SAMPLE={richSampleArtifact}");

    Console.WriteLine($"VISUAL_SAMPLE={samplePath}");
    Console.WriteLine("PASS: Word Engine DOCX and rich-authoring contract checks completed.");
}
finally
{
    try
    {
        Directory.Delete(temporaryRoot, recursive: true);
    }
    catch (IOException)
    {
        // Best-effort cleanup of test fixtures.
    }
    catch (UnauthorizedAccessException)
    {
        // Best-effort cleanup of test fixtures.
    }
}
