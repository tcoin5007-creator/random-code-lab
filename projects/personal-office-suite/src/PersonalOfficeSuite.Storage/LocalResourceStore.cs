using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PersonalOfficeSuite.Storage;

public sealed record LocalResourceStoreOptions(
    long MaximumBlobBytes = 64L * 1024 * 1024,
    int MaximumVersionsPerResource = 10_000,
    int MaximumMetadataBytes = 4 * 1024 * 1024,
    int LockTimeoutMilliseconds = 10_000);

public sealed record StoredResourceVersion(
    int Version,
    string BlobSha256,
    long ByteLength,
    string FileName,
    string ContentType,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? IdempotencyKey);

public sealed record StoredResourceMetadata(
    string WorkspaceId,
    string ResourceId,
    string ResourceType,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ModifiedAtUtc,
    int CurrentVersion,
    IReadOnlyList<StoredResourceVersion> Versions);

public sealed record StoredResourceSnapshot(
    StoredResourceMetadata Metadata,
    StoredResourceVersion Version,
    byte[] Content);

/// <summary>
/// Local-first immutable blob storage with per-resource version manifests.
/// The store does not parse or rewrite document contents. Writes are serialized per
/// resource, guarded by optimistic version checks, and promoted atomically.
/// </summary>
public sealed class LocalResourceStore
{
    private const string MetadataFileName = "resource.json";
    private const int MaximumFileNameLength = 255;
    private const int MaximumContentTypeLength = 127;

    private static readonly Regex IdentifierRegex = new(
        "^[a-z0-9][a-z0-9._-]{0,63}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex IdempotencyRegex = new(
        "^[A-Za-z0-9][A-Za-z0-9._:-]{0,127}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly string rootPath;
    private readonly string blobRoot;
    private readonly string stagingRoot;
    private readonly LocalResourceStoreOptions options;

    public LocalResourceStore(string rootPath, LocalResourceStoreOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("A storage root is required.", nameof(rootPath));
        }

        this.options = options ?? new LocalResourceStoreOptions();
        ValidateOptions(this.options);

        this.rootPath = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(this.rootPath);
        EnsureNoReparsePointInPath(this.rootPath);

        blobRoot = Path.Combine(this.rootPath, "blobs", "sha256");
        stagingRoot = Path.Combine(this.rootPath, ".staging");
        Directory.CreateDirectory(blobRoot);
        Directory.CreateDirectory(stagingRoot);
        EnsureNoReparsePointInPath(blobRoot);
        EnsureNoReparsePointInPath(stagingRoot);
    }

