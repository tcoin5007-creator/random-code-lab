using System.Security.Cryptography;
using PersonalOfficeSuite.PowerPoint;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectPowerPointException(Action action, string message)
{
    try { action(); }
    catch (PowerPointDocumentException) { return; }
    throw new InvalidOperationException(message);
}

static byte[] HashFile(string path) => SHA256.HashData(File.ReadAllBytes(path));

var keepArtifacts = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]);
var root = keepArtifacts
    ? Path.GetFullPath(args[0])
    : Path.Combine(Path.GetTempPath(), "pos-powerpoint-tests-" + Guid.NewGuid().ToString("N"));
if (Directory.Exists(root) && keepArtifacts)
    Directory.Delete(root, recursive: true);
Directory.CreateDirectory(root);
try
{
    var path = Path.Combine(root, "presentation.pptx");
    var service = new PowerPointPresentationService();

    service.Create(
        path,
        new PowerPointPresentationDefinition(
            "Quarterly Results",
            [
                new PowerPointSlideDefinition("Executive Summary", ["Revenue increased.", "Costs remained controlled."]),
                new PowerPointSlideDefinition("Next Steps", ["Expand coverage.", "Improve operating margin."])
            ]));

    Require(File.Exists(path), "Create must write the PPTX file.");
    Require(service.Validate(path).Count == 0, "New PPTX must pass Open XML validation.");

    var snapshot = service.Inspect(path);
    Require(snapshot.Title == "Quarterly Results", "Presentation title must round-trip.");
    Require(snapshot.SlideCount == 2, "Both slides must be created.");
    Require(snapshot.Slides[0].Title == "Executive Summary", "First slide title must round-trip.");
    Require(snapshot.Slides[0].Paragraphs.Contains("Revenue increased."), "Slide body text must round-trip.");
    Require(snapshot.Slides[1].Title == "Next Steps", "Second slide title must round-trip.");

    service.AppendSlide(path, new PowerPointSlideDefinition("Risks", ["Execution capacity.", "Supplier concentration."]));
    snapshot = service.Inspect(path);
    Require(snapshot.SlideCount == 3, "Appending a slide must increase slide count.");
    Require(snapshot.Slides[2].Title == "Risks", "Appended slide must be last.");

    service.RemoveSlide(path, 1);
    snapshot = service.Inspect(path);
    Require(snapshot.SlideCount == 2, "Removing a slide must reduce slide count.");
    Require(snapshot.Slides.Select(slide => slide.Title).SequenceEqual(["Executive Summary", "Risks"]),
        "Removing a slide must preserve the order of remaining slides.");

    ExpectPowerPointException(
        () => service.RemoveSlide(path, -1),
        "Negative slide positions must be rejected.");
    ExpectPowerPointException(
        () => service.RemoveSlide(path, 9),
        "Out-of-range slide positions must be rejected.");

    service.RemoveSlide(path, 0);
    snapshot = service.Inspect(path);
    Require(snapshot.SlideCount == 1 && snapshot.Slides[0].Title == "Risks",
        "Removing a slide while two remain must leave the expected final slide.");

    var beforeLastSlideRemoval = HashFile(path);
    ExpectPowerPointException(
        () => service.RemoveSlide(path, 0),
        "Removing the final remaining slide must be rejected.");
    Require(HashFile(path).SequenceEqual(beforeLastSlideRemoval),
        "A rejected last-slide deletion must preserve the original package bytes.");

    var beforeNoOverwrite = HashFile(path);
    ExpectPowerPointException(
        () => service.Create(
            path,
            new PowerPointPresentationDefinition("Replacement", [new PowerPointSlideDefinition("Replacement", [])])),
        "Create must reject overwriting an existing file unless explicitly requested.");
    Require(HashFile(path).SequenceEqual(beforeNoOverwrite),
        "A rejected no-overwrite create must preserve the original file bytes.");

    ExpectPowerPointException(
        () => service.Create(
            Path.Combine(root, "invalid.pptx"),
            new PowerPointPresentationDefinition("Invalid", [])),
        "An empty presentation must be rejected.");

    ExpectPowerPointException(
        () => service.AppendSlide(path, new PowerPointSlideDefinition("", ["Body"])),
        "A slide with no title must be rejected.");

    Require(service.Validate(path).Count == 0, "The final presentation must remain valid.");
    Console.WriteLine("PASS: native PPTX create, metadata, slide text, append/remove, package validation and atomic rejection.");
}
finally
{
    if (!keepArtifacts)
    {
        try { Directory.Delete(root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
