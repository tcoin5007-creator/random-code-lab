using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PersonalOfficeSuite.OneNote;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectOneNoteException(Action action, string message)
{
    try { action(); }
    catch (OneNoteNotebookException) { return; }
    throw new InvalidOperationException(message);
}

static byte[] HashFile(string path) => SHA256.HashData(File.ReadAllBytes(path));

var root = Path.Combine(Path.GetTempPath(), "pos-onenote-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var service = new OneNoteNotebookService();
    var path = Path.Combine(root, "research.posnote");
    var imageBytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4, 5, 6 };

    var definition = new OneNoteNotebookDefinition(
        "Research Notebook — 2027",
        [
            new OneNoteSectionDefinition(
                "ideas",
                "Ideas and research",
                [
                    new OneNotePageDefinition(
                        "first-page",
                        "Initial notes",
                        [
                            new OneNoteBlockDefinition("heading-1", OneNoteBlockKind.Heading, "Project goals"),
                            new OneNoteBlockDefinition("text-1", OneNoteBlockKind.Text, "The native notebook stores structured blocks.\nSecond line remains part of the same text block."),
                            new OneNoteBlockDefinition("todo-1", OneNoteBlockKind.ToDo, "Review source material")
                        ],
                        [
                            new OneNoteAttachmentDefinition(
                                "diagram-1",
                                "diagram.png",
                                "image/png",
                                imageBytes)
                        ]),
                    new OneNotePageDefinition(
                        "second-page",
                        "Follow-up",
                        [
                            new OneNoteBlockDefinition("text-2", OneNoteBlockKind.Text, "Second page content.")
                        ])
                ]),
            new OneNoteSectionDefinition(
                "archive",
                "Archive",
                [
                    new OneNotePageDefinition(
                        "archive-page",
                        "Archived item",
                        [
                            new OneNoteBlockDefinition("text-3", OneNoteBlockKind.Text, "Archived text.")
                        ])
                ])
        ]);

    service.Create(path, definition);
    Require(File.Exists(path), "Create must write the .posnote package.");

    var snapshot = service.Inspect(path);
    Require(snapshot.Title == definition.Title, "Notebook title must round-trip.");
    Require(snapshot.FormatVersion == 1, "Notebook format version must be recorded.");
    Require(snapshot.Sections.Count == 2, "Both sections must be present.");
    var firstPage = snapshot.Sections.Single(section => section.Id == "ideas")
        .Pages.Single(page => page.Id == "first-page");
    Require(firstPage.Title == "Initial notes", "Page title must round-trip.");
    Require(firstPage.Blocks.Count == 3, "Text, heading and ToDo blocks must round-trip.");
    Require(firstPage.Blocks.Single(block => block.Id == "text-1").Text.Contains("\nSecond line", StringComparison.Ordinal),
        "Newlines inside text blocks must round-trip.");
    Require(firstPage.Blocks.Single(block => block.Id == "todo-1").Kind == OneNoteBlockKind.ToDo,
        "ToDo block kind must round-trip.");
    Require(firstPage.Attachments.Single().FileName == "diagram.png",
        "Attachment metadata must round-trip.");
    Require(service.ReadAttachment(path, "ideas", "first-page", "diagram-1").SequenceEqual(imageBytes),
        "Attachment payload must be preserved byte-for-byte.");

    service.SetTodoChecked(path, "ideas", "first-page", "todo-1", true);
    snapshot = service.Inspect(path);
    firstPage = snapshot.Sections.Single(section => section.Id == "ideas")
        .Pages.Single(page => page.Id == "first-page");
    Require(firstPage.Blocks.Single(block => block.Id == "todo-1").IsChecked,
        "Todo state must be persisted.");

    ExpectOneNoteException(
        () => service.SetTodoChecked(path, "ideas", "first-page", "text-1", true),
        "A text block must not be changed to a checked ToDo.");

    service.AppendPage(
        path,
        "ideas",
        new OneNotePageDefinition(
            "third-page",
            "New page",
            [
                new OneNoteBlockDefinition("new-text", OneNoteBlockKind.Text, "Appended page content.")
            ]));
    snapshot = service.Inspect(path);
    Require(snapshot.Sections.Single(section => section.Id == "ideas").Pages.Count == 3,
        "AppendPage must add the page to the requested section.");
    Require(snapshot.Sections.Single(section => section.Id == "ideas").Pages.Last().Id == "third-page",
        "Appended page must appear at the end of the section.");

    service.RemovePage(path, "ideas", "second-page");
    service.RemovePage(path, "ideas", "third-page");
    service.RemovePage(path, "archive", "archive-page");
    snapshot = service.Inspect(path);
    Require(snapshot.Sections.Sum(section => section.Pages.Count) == 1
        && snapshot.Sections.Single(section => section.Id == "ideas").Pages.Single().Id == "first-page",
        "Page removal must retain the expected sole remaining page.");

    var beforeLastPageRemoval = HashFile(path);
    ExpectOneNoteException(
        () => service.RemovePage(path, "ideas", "first-page"),
        "The notebook must retain at least one page.");
    Require(HashFile(path).SequenceEqual(beforeLastPageRemoval),
        "Rejected removal of the last page must preserve the original package bytes.");

    var beforeNoOverwrite = HashFile(path);
    ExpectOneNoteException(
        () => service.Create(path, definition),
        "Create must not overwrite an existing notebook unless explicitly requested.");
    Require(HashFile(path).SequenceEqual(beforeNoOverwrite),
        "Rejected no-overwrite creation must preserve original notebook bytes.");

    ExpectOneNoteException(
        () => service.Create(
            Path.Combine(root, "unsupported.onepkg"),
            definition),
        "The native engine must reject the OneNote .onepkg extension.");
    Require(!File.Exists(Path.Combine(root, "unsupported.onepkg")),
        "Rejected .onepkg creation must not leave a file.");

    ExpectOneNoteException(
        () => service.AppendPage(
            path,
            "missing-section",
            new OneNotePageDefinition("new-page", "Title", [])),
        "Appending to an unknown section must be rejected.");

    ExpectOneNoteException(
        () => service.Create(
            Path.Combine(root, "unsafe.posnote"),
            new OneNoteNotebookDefinition(
                "Unsafe",
                [
                    new OneNoteSectionDefinition(
                        "s1",
                        "Section",
                        [
                            new OneNotePageDefinition(
                                "p1",
                                "Page",
                                [],
                                [new OneNoteAttachmentDefinition("../escape", "../escape.png", "image/png", [1, 2, 3])])
                        ])
                ])),
        "Path-traversal attachment names and IDs must be rejected.");
    Require(!File.Exists(Path.Combine(root, "unsafe.posnote")),
        "Rejected notebook creation must not leave a partial package.");

    var traversalPath = Path.Combine(root, "traversal.posnote");
    using (var stream = File.Create(traversalPath))
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
    {
        var entry = archive.CreateEntry("../escape.txt");
        using (var writer = new StreamWriter(entry.Open()))
        {
            writer.Write("unsafe");
        }
        archive.CreateEntry("manifest.json");
    }
    ExpectOneNoteException(
        () => service.Inspect(traversalPath),
        "ZIP path traversal entries must be rejected.");

    var tamperedPath = Path.Combine(root, "tampered.posnote");
    File.Copy(path, tamperedPath);
    using (var archive = ZipFile.Open(tamperedPath, ZipArchiveMode.Update))
    {
        var payload = archive.GetEntry("attachments/diagram-1.bin")
            ?? throw new InvalidOperationException("Expected attachment package entry.");
        payload.Delete();
        var replacement = archive.CreateEntry("attachments/diagram-1.bin");
        using var output = replacement.Open();
        output.Write(new byte[] { 0, 0, 0, 0 });
    }
    ExpectOneNoteException(
        () => service.Inspect(tamperedPath),
        "Attachment payload tampering must be detected by the stored SHA-256/length metadata.");

    var duplicateAttachmentPath = Path.Combine(root, "duplicate-attachment.posnote");
    ExpectOneNoteException(
        () => service.Create(
            duplicateAttachmentPath,
            new OneNoteNotebookDefinition(
                "Duplicate attachment IDs",
                [
                    new OneNoteSectionDefinition(
                        "s1",
                        "Section",
                        [
                            new OneNotePageDefinition(
                                "p1", "Page 1", [],
                                [new OneNoteAttachmentDefinition("same-id", "a.bin", "application/octet-stream", [1])]),
                            new OneNotePageDefinition(
                                "p2", "Page 2", [],
                                [new OneNoteAttachmentDefinition("same-id", "b.bin", "application/octet-stream", [2])])
                        ])
                ])),
        "Attachment IDs must be unique across the whole notebook package.");
    Require(!File.Exists(duplicateAttachmentPath),
        "Duplicate attachment ID rejection must not leave a partial notebook.");

    var corruptPath = Path.Combine(root, "corrupt.posnote");
    File.WriteAllText(corruptPath, "not a zip package", Encoding.UTF8);
    ExpectOneNoteException(
        () => service.Inspect(corruptPath),
        "Corrupt notebook packages must be rejected.");

    Console.WriteLine("PASS: .posnote create/inspect, sections/pages, text/heading/ToDo blocks, attachment round-trip, mutation, atomic rejection and ZIP safety.");
}
finally
{
    try { Directory.Delete(root, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