    public async Task<StoredResourceVersion> PutVersionAsync(
        string workspaceId,
        string resourceId,
        string resourceType,
        Stream content,
        string fileName,
        string contentType,
        string actorId,
        int? expectedVersion,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ValidateIdentifier(workspaceId, nameof(workspaceId));
        ValidateIdentifier(resourceId, nameof(resourceId));
        ValidateIdentifier(resourceType, nameof(resourceType));
        ValidateIdentifier(actorId, nameof(actorId));
        ValidateFileName(fileName);
        ValidateContentType(contentType);

        if (expectedVersion is < 0)
        {
            throw new ResourceStoreException("Expected version cannot be negative.");
        }

        if (idempotencyKey is not null && !IdempotencyRegex.IsMatch(idempotencyKey))
        {
            throw new ResourceStoreException("Idempotency key must be 1–128 safe ASCII characters.");
        }

        var staged = await StageContentAsync(content, cancellationToken).ConfigureAwait(false);
        try
        {
            var resourceDirectory = GetResourceDirectory(workspaceId, resourceId);
            Directory.CreateDirectory(resourceDirectory);
            EnsureNoReparsePointInPath(resourceDirectory);

            var lockPath = Path.Combine(resourceDirectory, ".resource.lock");
            await using var resourceLock = await AcquireExclusiveLockAsync(lockPath, cancellationToken)
                .ConfigureAwait(false);

            var metadataPath = Path.Combine(resourceDirectory, MetadataFileName);
            StoredResourceMetadata? metadata = null;
            if (File.Exists(metadataPath))
            {
                EnsureNoReparsePointInPath(metadataPath);
                metadata = await ReadMetadataAsync(metadataPath, workspaceId, resourceId, cancellationToken)
                    .ConfigureAwait(false);
                if (!string.Equals(metadata.ResourceType, resourceType, StringComparison.Ordinal))
                {
                    throw new ResourceStoreException("Resource type is immutable after the first version.");
                }
            }

            if (metadata is null)
            {
                if (expectedVersion is not null and not 0)
                {
                    throw new ResourceVersionConflictException(expectedVersion.Value, 0);
                }
            }
            else
            {
                if (idempotencyKey is not null)
                {
                    var prior = metadata.Versions.SingleOrDefault(version =>
                        string.Equals(version.IdempotencyKey, idempotencyKey, StringComparison.Ordinal));
                    if (prior is not null)
                    {
                        if (prior.BlobSha256 != staged.Sha256
                            || prior.ByteLength != staged.ByteLength
                            || prior.FileName != fileName
                            || prior.ContentType != contentType
                            || prior.CreatedBy != actorId)
                        {
                            throw new IdempotencyConflictException(
                                "The idempotency key was already used for a different resource operation.");
                        }

                        return prior;
                    }
                }

                if (expectedVersion is null)
                {
                    throw new ResourceVersionConflictException(-1, metadata.CurrentVersion);
                }

                if (expectedVersion.Value != metadata.CurrentVersion)
                {
                    throw new ResourceVersionConflictException(expectedVersion.Value, metadata.CurrentVersion);
                }
            }

            var currentVersion = metadata?.CurrentVersion ?? 0;
            if (currentVersion >= options.MaximumVersionsPerResource)
            {
                throw new ResourceStoreException("The resource reached its configured version-history limit.");
            }

            var blobPath = GetBlobPath(staged.Sha256);
            await PromoteBlobAsync(staged.Path, blobPath, staged.Sha256, staged.ByteLength, cancellationToken)
                .ConfigureAwait(false);

            var now = DateTimeOffset.UtcNow;
            if (metadata is not null && now < metadata.ModifiedAtUtc)
            {
                // Keep version timestamps monotonic if the host clock moves backwards.
                now = metadata.ModifiedAtUtc;
            }

            var version = new StoredResourceVersion(
                currentVersion + 1,
                staged.Sha256,
                staged.ByteLength,
                fileName,
                contentType,
                actorId,
                now,
                idempotencyKey);

            var versions = metadata?.Versions.ToList() ?? new List<StoredResourceVersion>();
            versions.Add(version);
            var updated = new StoredResourceMetadata(
                workspaceId,
                resourceId,
                resourceType,
                metadata?.CreatedAtUtc ?? now,
                now,
                version.Version,
                versions);

            await WriteMetadataAtomicallyAsync(metadataPath, updated, cancellationToken)
                .ConfigureAwait(false);

            return version;
        }
        finally
        {
            TryDeleteFile(staged.Path);
        }
    }

