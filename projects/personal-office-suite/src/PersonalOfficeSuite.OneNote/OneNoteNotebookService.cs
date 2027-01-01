using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PersonalOfficeSuite.OneNote;

public enum OneNoteBlockKind
{
    Text,
    Heading,
    ToDo
}

public sealed record OneNoteBlockDefinition(
    string Id,
    OneNoteBlockKind Kind,
    string Text,
    bool IsChecked = false);

public sealed record OneNoteAttachmentDefinition(
    string Id,
    string FileName,
    string MediaType,
    byte[] Content);

public sealed record OneNotePageDefinition(
    string Id,
    string Title,
    IReadOnlyList<OneNoteBlockDefinition> Blocks,
    IReadOnlyList<OneNoteAttachmentDefinition>? Attachments = null);

public sealed record OneNoteSectionDefinition(
    string Id,
    string Title,
    IReadOnlyList<OneNotePageDefinition> Pages);

public sealed record OneNoteNotebookDefinition(
    string Title,
    IReadOnlyList<OneNoteSectionDefinition> Sections);

public sealed record OneNoteAttachmentSnapshot(
    string Id,
    string FileName,
    string MediaType,
    long Length,
    string Sha256);

public sealed record OneNoteBlockSnapshot(
    string Id,
    OneNoteBlockKind Kind,
    string Text,
    bool IsChecked);

public sealed record OneNotePageSnapshot(
    string Id,
    string Title,
    IReadOnlyList<OneNoteBlockSnapshot> Blocks,
    IReadOnlyList<OneNoteAttachmentSnapshot> Attachments);

public sealed record OneNoteSectionSnapshot(
    string Id,
    string Title,
    IReadOnlyList<OneNotePageSnapshot> Pages);

public sealed record OneNoteNotebookSnapshot(
    string Title,
    int FormatVersion,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    IReadOnlyList<OneNoteSectionSnapshot> Sections);

