using System.IO.Compression;
using MimeKit;

namespace PersonalOfficeSuite.Outlook;

public sealed record OutlookMailbox(string Name, string Address);

public sealed record OutlookAttachmentDefinition(
    string FileName,
    string MediaType,
    byte[] Content);

public sealed record OutlookMessageDefinition(
    OutlookMailbox From,
    IReadOnlyList<OutlookMailbox> To,
    IReadOnlyList<OutlookMailbox> Cc,
    IReadOnlyList<OutlookMailbox> Bcc,
    string Subject,
    string TextBody,
    string? HtmlBody,
    DateTimeOffset Date,
    IReadOnlyList<OutlookAttachmentDefinition> Attachments);

public sealed record OutlookAttachmentSnapshot(string FileName, string MediaType);

public sealed record OutlookMessageSnapshot(
    string MessageId,
    string Subject,
    DateTimeOffset Date,
    OutlookMailbox From,
    IReadOnlyList<OutlookMailbox> To,
    IReadOnlyList<OutlookMailbox> Cc,
    IReadOnlyList<OutlookMailbox> Bcc,
    string TextBody,
    string HtmlBody,
    IReadOnlyList<OutlookAttachmentSnapshot> Attachments);

public sealed class OutlookMessageException : Exception
{
    public OutlookMessageException(string message) : base(message) { }
    public OutlookMessageException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Bounded RFC 5322 / MIME EML creation, inspection and attachment extraction.
/// This is a local file-format slice: it does not connect to a mailbox or send mail.
/// HTML is returned as data and must be sanitized by any future UI before rendering.
/// </summary>
public sealed class OutlookMessageService
{
    private const long MaximumEmlBytes = 32L * 1024 * 1024;
    private const long MaximumTotalAttachmentBytes = 20L * 1024 * 1024;
    private const int MaximumAttachmentBytes = 10 * 1024 * 1024;
    private const int MaximumAttachments = 10;
    private const int MaximumRecipients = 100;
    private const int MaximumBodyCharacters = 2_000_000;
    private const int MaximumSubjectCharacters = 512;
    private const int MaximumFileNameCharacters = 255;
    private const int MaximumMimeDepth = 16;