    public async Task<StoredResourceMetadata> GetMetadataAsync(
        string workspaceId,
        string resourceId,
        CancellationToken cancellationToken = default)
    {
        ValidateIdentifier(workspaceId, nameof(workspaceId));
        ValidateIdentifier(resourceId, nameof(resourceId));

        var metadataPath = Path.Combine(GetResourceDirectory(workspaceId, resourceId), MetadataFileName);
        if (!File.Exists(metadataPath))
        {
            throw new ResourceNotFoundException(workspaceId, resourceId);
        }

        EnsureNoReparsePointInPath(metadataPath);
        return await ReadMetadataAsync(metadataPath, workspaceId, resourceId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StoredResourceVersion>> GetVersionsAsync(
        string workspaceId,
        string resourceId,
        CancellationToken cancellationToken = default)
    {
        ValidateIdentifier(workspaceId, nameof(workspaceId));
        ValidateIdentifier(resourceId, nameof(resourceId));

        var metadataPath = Path.Combine(GetResourceDirectory(workspaceId, resourceId), MetadataFileName);
        if (!File.Exists(metadataPath))
        {
            throw new ResourceNotFoundException(workspaceId, resourceId);
        }

        EnsureNoReparsePointInPath(metadataPath);
        var metadata = await ReadMetadataAsync(metadataPath, workspaceId, resourceId, cancellationToken)
            .ConfigureAwait(false);
        return metadata.Versions.ToArray();
    }

    public async Task<StoredResourceSnapshot> ReadVersionAsync(
        string workspaceId,
        string resourceId,
        int? version = null,
        CancellationToken cancellationToken = default)
    {
        ValidateIdentifier(workspaceId, nameof(workspaceId));
        ValidateIdentifier(resourceId, nameof(resourceId));

        var metadataPath = Path.Combine(GetResourceDirectory(workspaceId, resourceId), MetadataFileName);
        if (!File.Exists(metadataPath))
        {
            throw new ResourceNotFoundException(workspaceId, resourceId);
        }

        EnsureNoReparsePointInPath(metadataPath);
        var metadata = await ReadMetadataAsync(metadataPath, workspaceId, resourceId, cancellationToken)
            .ConfigureAwait(false);
        var selectedVersion = version ?? metadata.CurrentVersion;
        var descriptor = metadata.Versions.SingleOrDefault(item => item.Version == selectedVersion)
            ?? throw new ResourceVersionNotFoundException(workspaceId, resourceId, selectedVersion);

        var blobPath = GetBlobPath(descriptor.BlobSha256);
        if (!File.Exists(blobPath))
        {
            throw new ResourceIntegrityException("The content-addressed blob referenced by the resource manifest is missing.");
        }

        EnsureNoReparsePointInPath(blobPath);
        var info = new FileInfo(blobPath);
        if (info.Length != descriptor.ByteLength || info.Length > options.MaximumBlobBytes)
        {
            throw new ResourceIntegrityException("Stored blob length does not match the immutable resource version descriptor.");
        }

        var bytes = await File.ReadAllBytesAsync(blobPath, cancellationToken).ConfigureAwait(false);
        var actualHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(actualHash, descriptor.BlobSha256, StringComparison.Ordinal))
        {
            throw new ResourceIntegrityException("Stored blob failed SHA-256 integrity verification.");
        }

        return new StoredResourceSnapshot(metadata, descriptor, bytes);
    }

    private async Task<(string Path, string Sha256, long ByteLength)> StageContentAsync(
        Stream content,
        CancellationToken cancellationToken)
    {
        EnsureNoReparsePointInPath(stagingRoot);
        var path = Path.Combine(stagingRoot, Guid.NewGuid().ToString("N") + ".staging");
        try
        {
            await using var output = new FileStream(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.WriteThrough);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[64 * 1024];
            long total = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = await content.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                total = checked(total + read);
                if (total > options.MaximumBlobBytes)
                {
                    throw new ResourceSizeLimitException(options.MaximumBlobBytes);
                }

                hash.AppendData(buffer.AsSpan(0, read));
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            output.Flush(flushToDisk: true);
            var digest = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            return (path, digest, total);
        }
        catch
        {
            TryDeleteFile(path);
            throw;
        }
    }

    private async Task PromoteBlobAsync(
        string stagedPath,
        string blobPath,
        string expectedHash,
        long expectedLength,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(blobPath)!;
        Directory.CreateDirectory(directory);
        EnsureNoReparsePointInPath(directory);

        if (File.Exists(blobPath))
        {
            await VerifyBlobFileAsync(blobPath, expectedHash, expectedLength, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        try
        {
            File.Move(stagedPath, blobPath, overwrite: false);
        }
        catch (IOException) when (File.Exists(blobPath))
        {
            // Another writer may have promoted the same content-addressed blob.
        }

        await VerifyBlobFileAsync(blobPath, expectedHash, expectedLength, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task VerifyBlobFileAsync(
        string blobPath,
        string expectedHash,
        long expectedLength,
        CancellationToken cancellationToken)
    {
        EnsureNoReparsePointInPath(blobPath);
        var info = new FileInfo(blobPath);
        if (!info.Exists || info.Length != expectedLength)
        {
            throw new ResourceIntegrityException("Existing content-addressed blob has an unexpected length.");
        }

        await using var stream = new FileStream(
            blobPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false))
            .ToLowerInvariant();
        if (!string.Equals(hash, expectedHash, StringComparison.Ordinal))
        {
            throw new ResourceIntegrityException("Existing content-addressed blob does not match its SHA-256 address.");
        }
    }

    private async Task<StoredResourceMetadata> ReadMetadataAsync(
        string metadataPath,
        string workspaceId,
        string resourceId,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                metadataPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read | FileShare.Delete,
                16 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            if (stream.Length is <= 0 || stream.Length > options.MaximumMetadataBytes)
            {
                throw new ResourceIntegrityException("Resource metadata is empty or exceeds its configured size limit.");
            }

            var metadata = await JsonSerializer.DeserializeAsync<StoredResourceMetadata>(
                stream, JsonOptions, cancellationToken).ConfigureAwait(false)
                ?? throw new ResourceIntegrityException("Resource metadata contains no document.");

            ValidateMetadata(metadata, workspaceId, resourceId);
            return metadata;
        }
        catch (ResourceStoreException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or JsonException
            or NotSupportedException
            or ArgumentException)
        {
            throw new ResourceIntegrityException("Resource metadata could not be safely read.", exception);
        }
    }

    private void ValidateMetadata(
        StoredResourceMetadata metadata,
        string workspaceId,
        string resourceId)
    {
        if (metadata is null
            || !string.Equals(metadata.WorkspaceId, workspaceId, StringComparison.Ordinal)
            || !string.Equals(metadata.ResourceId, resourceId, StringComparison.Ordinal)
            || metadata.ResourceType is null
            || !IdentifierRegex.IsMatch(metadata.ResourceType)
            || metadata.Versions is null
            || metadata.Versions.Count is < 1
                || metadata.Versions.Count > options.MaximumVersionsPerResource
            || metadata.CurrentVersion != metadata.Versions.Count
            || metadata.CreatedAtUtc == default
            || metadata.ModifiedAtUtc < metadata.CreatedAtUtc)
        {
            throw new ResourceIntegrityException("Resource metadata identity or version sequence is invalid.");
        }

        var idempotencyKeys = new HashSet<string>(StringComparer.Ordinal);
        DateTimeOffset previousCreatedAt = DateTimeOffset.MinValue;
        for (var index = 0; index < metadata.Versions.Count; index++)
        {
            var item = metadata.Versions[index];
            if (item is null
                || item.Version != index + 1
                || item.ByteLength < 0
                || item.ByteLength > options.MaximumBlobBytes
                || !IsSha256(item.BlobSha256)
                || !IsValidFileName(item.FileName)
                || !IsValidContentType(item.ContentType)
                || item.CreatedBy is null
                || !IdentifierRegex.IsMatch(item.CreatedBy)
                || item.CreatedAtUtc == default
                || item.CreatedAtUtc < previousCreatedAt
                || (item.IdempotencyKey is not null
                    && (!IdempotencyRegex.IsMatch(item.IdempotencyKey)
                        || !idempotencyKeys.Add(item.IdempotencyKey))))
            {
                throw new ResourceIntegrityException("Resource version metadata failed its integrity checks.");
            }

            previousCreatedAt = item.CreatedAtUtc;
        }

        if (metadata.CreatedAtUtc != metadata.Versions[0].CreatedAtUtc
            || metadata.ModifiedAtUtc != metadata.Versions[^1].CreatedAtUtc)
        {
            throw new ResourceIntegrityException("Resource metadata timestamps do not match its version history.");
        }
    }

    private async Task WriteMetadataAtomicallyAsync(
        string metadataPath,
        StoredResourceMetadata metadata,
        CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(metadata, JsonOptions);
        if (bytes.Length > options.MaximumMetadataBytes)
        {
            throw new ResourceStoreException("Resource version manifest exceeded its configured size limit.");
        }

        var temporaryPath = metadataPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                16 * 1024,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, metadataPath, overwrite: true);
        }
        finally
        {
            TryDeleteFile(temporaryPath);
        }
    }

    private async Task<FileStream> AcquireExclusiveLockAsync(
        string lockPath,
        CancellationToken cancellationToken)
    {
        var started = Environment.TickCount64;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                EnsureNoReparsePointInPath(lockPath);
                var handle = new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.WriteThrough);
                try
                {
                    EnsureNoReparsePointInPath(lockPath);
                    return handle;
                }
                catch
                {
                    await handle.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }
            catch (IOException)
            {
                if (Environment.TickCount64 - started >= options.LockTimeoutMilliseconds)
                {
                    throw new ResourceStoreException("Timed out waiting for the resource version lock.");
                }

                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private string GetResourceDirectory(string workspaceId, string resourceId) =>
        Path.Combine(rootPath, "workspaces", workspaceId, "resources", resourceId);

    private string GetBlobPath(string sha256) =>
        Path.Combine(blobRoot, sha256[..2], sha256);

    private static void ValidateIdentifier(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) || !IdentifierRegex.IsMatch(value))
        {
            throw new ResourceStoreException(
                $"{parameterName} must be 1–64 lowercase ASCII letters, digits, dot, underscore or hyphen, starting with a letter or digit.");
        }
    }