public sealed class OneNoteNotebookException : Exception
{
    public OneNoteNotebookException(string message) : base(message) { }
    public OneNoteNotebookException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Local-first notebook/page package service using the native Personal Office Suite
/// .posnote ZIP/JSON format. It is not a Microsoft OneNote .one/.onepkg parser.
/// HTML, URLs, scripts, embedded content and attachments are stored as inert data.
/// </summary>
public sealed class OneNoteNotebookService
{
    private const int FormatVersion = 1;
    private const string ApplicationId = "PersonalOfficeSuite.OneNote";
    private const long MaximumPackageBytes = 100L * 1024 * 1024;
    private const long MaximumExpandedBytes = 200L * 1024 * 1024;
    private const int MaximumEntries = 5_000;
    private const double MaximumCompressionRatio = 150;
    private const int MaximumSections = 128;
    private const int MaximumPages = 1_000;
    private const int MaximumBlocksPerPage = 500;
    private const int MaximumAttachmentsPerPage = 10;
    private const int MaximumAttachmentBytes = 10 * 1024 * 1024;
    private const long MaximumTotalAttachmentBytes = 80L * 1024 * 1024;
    private const int MaximumTextCharacters = 1_000_000;
    private const int MaximumTitleCharacters = 255;
    private const int MaximumIdCharacters = 64;

    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public void Create(string destinationPath, OneNoteNotebookDefinition definition, bool overwrite = false)
    {
        ValidateDefinition(definition);
        var destination = NormalizeDestination(destinationPath);
        var directory = Path.GetDirectoryName(destination)
            ?? throw new OneNoteNotebookException("Notebook destination directory is invalid.");
        Directory.CreateDirectory(directory);

        if (File.Exists(destination) && !overwrite)
            throw new OneNoteNotebookException("The notebook already exists. Set overwrite=true to replace it.");

        var now = DateTimeOffset.UtcNow;
        var manifest = new ManifestData
        {
            FormatVersion = FormatVersion,
            ApplicationId = ApplicationId,
            CreatedUtc = now,
            UpdatedUtc = now
        };
        var notebook = ConvertDefinition(definition);
        var attachments = CollectAttachments(definition);

        var temporary = CreateTemporaryPath(destination);
        try
        {
            WritePackage(temporary, manifest, notebook, attachments);
            _ = LoadPackage(temporary);
            var info = new FileInfo(temporary);
            if (info.Length is <= 0 || info.Length > MaximumPackageBytes)
                throw new OneNoteNotebookException("Generated notebook exceeds the supported package-size limit.");
            File.Move(temporary, destination, overwrite);
        }
        catch (OneNoteNotebookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException
                or JsonException or ArgumentException or InvalidOperationException or OverflowException)
        {
            throw new OneNoteNotebookException("Notebook creation failed; the destination was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    public OneNoteNotebookSnapshot Inspect(string notebookPath)
    {
        var source = NormalizeExisting(notebookPath);
        try { return ToSnapshot(LoadPackage(source)); }
        catch (OneNoteNotebookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException
                or JsonException or ArgumentException or InvalidOperationException)
        {
            throw new OneNoteNotebookException("Notebook package could not be inspected.", exception);
        }
    }

    public void AppendPage(string notebookPath, string sectionId, OneNotePageDefinition page)
    {
        ValidatePage(page);
        ValidateId(sectionId, "section");
        Mutate(notebookPath, loaded =>
        {
            var section = loaded.Notebook.Sections.SingleOrDefault(
                item => string.Equals(item.Id, sectionId, StringComparison.Ordinal))
                ?? throw new OneNoteNotebookException($"Section '{sectionId}' does not exist.");

            if (loaded.Notebook.Sections.Sum(item => item.Pages.Count) >= MaximumPages)
                throw new OneNoteNotebookException($"A notebook may contain at most {MaximumPages} pages.");

            if (loaded.Notebook.Sections.SelectMany(item => item.Pages)
                .Any(item => string.Equals(item.Id, page.Id, StringComparison.Ordinal)))
                throw new OneNoteNotebookException($"Page ID '{page.Id}' is already in use.");

            var existingAttachmentIds = loaded.Notebook.Sections
                .SelectMany(item => item.Pages)
                .SelectMany(item => item.Attachments)
                .Select(item => item.Id)
                .ToHashSet(StringComparer.Ordinal);
            var currentAttachmentBytes = loaded.Notebook.Sections
                .SelectMany(item => item.Pages)
                .SelectMany(item => item.Attachments)
                .Sum(item => item.Length);
            foreach (var attachment in page.Attachments ?? [])
            {
                if (!existingAttachmentIds.Add(attachment.Id))
                    throw new OneNoteNotebookException($"Attachment ID '{attachment.Id}' is already in use.");
                currentAttachmentBytes = checked(currentAttachmentBytes + attachment.Content.LongLength);
                if (currentAttachmentBytes > MaximumTotalAttachmentBytes)
                    throw new OneNoteNotebookException("Notebook attachments exceed the aggregate size limit.");
            }

            section.Pages.Add(ConvertPage(page, loaded.Attachments));
        });
    }

    public void SetTodoChecked(
        string notebookPath,
        string sectionId,
        string pageId,
        string blockId,
        bool isChecked)
    {
        ValidateId(sectionId, "section");
        ValidateId(pageId, "page");
        ValidateId(blockId, "block");
        Mutate(notebookPath, loaded =>
        {
            var page = FindPage(loaded.Notebook, sectionId, pageId);
            var block = page.Blocks.SingleOrDefault(
                item => string.Equals(item.Id, blockId, StringComparison.Ordinal))
                ?? throw new OneNoteNotebookException($"Block '{blockId}' does not exist.");
            if (block.Kind != OneNoteBlockKind.ToDo)
                throw new OneNoteNotebookException("Only ToDo blocks can change their checked state.");
            block.IsChecked = isChecked;
        });
    }

    public void RemovePage(string notebookPath, string sectionId, string pageId)
    {
        ValidateId(sectionId, "section");
        ValidateId(pageId, "page");
        Mutate(notebookPath, loaded =>
        {
            var section = loaded.Notebook.Sections.SingleOrDefault(
                item => string.Equals(item.Id, sectionId, StringComparison.Ordinal))
                ?? throw new OneNoteNotebookException($"Section '{sectionId}' does not exist.");
            var page = section.Pages.SingleOrDefault(
                item => string.Equals(item.Id, pageId, StringComparison.Ordinal))
                ?? throw new OneNoteNotebookException($"Page '{pageId}' does not exist.");

            if (loaded.Notebook.Sections.Sum(item => item.Pages.Count) <= 1)
                throw new OneNoteNotebookException("A notebook must retain at least one page.");

            foreach (var attachment in page.Attachments)
                loaded.Attachments.Remove(attachment.EntryPath);
            section.Pages.Remove(page);
        });
    }

    public byte[] ReadAttachment(
        string notebookPath,
        string sectionId,
        string pageId,
        string attachmentId)
    {
        ValidateId(sectionId, "section");
        ValidateId(pageId, "page");
        ValidateId(attachmentId, "attachment");
        var source = NormalizeExisting(notebookPath);
        try
        {
            var loaded = LoadPackage(source);
            var page = FindPage(loaded.Notebook, sectionId, pageId);
            var attachment = page.Attachments.SingleOrDefault(
                item => string.Equals(item.Id, attachmentId, StringComparison.Ordinal))
                ?? throw new OneNoteNotebookException($"Attachment '{attachmentId}' does not exist.");
            if (!loaded.Attachments.TryGetValue(attachment.EntryPath, out var content))
                throw new OneNoteNotebookException("Attachment payload is missing.");
            return content.ToArray();
        }
        catch (OneNoteNotebookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException
                or JsonException or ArgumentException or InvalidOperationException)
        {
            throw new OneNoteNotebookException("Attachment could not be read.", exception);
        }
    }

    private void Mutate(string notebookPath, Action<LoadedPackage> mutation)
    {
        var source = NormalizeExisting(notebookPath);
        var temporary = CreateTemporaryPath(source);
        try
        {
            var loaded = LoadPackage(source);
            mutation(loaded);
            loaded.Manifest.UpdatedUtc = DateTimeOffset.UtcNow;

            WritePackage(temporary, loaded.Manifest, loaded.Notebook, loaded.Attachments);
            _ = LoadPackage(temporary);
            var info = new FileInfo(temporary);
            if (info.Length is <= 0 || info.Length > MaximumPackageBytes)
                throw new OneNoteNotebookException("Mutated notebook exceeds the supported package-size limit.");
            File.Move(temporary, source, overwrite: true);
        }
        catch (OneNoteNotebookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException
                or JsonException or ArgumentException or InvalidOperationException or OverflowException)
        {
            throw new OneNoteNotebookException("Notebook mutation failed; the original package was not replaced.", exception);
        }
        finally { TryDelete(temporary); }
    }

    private static LoadedPackage LoadPackage(string path)
    {
        ValidateZipEnvelope(path);
        using var archive = ZipFile.OpenRead(path);
        var manifestEntry = archive.GetEntry("manifest.json")
            ?? throw new OneNoteNotebookException("Notebook manifest is missing.");
        var notebookEntry = archive.GetEntry("notebook.json")
            ?? throw new OneNoteNotebookException("Notebook data is missing.");

        var manifest = JsonSerializer.Deserialize<ManifestData>(ReadEntry(manifestEntry, 64 * 1024), JsonOptions)
            ?? throw new OneNoteNotebookException("Notebook manifest is invalid.");
        var notebook = JsonSerializer.Deserialize<NotebookData>(ReadEntry(notebookEntry, 16 * 1024 * 1024), JsonOptions)
            ?? throw new OneNoteNotebookException("Notebook data is invalid.");

        if (manifest.FormatVersion != FormatVersion
            || !string.Equals(manifest.ApplicationId, ApplicationId, StringComparison.Ordinal))
            throw new OneNoteNotebookException("Notebook package version or application identifier is unsupported.");

        ValidateNotebookData(notebook);
        var attachmentContents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var expectedEntries = new HashSet<string>(StringComparer.Ordinal)
        {
            "manifest.json",
            "notebook.json"
        };

        foreach (var attachment in notebook.Sections.SelectMany(section => section.Pages)
                     .SelectMany(page => page.Attachments))
        {
            ValidateStoredAttachment(attachment);
            if (!expectedEntries.Add(attachment.EntryPath))
                throw new OneNoteNotebookException("Notebook contains duplicate attachment paths.");

            var entry = archive.GetEntry(attachment.EntryPath)
                ?? throw new OneNoteNotebookException($"Attachment payload '{attachment.EntryPath}' is missing.");
            var bytes = ReadEntry(entry, MaximumAttachmentBytes);
            var digest = Convert.ToHexString(SHA256.HashData(bytes));
            if (bytes.LongLength != attachment.Length
                || !CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(digest),
                    Encoding.ASCII.GetBytes(attachment.Sha256)))
                throw new OneNoteNotebookException($"Attachment integrity check failed for '{attachment.FileName}'.");
            attachmentContents.Add(attachment.EntryPath, bytes);
        }

        foreach (var entry in archive.Entries)
        {
            if (!expectedEntries.Contains(entry.FullName))
                throw new OneNoteNotebookException($"Notebook contains an unrecognized package part '{entry.FullName}'.");
        }

        return new LoadedPackage(manifest, notebook, attachmentContents);
    }

    private static void WritePackage(
        string path,
        ManifestData manifest,
        NotebookData notebook,
        IReadOnlyDictionary<string, byte[]> attachments)
    {
        using var stream = new FileStream(
            path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024, FileOptions.WriteThrough);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);

        WriteJsonEntry(archive, "manifest.json", manifest);
        WriteJsonEntry(archive, "notebook.json", notebook);
        foreach (var pair in attachments.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var entry = archive.CreateEntry(pair.Key, CompressionLevel.Optimal);
            using var output = entry.Open();
            output.Write(pair.Value);
        }
    }

    private static void WriteJsonEntry<T>(ZipArchive archive, string path, T value)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
        using var output = entry.Open();
        JsonSerializer.Serialize(output, value, JsonOptions);
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry, int maximumBytes)
    {
        if (entry.Length is < 0 || entry.Length > maximumBytes)
            throw new OneNoteNotebookException($"Package entry '{entry.FullName}' exceeds its size limit.");
        using var input = entry.Open();
        using var output = new MemoryStream((int)entry.Length);
        input.CopyTo(output);
        if (output.Length > maximumBytes)
            throw new OneNoteNotebookException($"Package entry '{entry.FullName}' expanded beyond its size limit.");
        return output.ToArray();
    }