    public void CreateEml(
        string destinationPath,
        OutlookMessageDefinition definition,
        bool overwrite = false)
    {
        ValidateDefinition(definition);
        var destination = NormalizeDestination(destinationPath);
        var directory = Path.GetDirectoryName(destination)
            ?? throw new OutlookMessageException("The EML destination directory is invalid.");
        Directory.CreateDirectory(directory);

        if (File.Exists(destination) && !overwrite)
            throw new OutlookMessageException("The destination already exists. Set overwrite=true to replace it.");

        var temporary = CreateTemporaryPath(destination);
        try
        {
            using (var message = BuildMessage(definition))
            using (var stream = new FileStream(
                temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.WriteThrough))
            {
                message.WriteTo(stream);
                stream.Flush(flushToDisk: true);
            }

            // Reopen the serialized message before promotion. This is a parser/round-trip
            // gate, not a claim of full provider or Outlook-specific interoperability.
            var snapshot = InspectCore(temporary);
            if (snapshot.Subject != definition.Subject
                || snapshot.To.Count != definition.To.Count
                || snapshot.Attachments.Count != definition.Attachments.Count)
                throw new OutlookMessageException("The serialized EML did not preserve its required message envelope.");

            var info = new FileInfo(temporary);
            if (info.Length is <= 0 || info.Length > MaximumEmlBytes)
                throw new OutlookMessageException("The serialized EML exceeds the supported package-size limit.");

            File.Move(temporary, destination, overwrite);
        }
        catch (OutlookMessageException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or FormatException
                or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new OutlookMessageException("The EML message could not be created; the destination was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public OutlookMessageSnapshot Inspect(string emlPath)
    {
        var source = NormalizeExisting(emlPath);
        try { return InspectCore(source); }
        catch (OutlookMessageException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or FormatException
                or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new OutlookMessageException("The EML message could not be inspected.", exception);
        }
    }

    public byte[] ReadAttachment(string emlPath, int zeroBasedIndex)
    {
        if (zeroBasedIndex < 0)
            throw new OutlookMessageException("Attachment index must be zero or greater.");

        var source = NormalizeExisting(emlPath);
        try
        {
            using var message = LoadMessage(source);
            var attachments = message.Attachments.OfType<MimePart>().ToArray();
            if (zeroBasedIndex >= attachments.Length)
                throw new OutlookMessageException("Attachment index is outside the message.");
            var part = attachments[zeroBasedIndex];

            using var output = new MemoryStream();
            var content = part.Content
                ?? throw new OutlookMessageException("The selected MIME attachment has no content stream.");
            content.DecodeTo(output);
            if (output.Length > MaximumAttachmentBytes)
                throw new OutlookMessageException("Decoded attachment exceeds the supported size limit.");
            return output.ToArray();
        }
        catch (OutlookMessageException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or FormatException
                or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new OutlookMessageException("The EML attachment could not be decoded.", exception);
        }
    }

    private static MimeMessage BuildMessage(OutlookMessageDefinition definition)
    {
        var message = new MimeMessage
        {
            Subject = definition.Subject,
            Date = definition.Date,
            MessageId = $"{Guid.NewGuid():N}@personal-office-suite.invalid"
        };
        message.From.Add(ToMailbox(definition.From));
        AddRecipients(message.To, definition.To);
        AddRecipients(message.Cc, definition.Cc);
        AddRecipients(message.Bcc, definition.Bcc);

        MimeEntity body;
        if (!string.IsNullOrEmpty(definition.HtmlBody))
        {
            var alternative = new Multipart("alternative")
            {
                new TextPart("plain") { Text = definition.TextBody },
                new TextPart("html") { Text = definition.HtmlBody }
            };
            body = alternative;
        }
        else
        {
            body = new TextPart("plain") { Text = definition.TextBody };
        }

        if (definition.Attachments.Count > 0)
        {
            var mixed = new Multipart("mixed") { body };
            foreach (var attachment in definition.Attachments)
            {
                var contentType = ContentType.Parse(attachment.MediaType);
                var part = new MimePart(contentType)
                {
                    Content = new MimeContent(new MemoryStream(attachment.Content, writable: false)),
                    ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
                    ContentTransferEncoding = ContentEncoding.Base64,
                    FileName = attachment.FileName
                };
                mixed.Add(part);
            }
            body = mixed;
        }

        message.Body = body;
        return message;
    }

    private OutlookMessageSnapshot InspectCore(string path)
    {
        using var message = LoadMessage(path);
        var attachments = message.Attachments
            .OfType<MimePart>()
            .Select(part => new OutlookAttachmentSnapshot(
                SafeAttachmentName(part.FileName ?? part.ContentType.Name ?? "attachment.bin"),
                part.ContentType.MimeType))
            .ToArray();

        return new OutlookMessageSnapshot(
            message.MessageId ?? string.Empty,
            message.Subject ?? string.Empty,
            message.Date,
            FromMailbox(message.From.Mailboxes.FirstOrDefault()),
            ToMailboxes(message.To),
            ToMailboxes(message.Cc),
            ToMailboxes(message.Bcc),
            message.TextBody ?? string.Empty,
            message.HtmlBody ?? string.Empty,
            attachments);
    }

    private static MimeMessage LoadMessage(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var options = ParserOptions.Default.Clone();
        options.MaxMimeDepth = MaximumMimeDepth;
        options.MaxAddressGroupDepth = 8;
        options.MaxHeaderLength = 16 * 1024;
        return MimeMessage.Load(options, stream);
    }

    private static void ValidateDefinition(OutlookMessageDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(definition.From);
        ArgumentNullException.ThrowIfNull(definition.To);
        ArgumentNullException.ThrowIfNull(definition.Cc);
        ArgumentNullException.ThrowIfNull(definition.Bcc);
        ArgumentNullException.ThrowIfNull(definition.Attachments);

        if (definition.To.Count + definition.Cc.Count + definition.Bcc.Count is < 1 or > MaximumRecipients)
            throw new OutlookMessageException($"A message must have between 1 and {MaximumRecipients} recipients.");
        if (string.IsNullOrWhiteSpace(definition.Subject)
            || definition.Subject.Length > MaximumSubjectCharacters
            || HasHeaderControl(definition.Subject))
            throw new OutlookMessageException("Subject must be non-empty, bounded and free of header control characters.");
        if (definition.TextBody is null || definition.TextBody.Length > MaximumBodyCharacters)
            throw new OutlookMessageException("Plain-text body is missing or exceeds the supported character limit.");
        if (definition.HtmlBody is not null && definition.HtmlBody.Length > MaximumBodyCharacters)
            throw new OutlookMessageException("HTML body exceeds the supported character limit.");
        if (definition.Attachments.Count > MaximumAttachments)
            throw new OutlookMessageException($"A message may contain at most {MaximumAttachments} attachments.");

        _ = ToMailbox(definition.From);
        foreach (var mailbox in definition.To.Concat(definition.Cc).Concat(definition.Bcc))
            _ = ToMailbox(mailbox);

        long totalAttachmentBytes = 0;
        foreach (var attachment in definition.Attachments)
        {
            ArgumentNullException.ThrowIfNull(attachment);
            if (string.IsNullOrWhiteSpace(attachment.FileName)
                || attachment.FileName.Length > MaximumFileNameCharacters
                || Path.GetFileName(attachment.FileName) != attachment.FileName
                || attachment.FileName.Contains("..", StringComparison.Ordinal)
                || attachment.FileName.Any(char.IsControl))
                throw new OutlookMessageException("Attachment filename is invalid or unsafe.");
            if (string.IsNullOrWhiteSpace(attachment.MediaType) || attachment.MediaType.Length > 127
                || attachment.MediaType.Any(char.IsControl))
                throw new OutlookMessageException("Attachment media type is invalid.");
            if (attachment.Content is null || attachment.Content.Length > MaximumAttachmentBytes)
                throw new OutlookMessageException("Attachment is missing or exceeds the per-file size limit.");
            try { _ = ContentType.Parse(attachment.MediaType); }
            catch (FormatException exception)
            {
                throw new OutlookMessageException("Attachment media type is malformed.", exception);
            }
            totalAttachmentBytes = checked(totalAttachmentBytes + attachment.Content.Length);
            if (totalAttachmentBytes > MaximumTotalAttachmentBytes)
                throw new OutlookMessageException("Combined attachment content exceeds the message limit.");
        }
    }

    private static MailboxAddress ToMailbox(OutlookMailbox mailbox)
    {
        ArgumentNullException.ThrowIfNull(mailbox);
        if (string.IsNullOrWhiteSpace(mailbox.Address)
            || mailbox.Address.Length > 320
            || mailbox.Address.Any(char.IsControl)
            || mailbox.Address.Any(char.IsWhiteSpace))
            throw new OutlookMessageException("Email address is invalid.");
        if (mailbox.Name is null || mailbox.Name.Length > 255 || HasHeaderControl(mailbox.Name))
            throw new OutlookMessageException("Mailbox display name is invalid.");

        if (!MailboxAddress.TryParse(mailbox.Address, out var parsed))
            throw new OutlookMessageException("Email address must contain exactly one valid mailbox.");
        return new MailboxAddress(mailbox.Name, parsed.Address);
    }

    private static void AddRecipients(InternetAddressList target, IReadOnlyList<OutlookMailbox> source)
    {
        foreach (var mailbox in source)
            target.Add(ToMailbox(mailbox));
    }

    private static IReadOnlyList<OutlookMailbox> ToMailboxes(InternetAddressList list) =>
        list.Mailboxes
            .Select(mailbox => new OutlookMailbox(mailbox.Name ?? string.Empty, mailbox.Address))
            .ToArray();

    private static OutlookMailbox FromMailbox(MailboxAddress? mailbox) =>
        mailbox is null
            ? new OutlookMailbox(string.Empty, string.Empty)
            : new OutlookMailbox(mailbox.Name ?? string.Empty, mailbox.Address);

    private static bool HasHeaderControl(string value) =>
        value.Any(character => char.IsControl(character) && character is not '\t');

    private static string SafeAttachmentName(string value)
    {
        var name = Path.GetFileName(value.Replace('\\', '/'));
        return string.IsNullOrWhiteSpace(name) ? "attachment.bin" : name;
    }

    private static string NormalizeDestination(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".eml", StringComparison.OrdinalIgnoreCase))
            throw new OutlookMessageException("Destination must be a valid .eml file path.");
        try { return Path.GetFullPath(path); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new OutlookMessageException("Destination path is invalid.", exception);
        }
    }

    private static string NormalizeExisting(string path)
    {
        var fullPath = NormalizeDestination(path);
        if (!File.Exists(fullPath))
            throw new OutlookMessageException("The EML message does not exist.");
        var info = new FileInfo(fullPath);
        if (info.Length is <= 0 || info.Length > MaximumEmlBytes)
            throw new OutlookMessageException($"EML package must be between 1 byte and {MaximumEmlBytes} bytes.");
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new OutlookMessageException("Symbolic-link or reparse-point EML files are not supported.");
        return fullPath;
    }

    private static string CreateTemporaryPath(string target) =>
        Path.Combine(
            Path.GetDirectoryName(target)!,
            "." + Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N") + ".tmp.eml");

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
