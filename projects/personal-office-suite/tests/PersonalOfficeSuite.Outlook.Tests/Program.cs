using System.Security.Cryptography;
using System.Text;
using PersonalOfficeSuite.Outlook;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectOutlookException(Action action, string message)
{
    try { action(); }
    catch (OutlookMessageException) { return; }
    throw new InvalidOperationException(message);
}

static byte[] HashFile(string path) => SHA256.HashData(File.ReadAllBytes(path));

var root = Path.Combine(Path.GetTempPath(), "pos-outlook-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var service = new OutlookMessageService();
    var path = Path.Combine(root, "message.eml");
    var attachmentBytes = Encoding.UTF8.GetBytes("id,name\r\n1,alpha\r\n2,beta\r\n");

    var definition = new OutlookMessageDefinition(
        new OutlookMailbox("Operations", "operations@example.test"),
        [new OutlookMailbox("Recipient One", "one@example.test")],
        [new OutlookMailbox("Copy Recipient", "copy@example.test")],
        [new OutlookMailbox("Blind Copy", "blind@example.test")],
        "گزارش روزانه — Quarterly status",
        "Hello from the Personal Office Suite.\r\nThis is the plain-text alternative.",
        "<html><body><h1>Quarterly status</h1><p>Hello from the <b>Personal Office Suite</b>.</p></body></html>",
        new DateTimeOffset(2027, 1, 1, 10, 30, 0, TimeSpan.Zero),
        [
            new OutlookAttachmentDefinition(
                "report.csv",
                "text/csv",
                attachmentBytes)
        ]);

    service.CreateEml(path, definition);
    Require(File.Exists(path), "CreateEml must write an EML file.");

    var snapshot = service.Inspect(path);
    Require(snapshot.Subject == definition.Subject, "Unicode subject must round-trip.");
    Require(snapshot.From.Address == "operations@example.test", "Sender address must round-trip.");
    Require(snapshot.To.Count == 1 && snapshot.To[0].Address == "one@example.test", "To recipients must round-trip.");
    Require(snapshot.Cc.Count == 1 && snapshot.Cc[0].Address == "copy@example.test", "Cc recipients must round-trip.");
    Require(snapshot.Bcc.Count == 1 && snapshot.Bcc[0].Address == "blind@example.test", "Bcc recipients must round-trip.");
    Require(snapshot.TextBody.Contains("plain-text alternative", StringComparison.Ordinal),
        "Plain-text MIME alternative must round-trip.");
    Require(snapshot.HtmlBody.Contains("<h1>Quarterly status</h1>", StringComparison.Ordinal),
        "HTML MIME alternative must round-trip as data.");
    Require(snapshot.Attachments.Count == 1, "Attachment count must round-trip.");
    Require(snapshot.Attachments[0].FileName == "report.csv", "Attachment filename must round-trip.");
    Require(snapshot.Attachments[0].MediaType == "text/csv", "Attachment media type must round-trip.");
    Require(service.ReadAttachment(path, 0).SequenceEqual(attachmentBytes),
        "Decoded attachment bytes must match the original content.");

    var originalHash = HashFile(path);
    ExpectOutlookException(
        () => service.CreateEml(path, definition),
        "Existing EML destination must not be overwritten without explicit permission.");
    Require(HashFile(path).SequenceEqual(originalHash),
        "Rejected no-overwrite creation must preserve original file bytes.");

    ExpectOutlookException(
        () => service.ReadAttachment(path, -1),
        "Negative attachment indexes must be rejected.");
    ExpectOutlookException(
        () => service.ReadAttachment(path, 10),
        "Out-of-range attachment indexes must be rejected.");

    var plainOnlyPath = Path.Combine(root, "plain-only.eml");
    var plainOnly = definition with
    {
        Subject = "Plain-only message",
        Cc = [],
        Bcc = [],
        HtmlBody = null,
        Attachments = []
    };
    service.CreateEml(plainOnlyPath, plainOnly);
    var plainSnapshot = service.Inspect(plainOnlyPath);
    Require(plainSnapshot.TextBody.Contains("plain-text alternative", StringComparison.Ordinal),
        "Plain-only message body must round-trip.");
    Require(string.IsNullOrEmpty(plainSnapshot.HtmlBody), "Plain-only message must not invent an HTML body.");
    Require(plainSnapshot.Attachments.Count == 0, "Plain-only message must have no attachments.");

    var unsafeNamePath = Path.Combine(root, "unsafe-name.eml");
    ExpectOutlookException(
        () => service.CreateEml(
            unsafeNamePath,
            definition with
            {
                Attachments = [new OutlookAttachmentDefinition("../escape.txt", "text/plain", [1, 2, 3])]
            }),
        "Attachment path traversal names must be rejected.");

    var invalidAddressPath = Path.Combine(root, "invalid-address.eml");
    ExpectOutlookException(
        () => service.CreateEml(
            invalidAddressPath,
            definition with { To = [new OutlookMailbox("Bad", "not-an-address")] }),
        "Malformed email addresses must be rejected.");

    var invalidSubjectPath = Path.Combine(root, "invalid-subject.eml");
    ExpectOutlookException(
        () => service.CreateEml(
            invalidSubjectPath,
            definition with { Subject = "header\r\nInjected: yes" }),
        "Header injection in the subject must be rejected.");

    var tooManyAttachmentsPath = Path.Combine(root, "too-many-attachments.eml");
    var tooManyAttachments = Enumerable.Range(0, 11)
        .Select(i => new OutlookAttachmentDefinition($"file-{i}.txt", "text/plain", [65]))
        .ToArray();
    ExpectOutlookException(
        () => service.CreateEml(
            tooManyAttachmentsPath,
            definition with { Attachments = tooManyAttachments }),
        "Exceeding the attachment count limit must be rejected.");

    var corruptPath = Path.Combine(root, "corrupt.eml");
    File.WriteAllText(corruptPath, string.Empty);
    ExpectOutlookException(
        () => service.Inspect(corruptPath),
        "Empty EML files must be rejected.");

    Require(!File.Exists(unsafeNamePath)
        && !File.Exists(invalidAddressPath)
        && !File.Exists(invalidSubjectPath)
        && !File.Exists(tooManyAttachmentsPath),
        "Rejected EML creations must not leave partial destination files.");

    Console.WriteLine("PASS: RFC 5322/MIME EML create, Unicode headers, address groups, multipart bodies, attachment round-trip, limits and atomic rejection.");
}
finally
{
    try { Directory.Delete(root, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