    private static void ValidateFileName(string fileName)
    {
        if (!IsValidFileName(fileName))
        {
            throw new ResourceStoreException("File name must be a plain file name without path separators or control characters.");
        }
    }

    private static bool IsValidFileName(string? fileName) =>
        !string.IsNullOrWhiteSpace(fileName)
        && fileName.Length <= MaximumFileNameLength
        && fileName is not "." and not ".."
        && fileName.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0
        && !fileName.Any(char.IsControl)
        && !fileName.EndsWith(' ')
        && !fileName.EndsWith('.');

    private static void ValidateContentType(string contentType)
    {
        if (!IsValidContentType(contentType))
        {
            throw new ResourceStoreException("Content type must be a valid bounded type/subtype media type.");
        }
    }

    private static bool IsValidContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > MaximumContentTypeLength)
        {
            return false;
        }

        var separator = contentType.IndexOf('/');
        return separator > 0
            && separator < contentType.Length - 1
            && separator == contentType.LastIndexOf('/')
            && contentType.All(character =>
                char.IsAsciiLetterOrDigit(character)
                || character is '/' or '!' or '#' or '$' or '&' or '^' or '_' or '.' or '+' or '-');
    }

    private static bool IsSha256(string? value) =>
        value is { Length: 64 }
        && value.All(character =>
            character is >= '0' and <= '9'
            or >= 'a' and <= 'f');

    private static void ValidateOptions(LocalResourceStoreOptions value)
    {
        if (value.MaximumBlobBytes is < 1 or > 1024L * 1024 * 1024
            || value.MaximumVersionsPerResource is < 1 or > 10_000
            || value.MaximumMetadataBytes is < 1024 or > 16 * 1024 * 1024
            || value.LockTimeoutMilliseconds is < 100 or > 120_000)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Local resource store limits are outside supported bounds.");
        }
    }

    private static void EnsureNoReparsePointInPath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath)
            ?? throw new ResourceStoreException("Storage path has no filesystem root.");
        var relative = Path.GetRelativePath(root, fullPath);
        var current = root;

        if (IsReparsePoint(current))
        {
            throw new ResourceStoreException("Storage path must not traverse a symbolic link or reparse point.");
        }

        foreach (var segment in relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (IsReparsePoint(current))
            {
                throw new ResourceStoreException("Storage path must not traverse a symbolic link or reparse point.");
            }
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public class ResourceStoreException : Exception
{
    public ResourceStoreException(string message) : base(message) { }
    public ResourceStoreException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class ResourceVersionConflictException : ResourceStoreException
{
    public ResourceVersionConflictException(int expectedVersion, int actualVersion)
        : base($"Resource version conflict: expected {expectedVersion}, current version is {actualVersion}.")
    {
        ExpectedVersion = expectedVersion;
        ActualVersion = actualVersion;
    }

    public int ExpectedVersion { get; }
    public int ActualVersion { get; }
}

public sealed class IdempotencyConflictException : ResourceStoreException
{
    public IdempotencyConflictException(string message) : base(message) { }
}

public sealed class ResourceNotFoundException : ResourceStoreException
{
    public ResourceNotFoundException(string workspaceId, string resourceId)
        : base($"Resource '{resourceId}' was not found in workspace '{workspaceId}'.") { }
}

public sealed class ResourceVersionNotFoundException : ResourceStoreException
{
    public ResourceVersionNotFoundException(string workspaceId, string resourceId, int version)
        : base($"Resource '{resourceId}' version {version} was not found in workspace '{workspaceId}'.") { }
}

public sealed class ResourceIntegrityException : ResourceStoreException
{
    public ResourceIntegrityException(string message) : base(message) { }
    public ResourceIntegrityException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class ResourceSizeLimitException : ResourceStoreException
{
    public ResourceSizeLimitException(long maximumBytes)
        : base($"Resource content exceeds the configured {maximumBytes}-byte limit.")
    {
        MaximumBytes = maximumBytes;
    }

    public long MaximumBytes { get; }
}