    private static void ValidateZipEnvelope(string path)
    {
        try
        {
            using var archive = ZipFile.OpenRead(path);
            if (archive.Entries.Count is < 2 or > MaximumEntries)
                throw new OneNoteNotebookException("Notebook entry count is outside supported bounds.");

            long expanded = 0;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith("/", StringComparison.Ordinal)
                    || Regex.IsMatch(name, @"^[A-Za-z]:", RegexOptions.CultureInvariant)
                    || name.Split('/').Any(segment => segment is "." or ".."))
                    throw new OneNoteNotebookException("Notebook contains an unsafe package path.");
                if (!names.Add(name))
                    throw new OneNoteNotebookException("Notebook contains duplicate package entries.");

                expanded = checked(expanded + entry.Length);
                if (expanded > MaximumExpandedBytes)
                    throw new OneNoteNotebookException("Notebook package expands beyond the supported limit.");
                if (entry.Length > 0 && entry.CompressedLength == 0)
                    throw new OneNoteNotebookException("Notebook contains an invalid compressed entry.");
                if (entry.CompressedLength > 0
                    && entry.Length / (double)entry.CompressedLength > MaximumCompressionRatio)
                    throw new OneNoteNotebookException("Notebook contains an excessive compression ratio.");

                var unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
                if (unixMode == 0xA000)
                    throw new OneNoteNotebookException("Notebook contains a symbolic-link entry.");
            }
        }
        catch (OneNoteNotebookException) { throw; }
        catch (Exception exception) when (
            exception is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            throw new OneNoteNotebookException("Notebook ZIP package envelope is invalid.", exception);
        }
    }

    private static NotebookData ConvertDefinition(OneNoteNotebookDefinition definition)
    {
        var notebook = new NotebookData { Title = definition.Title };
        foreach (var section in definition.Sections)
        {
            var sectionData = new SectionData { Id = section.Id, Title = section.Title };
            foreach (var page in section.Pages)
                sectionData.Pages.Add(ConvertPage(page, new Dictionary<string, byte[]>(StringComparer.Ordinal)));
            notebook.Sections.Add(sectionData);
        }
        return notebook;
    }

    private static PageData ConvertPage(
        OneNotePageDefinition page,
        Dictionary<string, byte[]> attachmentContents)
    {
        var result = new PageData { Id = page.Id, Title = page.Title };
        foreach (var block in page.Blocks)
        {
            result.Blocks.Add(new BlockData
            {
                Id = block.Id,
                Kind = block.Kind,
                Text = block.Text,
                IsChecked = block.Kind == OneNoteBlockKind.ToDo && block.IsChecked
            });
        }

        foreach (var attachment in page.Attachments ?? [])
        {
            var entryPath = $"attachments/{attachment.Id}.bin";
            var bytes = attachment.Content.ToArray();
            result.Attachments.Add(new AttachmentData
            {
                Id = attachment.Id,
                FileName = attachment.FileName,
                MediaType = attachment.MediaType,
                EntryPath = entryPath,
                Length = bytes.LongLength,
                Sha256 = Convert.ToHexString(SHA256.HashData(bytes))
            });
            if (!attachmentContents.TryAdd(entryPath, bytes))
                throw new OneNoteNotebookException("Duplicate attachment ID across notebook pages.");
        }
        return result;
    }

    private static Dictionary<string, byte[]> CollectAttachments(
        OneNoteNotebookDefinition definition)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var section in definition.Sections)
        foreach (var page in section.Pages)
        foreach (var attachment in page.Attachments ?? [])
        {
            var path = $"attachments/{attachment.Id}.bin";
            if (!result.TryAdd(path, attachment.Content.ToArray()))
                throw new OneNoteNotebookException("Duplicate attachment ID across notebook pages.");
        }
        return result;
    }

    private static OneNoteNotebookSnapshot ToSnapshot(LoadedPackage loaded)
    {
        var sections = loaded.Notebook.Sections.Select(section =>
            new OneNoteSectionSnapshot(
                section.Id,
                section.Title,
                section.Pages.Select(page =>
                    new OneNotePageSnapshot(
                        page.Id,
                        page.Title,
                        page.Blocks.Select(block =>
                            new OneNoteBlockSnapshot(block.Id, block.Kind, block.Text, block.IsChecked)).ToArray(),
                        page.Attachments.Select(attachment =>
                            new OneNoteAttachmentSnapshot(
                                attachment.Id, attachment.FileName, attachment.MediaType,
                                attachment.Length, attachment.Sha256)).ToArray()
                    )).ToArray()
            )).ToArray();

        return new OneNoteNotebookSnapshot(
            loaded.Notebook.Title,
            loaded.Manifest.FormatVersion,
            loaded.Manifest.CreatedUtc,
            loaded.Manifest.UpdatedUtc,
            sections);
    }

    private static PageData FindPage(NotebookData notebook, string sectionId, string pageId)
    {
        var section = notebook.Sections.SingleOrDefault(
            item => string.Equals(item.Id, sectionId, StringComparison.Ordinal))
            ?? throw new OneNoteNotebookException($"Section '{sectionId}' does not exist.");
        return section.Pages.SingleOrDefault(
            item => string.Equals(item.Id, pageId, StringComparison.Ordinal))
            ?? throw new OneNoteNotebookException($"Page '{pageId}' does not exist.");
    }

    private static void ValidateDefinition(OneNoteNotebookDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ValidateTitle(definition.Title, "notebook");
        ArgumentNullException.ThrowIfNull(definition.Sections);
        if (definition.Sections.Count is < 1 or > MaximumSections)
            throw new OneNoteNotebookException($"A notebook must contain between 1 and {MaximumSections} sections.");

        var sectionIds = new HashSet<string>(StringComparer.Ordinal);
        var pageIds = new HashSet<string>(StringComparer.Ordinal);
        var attachmentIds = new HashSet<string>(StringComparer.Ordinal);
        var totalPages = 0;
        long totalAttachmentBytes = 0;
        foreach (var section in definition.Sections)
        {
            ArgumentNullException.ThrowIfNull(section);
            ValidateId(section.Id, "section");
            ValidateTitle(section.Title, "section");
            if (!sectionIds.Add(section.Id))
                throw new OneNoteNotebookException($"Duplicate section ID '{section.Id}'.");
            ArgumentNullException.ThrowIfNull(section.Pages);
            foreach (var page in section.Pages)
            {
                ValidatePage(page);
                if (!pageIds.Add(page.Id))
                    throw new OneNoteNotebookException($"Duplicate page ID '{page.Id}'.");
                totalPages++;
                foreach (var attachment in page.Attachments ?? [])
                {
                    if (!attachmentIds.Add(attachment.Id))
                        throw new OneNoteNotebookException($"Attachment ID '{attachment.Id}' must be unique across the notebook.");
                    totalAttachmentBytes = checked(totalAttachmentBytes + attachment.Content.LongLength);
                    if (totalAttachmentBytes > MaximumTotalAttachmentBytes)
                        throw new OneNoteNotebookException("Notebook attachments exceed the aggregate size limit.");
                }
            }
        }

        if (totalPages is < 1 or > MaximumPages)
            throw new OneNoteNotebookException($"A notebook must contain between 1 and {MaximumPages} pages.");
    }

    private static void ValidatePage(OneNotePageDefinition page)
    {
        ArgumentNullException.ThrowIfNull(page);
        ValidateId(page.Id, "page");
        ValidateTitle(page.Title, "page");
        ArgumentNullException.ThrowIfNull(page.Blocks);
        if (page.Blocks.Count > MaximumBlocksPerPage)
            throw new OneNoteNotebookException($"A page may contain at most {MaximumBlocksPerPage} blocks.");

        var blockIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in page.Blocks)
        {
            ArgumentNullException.ThrowIfNull(block);
            ValidateId(block.Id, "block");
            if (!blockIds.Add(block.Id))
                throw new OneNoteNotebookException($"Duplicate block ID '{block.Id}' in page '{page.Id}'.");
            if (!Enum.IsDefined(block.Kind))
                throw new OneNoteNotebookException("Block kind is unsupported.");
            if (!IsValidBlockText(block.Text))
                throw new OneNoteNotebookException("Block text is missing, contains unsupported control characters or exceeds its limit.");
            if (block.Kind != OneNoteBlockKind.ToDo && block.IsChecked)
                throw new OneNoteNotebookException("Only ToDo blocks may be checked.");
        }

        if (page.Attachments is null)
            return;
        if (page.Attachments.Count > MaximumAttachmentsPerPage)
            throw new OneNoteNotebookException($"A page may contain at most {MaximumAttachmentsPerPage} attachments.");

        var attachmentIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attachment in page.Attachments)
        {
            ArgumentNullException.ThrowIfNull(attachment);
            ValidateId(attachment.Id, "attachment");
            if (!attachmentIds.Add(attachment.Id))
                throw new OneNoteNotebookException($"Duplicate attachment ID '{attachment.Id}' in page '{page.Id}'.");
            if (string.IsNullOrWhiteSpace(attachment.FileName)
                || attachment.FileName.Length > 255
                || Path.GetFileName(attachment.FileName) != attachment.FileName
                || attachment.FileName.Contains("..", StringComparison.Ordinal)
                || attachment.FileName.Any(char.IsControl))
                throw new OneNoteNotebookException("Attachment filename is invalid or unsafe.");
            if (!IsValidMediaType(attachment.MediaType))
                throw new OneNoteNotebookException("Attachment media type is invalid.");
            if (attachment.Content is null || attachment.Content.Length > MaximumAttachmentBytes)
                throw new OneNoteNotebookException("Attachment is missing or exceeds its size limit.");
        }
    }

    private static void ValidateNotebookData(NotebookData notebook)
    {
        ArgumentNullException.ThrowIfNull(notebook.Sections);
        ValidateTitle(notebook.Title, "notebook");
        if (notebook.Sections.Count is < 1 or > MaximumSections)
            throw new OneNoteNotebookException("Notebook section count is outside the supported range.");
        var sectionIds = new HashSet<string>(StringComparer.Ordinal);
        var pageIds = new HashSet<string>(StringComparer.Ordinal);
        var blockIds = new HashSet<string>(StringComparer.Ordinal);
        var attachmentIds = new HashSet<string>(StringComparer.Ordinal);
        var pageCount = 0;
        long totalAttachmentBytes = 0;

        foreach (var section in notebook.Sections)
        {
            if (section is null)
                throw new OneNoteNotebookException("Notebook contains a null section.");
            ValidateId(section.Id, "section");
            ValidateTitle(section.Title, "section");
            if (!sectionIds.Add(section.Id) || section.Pages is null)
                throw new OneNoteNotebookException("Notebook contains duplicate section IDs or missing page collections.");
            foreach (var page in section.Pages)
            {
                if (page is null)
                    throw new OneNoteNotebookException("Notebook contains a null page.");
                ValidateId(page.Id, "page");
                ValidateTitle(page.Title, "page");
                if (!pageIds.Add(page.Id) || page.Blocks is null || page.Attachments is null)
                    throw new OneNoteNotebookException("Notebook contains duplicate page IDs or incomplete page data.");
                pageCount++;
                if (page.Blocks.Count > MaximumBlocksPerPage || page.Attachments.Count > MaximumAttachmentsPerPage)
                    throw new OneNoteNotebookException("A page exceeds its block/attachment count limit.");
                foreach (var block in page.Blocks)
                {
                    if (block is null)
                        throw new OneNoteNotebookException("Notebook contains a null content block.");
                    ValidateId(block.Id, "block");
                    if (!blockIds.Add(section.Id + "/" + page.Id + "/" + block.Id))
                        throw new OneNoteNotebookException("Notebook contains duplicate block IDs within a page.");
                    if (!Enum.IsDefined(block.Kind) || !IsValidBlockText(block.Text)
                        || (block.Kind != OneNoteBlockKind.ToDo && block.IsChecked))
                        throw new OneNoteNotebookException("Notebook contains an invalid content block.");
                }
                foreach (var attachment in page.Attachments)
                {
                    if (attachment is null)
                        throw new OneNoteNotebookException("Notebook contains a null attachment descriptor.");
                    ValidateStoredAttachment(attachment);
                    if (!attachmentIds.Add(attachment.Id))
                        throw new OneNoteNotebookException("Notebook contains duplicate attachment IDs.");
                    totalAttachmentBytes = checked(totalAttachmentBytes + attachment.Length);
                    if (totalAttachmentBytes > MaximumTotalAttachmentBytes)
                        throw new OneNoteNotebookException("Notebook attachments exceed the aggregate size limit.");
                }
            }
        }

        if (pageCount is < 1 or > MaximumPages)
            throw new OneNoteNotebookException("Notebook page count is outside the supported range.");
    }

    private static void ValidateStoredAttachment(AttachmentData attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        ValidateId(attachment.Id, "attachment");
        if (string.IsNullOrWhiteSpace(attachment.FileName)
            || attachment.FileName.Length > 255
            || Path.GetFileName(attachment.FileName) != attachment.FileName
            || attachment.FileName.Contains("..", StringComparison.Ordinal)
            || attachment.FileName.Any(char.IsControl))
            throw new OneNoteNotebookException("Stored attachment filename is invalid.");
        if (!IsValidMediaType(attachment.MediaType)
            || attachment.Length is < 0 or > MaximumAttachmentBytes
            || string.IsNullOrWhiteSpace(attachment.Sha256)
            || !Regex.IsMatch(attachment.Sha256, "^[A-F0-9]{64}$", RegexOptions.CultureInvariant))
            throw new OneNoteNotebookException("Stored attachment metadata is invalid.");
        if (!string.Equals(
            attachment.EntryPath,
            $"attachments/{attachment.Id}.bin",
            StringComparison.Ordinal))
            throw new OneNoteNotebookException("Stored attachment path does not match its identifier.");
    }

    private static bool IsValidBlockText(string? value) =>
        value is not null
        && value.Length <= MaximumTextCharacters
        && !value.Any(character => char.IsControl(character) && character is not '\r' and not '\n' and not '\t');

    private static bool IsValidMediaType(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 127
        && Regex.IsMatch(
            value,
            @"^[A-Za-z0-9!#$&^_.+-]+/[A-Za-z0-9!#$&^_.+-]+$",
            RegexOptions.CultureInvariant);

    private static void ValidateTitle(string? value, string kind)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > MaximumTitleCharacters
            || value.Any(char.IsControl))
            throw new OneNoteNotebookException($"{kind} title must be non-empty, bounded and free of control characters.");
    }

    private static void ValidateId(string? value, string kind)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > MaximumIdCharacters
            || !Regex.IsMatch(value, "^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant))
            throw new OneNoteNotebookException($"{kind} ID is invalid.");
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false,
            MaxDepth = 64
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private static string NormalizeDestination(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".posnote", StringComparison.OrdinalIgnoreCase))
            throw new OneNoteNotebookException("Destination must use the native .posnote extension; Microsoft OneNote .one/.onepkg is not supported.");
        try { return Path.GetFullPath(path); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new OneNoteNotebookException("Notebook destination path is invalid.", exception);
        }
    }

    private static string NormalizeExisting(string path)
    {
        var fullPath = NormalizeDestination(path);
        if (!File.Exists(fullPath))
            throw new OneNoteNotebookException("Notebook file does not exist.");
        var info = new FileInfo(fullPath);
        if (info.Length is <= 0 || info.Length > MaximumPackageBytes)
            throw new OneNoteNotebookException($"Notebook file must be between 1 byte and {MaximumPackageBytes} bytes.");
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new OneNoteNotebookException("Symbolic-link or reparse-point notebook files are not supported.");
        return fullPath;
    }

    private static string CreateTemporaryPath(string target) =>
        Path.Combine(
            Path.GetDirectoryName(target)!,
            "." + Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N") + ".tmp.posnote");

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class ManifestData
    {
        public int FormatVersion { get; set; }
        public string ApplicationId { get; set; } = string.Empty;
        public DateTimeOffset CreatedUtc { get; set; }
        public DateTimeOffset UpdatedUtc { get; set; }
    }

    private sealed class NotebookData
    {
        public string Title { get; set; } = string.Empty;
        public List<SectionData> Sections { get; set; } = [];
    }

    private sealed class SectionData
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public List<PageData> Pages { get; set; } = [];
    }

    private sealed class PageData
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public List<BlockData> Blocks { get; set; } = [];
        public List<AttachmentData> Attachments { get; set; } = [];
    }

    private sealed class BlockData
    {
        public string Id { get; set; } = string.Empty;
        public OneNoteBlockKind Kind { get; set; }
        public string Text { get; set; } = string.Empty;
        public bool IsChecked { get; set; }
    }

    private sealed class AttachmentData
    {
        public string Id { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string MediaType { get; set; } = string.Empty;
        public string EntryPath { get; set; } = string.Empty;
        public long Length { get; set; }
        public string Sha256 { get; set; } = string.Empty;
    }

    private sealed record LoadedPackage(
        ManifestData Manifest,
        NotebookData Notebook,
        Dictionary<string, byte[]> Attachments);
}
