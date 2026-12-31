using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace PersonalOfficeSuite.Plugins;

/// <summary>
/// Creates and signs a canonical .posplug archive from a source folder.
/// The archive is independently verified before the destination is atomically promoted.
/// </summary>
public sealed class PluginPackageBuilder
{
    private readonly PluginPackageVerifier verifier;

    public PluginPackageBuilder(PluginPackageVerifier verifier)
    {
        this.verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));
    }

    public async Task<PluginPackageInspection> BuildAsync(
        string pluginSourceDirectory,
        string destinationPackagePath,
        string keyId,
        RSA privateKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        if (!PluginValidation.IsKeyId(keyId))
            throw new PluginPackageException("Plugin release key ID is invalid.");
        if (privateKey.KeySize is < 2048 or > 8192)
            throw new PluginPackageException("Plugin signing key must be 2,048–8,192 bits.");

        var sourceRoot = Path.GetFullPath(pluginSourceDirectory);
        if (!Directory.Exists(sourceRoot))
            throw new PluginPackageException("Plugin source directory does not exist.");
        EnsureNotReparsePoint(sourceRoot);

        var destination = Path.GetFullPath(destinationPackagePath);
        if (!string.Equals(Path.GetExtension(destination), ".posplug", StringComparison.OrdinalIgnoreCase))
            throw new PluginPackageException("Plugin packages must use the .posplug extension.");
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new PluginPackageException("Plugin package destination already exists; overwrite is not allowed.");
        var destinationDirectory = Path.GetDirectoryName(destination)
            ?? throw new PluginPackageException("Plugin package destination directory is invalid.");
        Directory.CreateDirectory(destinationDirectory);

        var files = EnumerateSourceFiles(sourceRoot);
        if (files.Count is < 2 or > PluginPackageLimits.MaximumEntries - 1)
            throw new PluginPackageException("Plugin source must contain manifest.json and between 1 and 2,047 payload files.");

        var relativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        string? manifestPath = null;
        var payloadPaths = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceRoot, file).Replace(Path.DirectorySeparatorChar, '/');
            PluginValidation.ValidatePackagePath(relative, allowManifestFiles: true);
            if (!relativePaths.Add(relative))
                throw new PluginPackageException("Plugin source contains duplicate paths without case sensitivity.");
            if (!string.Equals(relative, "manifest.json", StringComparison.Ordinal)
                && !relative.StartsWith("payload/", StringComparison.Ordinal))
                throw new PluginPackageException("Plugin source may contain only manifest.json and files under payload/.");

            var info = new FileInfo(file);
            if (info.Length < 0 || info.Length > PluginPackageLimits.MaximumEntryBytes)
                throw new PluginPackageException("Plugin source file exceeds the 64 MiB per-entry limit.");
            totalBytes = checked(totalBytes + info.Length);
            if (totalBytes > PluginPackageLimits.MaximumExpandedBytes)
                throw new PluginPackageException("Plugin source exceeds the 256 MiB expanded-size limit.");

            if (relative == "manifest.json")
                manifestPath = file;
            else
                payloadPaths.Add(relative);
        }

        if (manifestPath is null || payloadPaths.Count == 0)
            throw new PluginPackageException("Plugin source must include manifest.json and at least one payload file.");

        if (new FileInfo(manifestPath).Length > PluginPackageLimits.MaximumManifestBytes)
            throw new PluginPackageException("Plugin manifest exceeds the 128 KiB limit.");

        PluginManifest manifest;
        try
        {
            await using var manifestStream = File.OpenRead(manifestPath);
            manifest = await JsonSerializer.DeserializeAsync<PluginManifest>(
                manifestStream,
                PluginJson.Options,
                cancellationToken).ConfigureAwait(false)
                ?? throw new PluginPackageException("Plugin manifest is empty or invalid.");
        }
        catch (PluginPackageException) { throw; }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            throw new PluginPackageException("Plugin manifest could not be read.", exception);
        }

        if (!payloadPaths.Contains(manifest.Entrypoint))
            throw new PluginPackageException("Manifest entrypoint is missing from the source payload.");

        var temporary = Path.Combine(
            destinationDirectory,
            "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".building");
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                foreach (var file in files.OrderBy(
                    item => Path.GetRelativePath(sourceRoot, item).Replace(Path.DirectorySeparatorChar, '/'),
                    StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    EnsureNotReparsePoint(file);
                    var relative = Path.GetRelativePath(sourceRoot, file).Replace(Path.DirectorySeparatorChar, '/');
                    var entry = archive.CreateEntry(relative, CompressionLevel.Optimal);
                    await using var input = new FileStream(
                        file, FileMode.Open, FileAccess.Read, FileShare.Read,
                        64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await using var output = entry.Open();
                    await input.CopyToAsync(output, 64 * 1024, cancellationToken).ConfigureAwait(false);
                }
            }

            var archiveInfo = new FileInfo(temporary);
            if (archiveInfo.Length <= 0 || archiveInfo.Length > PluginPackageLimits.MaximumPackageBytes)
                throw new PluginPackageException("Generated plugin archive exceeds the 64 MiB compressed size limit.");

            await PluginPackageSigner.SignAsync(temporary, keyId, privateKey, cancellationToken)
                .ConfigureAwait(false);
            var inspection = await verifier.InspectAsync(temporary, cancellationToken).ConfigureAwait(false);

            if (!string.Equals(inspection.Manifest.PluginId, manifest.PluginId, StringComparison.Ordinal)
                || !string.Equals(inspection.Manifest.Version, manifest.Version, StringComparison.Ordinal))
                throw new PluginPackageException("Signed package metadata changed unexpectedly during build.");

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: false);
            return inspection;
        }
        catch (PluginPackageException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or CryptographicException
            or JsonException
            or OverflowException)
        {
            throw new PluginPackageException("Plugin package build failed; destination was not promoted.", exception);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static IReadOnlyList<string> EnumerateSourceFiles(string sourceRoot)
    {
        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(sourceRoot);

        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            EnsureNotReparsePoint(directory);
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                EnsureNotReparsePoint(entry);
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    pending.Push(entry);
                }
                else
                {
                    files.Add(entry);
                    if (files.Count > PluginPackageLimits.MaximumEntries)
                        throw new PluginPackageException("Plugin source contains too many files.");
                }
            }
        }

        return files;
    }

    private static void EnsureNotReparsePoint(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new PluginPackageException("Symbolic links and reparse points are not permitted in plugin source.");
    }
}
