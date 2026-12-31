using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PersonalOfficeSuite.Plugins;

public static class PluginPackageLimits
{
    public const long MaximumPackageBytes = 64L * 1024 * 1024;
    public const long MaximumExpandedBytes = 256L * 1024 * 1024;
    public const long MaximumEntryBytes = 64L * 1024 * 1024;
    public const int MaximumEntries = 2048;
    public const int MaximumManifestBytes = 128 * 1024;
    public const int MaximumSignatureBytes = 16 * 1024;
    public const double MaximumCompressionRatio = 200d;
    public const string SignatureAlgorithm = "RSA-PSS-SHA256";
}

/// <summary>
/// Canonical package digest independent of ZIP compression settings and timestamps.
/// Entries are sorted by normalized package path. The detached signature metadata is
/// excluded from the digest to avoid a recursive signature definition.
/// </summary>
public static class PluginPackageDigest
{
    public static async Task<byte[]> ComputeAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(packagePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
            throw new PluginPackageException("Plugin package file does not exist.");
        if (info.Length <= 0 || info.Length > PluginPackageLimits.MaximumPackageBytes)
            throw new PluginPackageException("Plugin package exceeds the 64 MiB compressed input limit.");

        try
        {
            using var archive = ZipFile.OpenRead(fullPath);
            var entries = ValidateArchive(archive);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            foreach (var entry in entries
                .Where(item => !string.Equals(item.FullName, "signature.json", StringComparison.Ordinal))
                .OrderBy(item => item.FullName, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var nameBytes = Encoding.UTF8.GetBytes(entry.FullName);
                var nameLength = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(nameLength, nameBytes.Length);
                hash.AppendData(nameLength);
                hash.AppendData(nameBytes);

                var sizeBuffer = new byte[8];
                BinaryPrimitives.WriteInt64BigEndian(sizeBuffer, entry.Length);
                hash.AppendData(sizeBuffer);

                using var stream = entry.Open();
                var buffer = new byte[64 * 1024];
                long bytesRead = 0;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                    if (read == 0) break;
                    bytesRead = checked(bytesRead + read);
                    if (bytesRead > PluginPackageLimits.MaximumEntryBytes)
                        throw new PluginPackageException("Plugin package entry exceeds its 64 MiB limit.");
                    hash.AppendData(buffer.AsSpan(0, read));
                }

                if (bytesRead != entry.Length)
                    throw new PluginPackageException("Plugin ZIP entry length did not match its declared size.");
            }

            return hash.GetHashAndReset();
        }
        catch (PluginPackageException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or OverflowException)
        {
            throw new PluginPackageException("Plugin package could not be inspected safely.", exception);
        }
    }

    internal static IReadOnlyList<ZipArchiveEntry> ValidateArchive(ZipArchive archive)
    {
        if (archive.Entries.Count is < 2 or > PluginPackageLimits.MaximumEntries)
            throw new PluginPackageException("Plugin archive must contain between 2 and 2,048 entries.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expandedBytes = 0;

        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            var isDirectory = name.EndsWith("/", StringComparison.Ordinal);
            PluginValidation.ValidatePackagePath(name, allowManifestFiles: true, allowDirectory: isDirectory);

            // The v1 format has exactly two root metadata files. All other entries,
            // including directory records, must remain inside payload/. This prevents
            // signed-but-unexpected root files from silently becoming installable state.
            var isRootMetadata = string.Equals(name, "manifest.json", StringComparison.Ordinal)
                || string.Equals(name, "signature.json", StringComparison.Ordinal);
            if (isDirectory
                ? !name.StartsWith("payload/", StringComparison.Ordinal)
                : !isRootMetadata && !name.StartsWith("payload/", StringComparison.Ordinal))
                throw new PluginPackageException("Plugin archive may contain only root manifest/signature metadata and payload/ content.");

            if (!names.Add(name))
                throw new PluginPackageException("Plugin archive contains duplicate paths (case-insensitive).");

            var unixFileType = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixFileType == 0xA000)
                throw new PluginPackageException("Symbolic links are not permitted inside plugin packages.");

            if (entry.Length < 0 || entry.Length > PluginPackageLimits.MaximumEntryBytes)
                throw new PluginPackageException("Plugin archive entry is negative or exceeds 64 MiB.");

            if (isDirectory && entry.Length != 0)
                throw new PluginPackageException("Plugin directory entries must not contain payload bytes.");

            expandedBytes = checked(expandedBytes + entry.Length);
            if (expandedBytes > PluginPackageLimits.MaximumExpandedBytes)
                throw new PluginPackageException("Plugin archive exceeds the 256 MiB expanded-size limit.");

            if (entry.Length > 4096
                && (entry.CompressedLength <= 0
                    || (double)entry.Length / entry.CompressedLength > PluginPackageLimits.MaximumCompressionRatio))
                throw new PluginPackageException("Plugin archive contains an excessive compression ratio.");
        }

        if (!archive.Entries.Any(entry => string.Equals(entry.FullName, "manifest.json", StringComparison.Ordinal))
            || !archive.Entries.Any(entry => string.Equals(entry.FullName, "signature.json", StringComparison.Ordinal)))
            throw new PluginPackageException("Plugin package requires root manifest.json and signature.json entries.");

        return archive.Entries.ToArray();
    }
}

public sealed class PluginPackageVerifier
{
    private readonly IPluginTrustStore trustStore;
    private readonly string hostApiVersion;

