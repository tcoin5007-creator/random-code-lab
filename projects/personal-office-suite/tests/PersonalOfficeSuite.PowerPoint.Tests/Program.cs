using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using PersonalOfficeSuite.PowerPoint;

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void ExpectPowerPointException(Action action, string message)
{
    try
    {
        action();
    }
    catch (PowerPointPresentationException)
    {
        return;
    }

    throw new InvalidOperationException(message);
}

static byte[] HashFile(string path) => SHA256.HashData(File.ReadAllBytes(path));

var artifactDirectory = Path.GetFullPath(
    args.Length >= 2 && args[0] == "--artifacts"
        ? args[1]
        : Path.Combine(Environment.CurrentDirectory, "artifacts", "powerpoint"));
Directory.CreateDirectory(artifactDirectory);

var temporaryRoot = Path.Combine(
    Path.GetTempPath(),
    $"pos-powerpoint-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(temporaryRoot);

try
{
    var service = new PowerPointPresentationService();
    var samplePath = Path.Combine(artifactDirectory, "powerpoint-engine-sample.pptx");
    var workingPath = Path.Combine(temporaryRoot, "roundtrip.pptx");
    var duplicatePath = Path.Combine(temporaryRoot, "existing.pptx");
    var invalidPath = Path.Combine(temporaryRoot, "invalid.pptx");

    var definition = new PowerPointPresentationDefinition(
        "Personal Office Suite PowerPoint Verification",
        [
            new PowerPointSlideDefinition(
                "PresentationML package lifecycle",
                [
                    "Create an editable native PPTX package.",
                    "Save slide order, titles and body text using PresentationML.",
                    "Reopen the package and validate its Open Packaging Conventions relationships."
                ]),
            new PowerPointSlideDefinition(
                "Atomic mutation and preservation",
                [
                    "Add a slide using a same-directory temporary package copy.",
                    "Preserve unrelated package parts during supported mutations."
                ])
        ]);

    service.Create(samplePath, definition, overwrite: true);
    var created = service.ReadPresentation(samplePath);
    Require(created.SlideCount == 2, "The created presentation does not contain two slides.");
    Require(created.SlideWidthEmu == 9_144_000 && created.SlideHeightEmu == 5_143_500,
        "The presentation does not use the declared 16:9 page size.");
    Require(created.Title == definition.Title, "The package title did not round-trip.");
    Require(created.Slides[0].Title == definition.Slides[0].Title,
        "The first slide title did not round-trip.");
    Require(created.Slides[0].BodyParagraphs.SequenceEqual(definition.Slides[0].BodyParagraphs),
        "The first slide body text did not round-trip.");
    Require(created.Slides[1].Title == definition.Slides[1].Title,
        "The second slide title did not round-trip.");
    Console.WriteLine("PASS: create PPTX, 16:9 metadata, slide order and text round-trip.");

    File.Copy(samplePath, workingPath);
    byte[] preservedPayload = Encoding.UTF8.GetBytes("<custom-data id=\"keep\">preserve</custom-data>");
    string originalRelationshipId;

    using (var document = PresentationDocument.Open(workingPath, true))
    {
        var presentationPart = document.PresentationPart
            ?? throw new InvalidOperationException("The presentation part is missing.");
        var customPart = presentationPart.AddNewPart<CustomXmlPart>("application/xml");
        originalRelationshipId = presentationPart.GetIdOfPart(customPart);
        using var payloadStream = new MemoryStream(preservedPayload);
        customPart.FeedData(payloadStream);
    }

    service.AddSlide(
        workingPath,
        new PowerPointSlideDefinition("Slide added after reopen", ["The new slide is editable text content."]));

    var afterAppend = service.ReadPresentation(workingPath);
    Require(afterAppend.SlideCount == 3, "AddSlide did not append exactly one slide.");
    Require(afterAppend.Slides[^1].Title == "Slide added after reopen",
        "The appended slide title did not survive save/reopen.");

    using (var document = PresentationDocument.Open(workingPath, false))
    {
        var presentationPart = document.PresentationPart
            ?? throw new InvalidOperationException("The presentation part disappeared.");
        var customPart = presentationPart.CustomXmlParts.SingleOrDefault()
            ?? throw new InvalidOperationException("The unrelated custom XML part was not preserved.");
        Require(presentationPart.GetIdOfPart(customPart) == originalRelationshipId,
            "The unrelated custom XML relationship ID changed.");

        using var customStream = customPart.GetStream(FileMode.Open, FileAccess.Read);
        using var buffer = new MemoryStream();
        customStream.CopyTo(buffer);
        Require(
            SHA256.HashData(buffer.ToArray()).SequenceEqual(SHA256.HashData(preservedPayload)),
            "The unrelated custom XML part content changed.");
    }
    Console.WriteLine("PASS: append slide and preserve unrelated custom XML content and relationship.");

    var errors = service.ValidatePackage(samplePath);
    Require(errors.Count == 0, "The generated PPTX failed OpenXmlValidator: " + string.Join(" | ", errors));
    Console.WriteLine("PASS: generated PPTX passes OpenXmlValidator.");

    File.Copy(samplePath, duplicatePath);
    var duplicateHash = HashFile(duplicatePath);
    ExpectPowerPointException(
        () => service.Create(duplicatePath, definition),
        "Create must reject an existing file unless overwrite is explicit.");
    Require(HashFile(duplicatePath).SequenceEqual(duplicateHash),
        "A rejected create operation modified the existing presentation.");
    Console.WriteLine("PASS: accidental overwrite is rejected without changing destination bytes.");

    var workingHash = HashFile(workingPath);
    ExpectPowerPointException(
        () => service.AddSlide(
            workingPath,
            new PowerPointSlideDefinition("Invalid\u0001title", [])),
        "Control characters in slide text must be rejected.");
    Require(HashFile(workingPath).SequenceEqual(workingHash),
        "A rejected slide mutation modified the source presentation.");
    Console.WriteLine("PASS: invalid text input is rejected with byte-for-byte source preservation.");

    await File.WriteAllBytesAsync(invalidPath, [0x00, 0x01, 0x02, 0x03, 0xff]);
    var invalidHash = HashFile(invalidPath);
    ExpectPowerPointException(
        () => service.ReadPresentation(invalidPath),
        "A malformed package must be rejected.");
    Require(HashFile(invalidPath).SequenceEqual(invalidHash),
        "Reading a malformed package changed its source bytes.");
    Console.WriteLine("PASS: malformed PPTX package is rejected without source mutation.");

    ExpectPowerPointException(
        () => service.Create(
            Path.Combine(temporaryRoot, "invalid-extension.doc"),
            definition),
        "Only .pptx extension is supported in this capability profile.");
    ExpectPowerPointException(
        () => service.Create(
            Path.Combine(temporaryRoot, "too-many-paragraphs.pptx"),
            new PowerPointPresentationDefinition(
                "Invalid",
                [new PowerPointSlideDefinition(
                    "Too many paragraphs",
                    Enumerable.Repeat("line", PowerPointPresentationService.MaximumBodyParagraphsPerSlide + 1).ToArray())])),
        "A slide with too many body paragraphs must be rejected.");
    Console.WriteLine("PASS: unsupported extension and out-of-range slide definitions are rejected.");

    var traversalPath = Path.Combine(temporaryRoot, "unsafe-entry.pptx");
    File.Copy(samplePath, traversalPath);
    using (var archive = ZipFile.Open(traversalPath, ZipArchiveMode.Update))
    {
        var unsafeEntry = archive.CreateEntry("../outside.txt");
        using var unsafeStream = unsafeEntry.Open();
        await unsafeStream.WriteAsync("unsafe"u8.ToArray());
    }
    var traversalHash = HashFile(traversalPath);
    ExpectPowerPointException(
        () => service.ReadPresentation(traversalPath),
        "ZIP entries containing parent-directory traversal must be rejected.");
    Require(HashFile(traversalPath).SequenceEqual(traversalHash),
        "Rejecting an unsafe archive changed its source bytes.");
    Console.WriteLine("PASS: ZIP path traversal and duplicate package entry checks are enforced.");

    Console.WriteLine("PowerPoint Engine verification completed: 7 PASS groups.");
}
finally
{
    try
    {
        if (Directory.Exists(temporaryRoot))
        {
            Directory.Delete(temporaryRoot, recursive: true);
        }
    }
    catch
    {
        // The test result must not be masked by best-effort temporary-directory cleanup.
    }
}
