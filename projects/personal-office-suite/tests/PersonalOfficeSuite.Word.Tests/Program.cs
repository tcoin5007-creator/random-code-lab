using System.Security.Cryptography;
using DocumentFormat.OpenXml.Packaging;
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
    Console.WriteLine("PASS: create DOCX and read all expected paragraphs.");

    File.Copy(samplePath, testPath);
    byte[] preservedPayload = [0x50, 0x4f, 0x53, 0x2d, 0x57, 0x4f, 0x52, 0x44, 0x00, 0xff, 0x10];

    using (var document = WordprocessingDocument.Open(testPath, true))
    {
        var mainPart = document.MainDocumentPart
            ?? throw new InvalidOperationException("MainDocumentPart was not created.");

        var customPart = mainPart.AddNewPart<CustomXmlPart>("application/xml");
        using var payloadStream = new MemoryStream(preservedPayload);
        customPart.FeedData(payloadStream);
    }

    service.AppendParagraph(testPath, new WordParagraph("Appended paragraph survives save and reopen.", Bold: true));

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

        using var customStream = customPart.GetStream(FileMode.Open, FileAccess.Read);
        using var memory = new MemoryStream();
        customStream.CopyTo(memory);
        Require(
            SHA256.HashData(memory.ToArray()).SequenceEqual(SHA256.HashData(preservedPayload)),
            "The unrelated custom XML package part content changed during the edit.");
    }

    Console.WriteLine("PASS: append paragraph, save/reopen, and preserve unrelated custom XML part.");

    var validationErrors = service.ValidatePackage(samplePath);
    Require(
        validationErrors.Count == 0,
        "The generated visual sample failed Open XML validation: " + string.Join(" | ", validationErrors));
    Console.WriteLine("PASS: generated DOCX passes OpenXmlValidator.");

    var beforeFailedOperation = SHA256.HashData(File.ReadAllBytes(invalidPath = Path.Combine(temporaryRoot, "invalid.docx")));
}
catch (DirectoryNotFoundException)
{
    throw;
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