    public PluginPackageVerifier(IPluginTrustStore trustStore, string hostApiVersion)
    {
        this.trustStore = trustStore ?? throw new ArgumentNullException(nameof(trustStore));
        if (!PluginValidation.IsVersion(hostApiVersion))
            throw new ArgumentException("Host API version must use semantic major.minor.patch format.", nameof(hostApiVersion));
        this.hostApiVersion = hostApiVersion;
    }

    public async Task<PluginPackageInspection> InspectAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(packagePath);
        var packageInfo = new FileInfo(fullPath);
        if (!packageInfo.Exists || packageInfo.Length <= 0
            || packageInfo.Length > PluginPackageLimits.MaximumPackageBytes)
            throw new PluginPackageException("Plugin package does not exist or exceeds the compressed package limit.");

        try
        {
            using var archive = ZipFile.OpenRead(fullPath);
            var entries = PluginPackageDigest.ValidateArchive(archive);
            var manifestEntry = entries.Single(entry =>
                string.Equals(entry.FullName, "manifest.json", StringComparison.Ordinal));
            var signatureEntry = entries.Single(entry =>
                string.Equals(entry.FullName, "signature.json", StringComparison.Ordinal));

            var manifestBytes = await ReadBoundedEntryAsync(
                manifestEntry,
                PluginPackageLimits.MaximumManifestBytes,
                cancellationToken).ConfigureAwait(false);
            var signatureBytes = await ReadBoundedEntryAsync(
                signatureEntry,
                PluginPackageLimits.MaximumSignatureBytes,
                cancellationToken).ConfigureAwait(false);

            var manifest = JsonSerializer.Deserialize<PluginManifest>(manifestBytes, PluginJson.Options)
                ?? throw new PluginPackageException("Plugin manifest is empty or invalid.");
            var signature = JsonSerializer.Deserialize<PluginPackageSignature>(signatureBytes, PluginJson.Options)
                ?? throw new PluginPackageException("Plugin signature descriptor is empty or invalid.");

            PluginValidation.ValidateManifest(manifest, hostApiVersion);
            if (!PluginValidation.IsKeyId(signature.KeyId)
                || !string.Equals(signature.Algorithm, PluginPackageLimits.SignatureAlgorithm, StringComparison.Ordinal))
                throw new PluginPackageException("Plugin signature algorithm or key identifier is unsupported.");

            if (!trustStore.TryGetTrustedPublicKey(signature.KeyId, out var publicKeyPem))
                throw new PluginPackageException("Plugin package signer is not present in the trusted key store.");
            if (string.IsNullOrWhiteSpace(publicKeyPem) || publicKeyPem.Length > 16 * 1024)
                throw new PluginPackageException("Trusted signer public key is empty or exceeds the configured size limit.");
            if (string.IsNullOrWhiteSpace(signature.SignatureBase64)
                || signature.SignatureBase64.Length > PluginPackageLimits.MaximumSignatureBytes)
                throw new PluginPackageException("Plugin signature descriptor is empty or exceeds the size limit.");

            byte[] signatureBytesDecoded;
            try
            {
                signatureBytesDecoded = Convert.FromBase64String(signature.SignatureBase64);
            }
            catch (FormatException exception)
            {
                throw new PluginPackageException("Plugin signature is not valid Base64.", exception);
            }

            if (signatureBytesDecoded.Length is < 64 or > 1024)
                throw new PluginPackageException("Plugin signature length is outside the supported RSA range.");

            var digest = await PluginPackageDigest.ComputeAsync(fullPath, cancellationToken)
                .ConfigureAwait(false);

            using (var rsa = RSA.Create())
            {
                rsa.ImportFromPem(publicKeyPem);
                if (rsa.KeySize is < 2048 or > 8192
                    || !rsa.VerifyHash(
                        digest,
                        signatureBytesDecoded,
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pss))
                    throw new PluginPackageException("Plugin package signature verification failed.");
            }

            var payloadPaths = entries
                .Where(entry => !entry.FullName.EndsWith("/", StringComparison.Ordinal)
                    && entry.FullName.StartsWith("payload/", StringComparison.Ordinal))
                .Select(entry => entry.FullName)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            if (!payloadPaths.Contains(manifest.Entrypoint, StringComparer.Ordinal))
                throw new PluginPackageException("Plugin entrypoint does not refer to an included payload file.");

            return new PluginPackageInspection(
                manifest,
                Convert.ToHexString(digest).ToLowerInvariant(),
                signature.KeyId,
                entries.Count,
                entries.Sum(entry => entry.Length),
                payloadPaths);
        }
        catch (PluginPackageException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or JsonException
            or CryptographicException
            or ArgumentException
            or OverflowException)
        {
            throw new PluginPackageException("Plugin package verification failed.", exception);
        }
    }

    private static async Task<byte[]> ReadBoundedEntryAsync(
        ZipArchiveEntry entry,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (entry.Length > maximumBytes)
            throw new PluginPackageException($"Plugin package metadata exceeds {maximumBytes} bytes.");

        await using var input = entry.Open();
        using var output = new MemoryStream((int)entry.Length);
        var buffer = new byte[8192];
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (output.Length + read > maximumBytes)
                throw new PluginPackageException("Plugin package metadata exceeded its bounded read limit.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return output.ToArray();
    }
}
