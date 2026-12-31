using System.IO.Compression;
using System.Text.Json;

namespace PersonalOfficeSuite.Plugins;

/// <summary>
/// Local plugin package store. Installation verifies the signed package, extracts into a
/// private staging directory, writes installation metadata, and atomically promotes the
/// package to its final directory. Installed packages remain disabled because this first
/// release intentionally has no execution sandbox/runtime adapter.
/// </summary>
public sealed class PluginPackageStore
{
    private readonly string rootPath;
    private readonly PluginPackageVerifier? verifier;
    private readonly SemaphoreSlim gate = new(1, 1);

    public PluginPackageStore(string rootPath, PluginPackageVerifier? verifier = null)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
            throw new ArgumentException("A plugin store directory is required.", nameof(rootPath));

        this.rootPath = Path.GetFullPath(rootPath);
        this.verifier = verifier;
        Directory.CreateDirectory(this.rootPath);
        EnsureNotReparsePoint(this.rootPath, "Plugin store root");
    }

    public async Task<PluginPackageInspection> InspectAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        var snapshotPath = await CreateVerifiedSnapshotAsync(packagePath, cancellationToken)
            .ConfigureAwait(false);
        try
        {
            return await (verifier ?? throw new PluginPackageException("Plugin signature verifier is required for package inspection."))
                .InspectAsync(snapshotPath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            TryDeleteFile(snapshotPath);
        }
    }

    public async Task<PluginInstallReceipt> InstallAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? snapshotPath = null;
        string? stagingPath = null;
        try
        {
            snapshotPath = await CreateVerifiedSnapshotAsync(packagePath, cancellationToken)
                .ConfigureAwait(false);

            // Verify the exact immutable snapshot that will be extracted. The source file is
            // never extracted directly, preventing a verification/extraction TOCTOU gap.
            var inspection = await (verifier ?? throw new PluginPackageException("Plugin signature verifier is required for installation."))
                .InspectAsync(snapshotPath, cancellationToken)
                .ConfigureAwait(false);

            ValidateDependencies(inspection.Manifest);

            var pluginRoot = GetContainedPath(rootPath, inspection.Manifest.PluginId);
            Directory.CreateDirectory(pluginRoot);
            EnsureNotReparsePoint(pluginRoot, "Plugin ID directory");
            var finalPath = GetContainedPath(pluginRoot, inspection.Manifest.Version);
            if (Directory.Exists(finalPath) || File.Exists(finalPath))
                throw new PluginPackageException("This plugin version is already installed.");

            stagingPath = GetContainedPath(rootPath, ".staging-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stagingPath);
            EnsureNotReparsePoint(stagingPath, "Plugin staging directory");

            using (var archive = ZipFile.OpenRead(snapshotPath))
            {
                var entries = PluginPackageDigest.ValidateArchive(archive);
                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    {
                        var directoryPath = GetContainedPath(stagingPath, entry.FullName);
                        CreateDirectoryTreeWithoutLinks(stagingPath, directoryPath);
                        continue;
                    }

                    PluginValidation.ValidatePackagePath(entry.FullName, allowManifestFiles: true);
                    var destinationPath = GetContainedPath(stagingPath, entry.FullName);
                    CreateDirectoryTreeWithoutLinks(stagingPath, Path.GetDirectoryName(destinationPath)!);
                    await ExtractEntryAsync(entry, destinationPath, cancellationToken).ConfigureAwait(false);
                }
            }

            var installedMetadata = new InstalledPlugin(
                inspection.Manifest.PluginId,
                inspection.Manifest.Version,
                inspection.Manifest.Name,
                inspection.Manifest.Publisher,
                inspection.PackageDigest,
                PluginInstallState.InstalledDisabled,
                finalPath);

            var metadataPath = GetContainedPath(stagingPath, "installation.json");
            var metadataJson = JsonSerializer.Serialize(installedMetadata, PluginJson.Options);
            await File.WriteAllTextAsync(metadataPath, metadataJson, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(stagingPath, finalPath);
            stagingPath = null;

            return installedMetadata.ToReceipt();
        }
        catch (PluginPackageException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or JsonException
            or OverflowException)
        {
            throw new PluginPackageException("Plugin installation failed. The final store was not promoted.", exception);
        }
        finally
        {
            if (stagingPath is not null)
                TryDeleteDirectory(stagingPath);
            if (snapshotPath is not null)
                TryDeleteFile(snapshotPath);
            gate.Release();
        }
    }

    public async Task<IReadOnlyList<InstalledPlugin>> ListInstalledAsync(
        CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return EnumerateInstalled().OrderBy(item => item.PluginId, StringComparer.Ordinal)
                .ThenBy(item => item.Version, StringComparer.Ordinal).ToArray();
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task UninstallAsync(
        string pluginId,
        string version,
        CancellationToken cancellationToken = default)
    {
        if (!PluginValidation.IsPluginId(pluginId) || !PluginValidation.IsVersion(version))
            throw new PluginPackageException("Plugin ID or version is invalid.");

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pluginRoot = GetContainedPath(rootPath, pluginId);
            var installedPath = GetContainedPath(pluginRoot, version);
            if (!Directory.Exists(installedPath))
                throw new PluginPackageException("The requested plugin version is not installed.");
            EnsureNotReparsePoint(pluginRoot, "Plugin ID directory");
            EnsureNotReparsePoint(installedPath, "Installed plugin version directory");

            // Only the isolated package directory is deleted. Plugin-owned documents, host data,
            // secrets, scheduled tasks or external subscriptions are outside this store and are
            // deliberately not deleted by this operation.
            Directory.Delete(installedPath, recursive: true);

            if (Directory.Exists(pluginRoot) && !Directory.EnumerateFileSystemEntries(pluginRoot).Any())
                Directory.Delete(pluginRoot);
        }
        catch (PluginPackageException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new PluginPackageException("Plugin uninstall failed.", exception);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<string> CreateVerifiedSnapshotAsync(
        string packagePath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(packagePath))
            throw new PluginPackageException("A plugin package path is required.");

        var sourcePath = Path.GetFullPath(packagePath);
        var sourceInfo = new FileInfo(sourcePath);
        if (!sourceInfo.Exists || sourceInfo.Length <= 0
            || sourceInfo.Length > PluginPackageLimits.MaximumPackageBytes)
            throw new PluginPackageException("Plugin package does not exist or exceeds 64 MiB.");

        var snapshotPath = GetContainedPath(
            rootPath,
            ".incoming-" + Guid.NewGuid().ToString("N") + ".posplug");

        try
        {
            await using var source = new FileStream(
                sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var destination = new FileStream(
                snapshotPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 64 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough);

            var buffer = new byte[64 * 1024];
            long total = 0;
            while (true)
            {
                var read = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                total = checked(total + read);
                if (total > PluginPackageLimits.MaximumPackageBytes)
                    throw new PluginPackageException("Plugin package exceeded 64 MiB while snapshotting.");
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
            return snapshotPath;
        }
        catch
        {
            TryDeleteFile(snapshotPath);
            throw;
        }
    }

    private static async Task ExtractEntryAsync(
        ZipArchiveEntry entry,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        await using var input = entry.Open();
        await using var output = new FileStream(
            destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 64 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough);
        var buffer = new byte[64 * 1024];
        long total = 0;
        while (true)
        {
            var read = await input.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            total = checked(total + read);
            if (total > PluginPackageLimits.MaximumEntryBytes
                || total > entry.Length)
                throw new PluginPackageException("Plugin archive entry exceeded its declared or configured size.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        if (total != entry.Length)
            throw new PluginPackageException("Plugin archive entry length did not match its declared size.");
        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private void ValidateDependencies(PluginManifest manifest)
    {
        var installed = EnumerateInstalled();
        foreach (var dependency in manifest.Dependencies)
        {
            var match = installed.FirstOrDefault(item =>
                string.Equals(item.PluginId, dependency.PluginId, StringComparison.Ordinal)
                && (dependency.Version == "*"
                    || string.Equals(item.Version, dependency.Version, StringComparison.Ordinal)));
            if (match is null)
                throw new PluginPackageException(
                    $"Required plugin dependency '{dependency.PluginId}@{dependency.Version}' is not installed.");
        }
    }

    private IReadOnlyList<InstalledPlugin> EnumerateInstalled()
    {
        var result = new List<InstalledPlugin>();
        foreach (var pluginDirectory in Directory.EnumerateDirectories(rootPath))
        {
            EnsureNotReparsePoint(pluginDirectory, "Installed plugin ID directory");
            var pluginId = Path.GetFileName(pluginDirectory);
            if (!PluginValidation.IsPluginId(pluginId)) continue;

            foreach (var versionDirectory in Directory.EnumerateDirectories(pluginDirectory))
            {
                EnsureNotReparsePoint(versionDirectory, "Installed plugin version directory");
                var version = Path.GetFileName(versionDirectory);
                if (!PluginValidation.IsVersion(version)) continue;
                var metadataPath = Path.Combine(versionDirectory, "installation.json");
                if (!File.Exists(metadataPath)) continue;
                EnsureNotReparsePoint(metadataPath, "Installed plugin metadata file");

                try
                {
                    var metadataInfo = new FileInfo(metadataPath);
                    if (metadataInfo.Length is <= 0 or > 16 * 1024)
                        throw new PluginPackageException($"Installed plugin metadata exceeds its size limit: {pluginId}@{version}.");

                    var metadata = JsonSerializer.Deserialize<InstalledPlugin>(
                        File.ReadAllText(metadataPath), PluginJson.Options);
                    var expectedInstalledPath = Path.GetFullPath(versionDirectory);
                    var recordedPathIsValid = metadata is not null
                        && !string.IsNullOrWhiteSpace(metadata.InstalledPath)
                        && string.Equals(
                            Path.GetFullPath(metadata.InstalledPath),
                            expectedInstalledPath,
                            OperatingSystem.IsWindows()
                                ? StringComparison.OrdinalIgnoreCase
                                : StringComparison.Ordinal);
                    var digestIsValid = metadata?.PackageDigest is { Length: 64 } digest
                        && digest.All(Uri.IsHexDigit);

                    if (metadata is not null
                        && metadata.PluginId == pluginId
                        && metadata.Version == version
                        && metadata.State == PluginInstallState.InstalledDisabled
                        && recordedPathIsValid
                        && digestIsValid
                        && !string.IsNullOrWhiteSpace(metadata.Name)
                        && !string.IsNullOrWhiteSpace(metadata.Publisher))
                        result.Add(metadata);
                    else
                        throw new PluginPackageException($"Installed plugin metadata failed integrity checks: {pluginId}@{version}.");
                }
                catch (PluginPackageException) { throw; }
                catch (Exception exception) when (
                    exception is IOException
                    or JsonException
                    or UnauthorizedAccessException
                    or ArgumentException)
                {
                    throw new PluginPackageException($"Installed plugin metadata is corrupt: {pluginId}@{version}.", exception);
                }
            }
        }

        return result;
    }

    private static void CreateDirectoryTreeWithoutLinks(string allowedRoot, string targetDirectory)
    {
        var root = Path.GetFullPath(allowedRoot);
        var target = Path.GetFullPath(targetDirectory);
        var prefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!string.Equals(root, target, comparison) && !target.StartsWith(prefix, comparison))
            throw new PluginPackageException("Plugin extraction directory escaped the staging root.");

        Directory.CreateDirectory(root);
        EnsureNotReparsePoint(root, "Plugin staging root");
        var relative = Path.GetRelativePath(root, target);
        if (relative == ".") return;

        var current = root;
        foreach (var segment in relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            Directory.CreateDirectory(current);
            EnsureNotReparsePoint(current, "Plugin extraction directory");
        }
    }

    private static void EnsureNotReparsePoint(string path, string description)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new PluginPackageException($"{description} must not be a symbolic link or reparse point.");
    }

    private static string GetContainedPath(string parent, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
            throw new PluginPackageException("Plugin store relative path is empty.");
        var fullParent = Path.GetFullPath(parent);
        var fullPath = Path.GetFullPath(Path.Combine(fullParent, relative.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = fullParent.EndsWith(Path.DirectorySeparatorChar)
            ? fullParent
            : fullParent + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!fullPath.StartsWith(prefix, comparison))
            throw new PluginPackageException("Plugin store path escaped its expected root.");
        return fullPath;
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal static class PluginInstallExtensions
{
    public static PluginInstallReceipt ToReceipt(this InstalledPlugin plugin) =>
        new(plugin.PluginId, plugin.Version, plugin.PackageDigest, plugin.InstalledPath, plugin.State);
}
