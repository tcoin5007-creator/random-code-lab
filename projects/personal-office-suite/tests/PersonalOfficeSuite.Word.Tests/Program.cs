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

    Console.WriteLine($"VISUAL_SAMPLE={samplePath}");
    Console.WriteLine("PASS: Word Engine DOCX round-trip contract checks completed.");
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
