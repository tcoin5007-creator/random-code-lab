using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PersonalOfficeSuite.Plugins;

public sealed record PluginManifest(
    int ManifestVersion,
    string PluginId,
    string Name,
    string Version,
    string Publisher,
    string MinimumHostApiVersion,
    string MaximumHostApiVersion,
    string RuntimeType,
    string Entrypoint,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<PluginPermission> Permissions,
    IReadOnlyList<PluginDependency> Dependencies);

public sealed record PluginPermission(string Name, string Scope);

public sealed record PluginDependency(string PluginId, string Version);

public sealed record PluginPackageSignature(string KeyId, string Algorithm, string SignatureBase64);

public enum PluginInstallState
{
    InstalledDisabled
}

public sealed record PluginPackageInspection(
    PluginManifest Manifest,
    string PackageDigest,
    string SignerKeyId,
    int PackageEntryCount,
    long ExpandedBytes,
    IReadOnlyList<string> PayloadFiles);

public sealed record PluginInstallReceipt(
    string PluginId,
    string Version,
    string PackageDigest,
    string InstalledPath,
    PluginInstallState State);

public sealed record InstalledPlugin(
    string PluginId,
    string Version,
    string Name,
    string Publisher,
    string PackageDigest,
    PluginInstallState State,
    string InstalledPath);

public interface IPluginTrustStore
{
    bool TryGetTrustedPublicKey(string keyId, out string publicKeyPem);
}

public sealed class FilePluginTrustStore : IPluginTrustStore
{
    private readonly IReadOnlyDictionary<string, string> keys;

    public FilePluginTrustStore(string trustStorePath)
    {
        if (string.IsNullOrWhiteSpace(trustStorePath))
            throw new ArgumentException("A plugin trust-store path is required.", nameof(trustStorePath));

        var fullPath = Path.GetFullPath(trustStorePath);
        if (!File.Exists(fullPath))
            throw new PluginPackageException("The configured plugin trust store does not exist.");
        if (new FileInfo(fullPath).Length is <= 0 or > 1024 * 1024)
            throw new PluginPackageException("Plugin trust store must be between 1 byte and 1 MiB.");

        try
        {
            var json = File.ReadAllText(fullPath);
            keys = JsonSerializer.Deserialize<Dictionary<string, string>>(json, PluginJson.Options)
                ?? throw new PluginPackageException("The plugin trust store is empty.");
            if (keys.Count == 0 || keys.Any(pair =>
                !PluginValidation.IsKeyId(pair.Key)
                || string.IsNullOrWhiteSpace(pair.Value)
                || !pair.Value.Contains("BEGIN PUBLIC KEY", StringComparison.Ordinal)))
                throw new PluginPackageException("The plugin trust store contains an invalid key entry.");
        }
        catch (PluginPackageException) { throw; }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            throw new PluginPackageException("The plugin trust store could not be read.", exception);
        }
    }

    public bool TryGetTrustedPublicKey(string keyId, out string publicKeyPem) =>
        keys.TryGetValue(keyId, out publicKeyPem!);
}

internal static class PluginJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false
    };
}

internal static partial class PluginValidation
{
    private static readonly HashSet<string> AllowedRuntimeTypes =
        new(StringComparer.Ordinal) { "wasm", "dotnet-process", "static-assets" };

    private static readonly HashSet<string> AllowedCapabilities =
        new(StringComparer.Ordinal)
        {
            "command",
            "document-transform",
            "data-connector",
            "scheduled-task",
            "ui-panel",
            "file-importer",
            "file-exporter"
        };

    private static readonly HashSet<string> AllowedPermissions =
        new(StringComparer.Ordinal)
        {
            "filesystem.read",
            "filesystem.write",
            "network.connect",
            "clipboard.read",
            "clipboard.write",
            "notifications.send",
            "engine.word.read",
            "engine.word.write",
            "engine.excel.read",
            "engine.excel.write"
        };

    private static readonly Regex PluginIdRegex =
        new("^[a-z0-9][a-z0-9.-]{2,127}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex VersionRegex =
        new("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z.-]+)?(?:\\+[0-9A-Za-z.-]+)?$",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex KeyIdRegex =
        new("^[A-Za-z0-9][A-Za-z0-9._-]{2,127}$",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsPluginId(string value) =>
        !string.IsNullOrWhiteSpace(value) && PluginIdRegex.IsMatch(value);

    public static bool IsVersion(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !VersionRegex.IsMatch(value))
            return false;

        var core = value.Split('-', '+')[0];
        return core.Split('.').All(part =>
            int.TryParse(part, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out _));
    }

    public static bool IsStableVersion(string value) =>
        IsVersion(value) && !value.Contains('-')
            && !value.Contains('+');

    public static bool IsKeyId(string value) =>
        !string.IsNullOrWhiteSpace(value) && KeyIdRegex.IsMatch(value);

    public static void ValidateManifest(PluginManifest manifest, string hostApiVersion)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.ManifestVersion != 1)
            throw new PluginPackageException("Only plugin manifest version 1 is supported.");
        if (!IsPluginId(manifest.PluginId))
            throw new PluginPackageException("Plugin ID must be a lowercase reverse-domain or dotted identifier.");
        if (string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 128)
            throw new PluginPackageException("Plugin name is required and must be at most 128 characters.");
        if (string.IsNullOrWhiteSpace(manifest.Publisher) || manifest.Publisher.Length > 128)
            throw new PluginPackageException("Plugin publisher is required and must be at most 128 characters.");
        if (!IsVersion(manifest.Version)
            || !IsStableVersion(manifest.MinimumHostApiVersion)
            || !IsStableVersion(manifest.MaximumHostApiVersion)
            || !IsStableVersion(hostApiVersion))
            throw new PluginPackageException("Plugin version must be semantic major.minor.patch; host API bounds must be stable semantic versions.");
        if (!VersionAtLeast(manifest.MaximumHostApiVersion, manifest.MinimumHostApiVersion))
            throw new PluginPackageException("Plugin host API version range is inverted.");
        if (!VersionAtLeast(hostApiVersion, manifest.MinimumHostApiVersion)
            || !VersionAtLeast(manifest.MaximumHostApiVersion, hostApiVersion))
            throw new PluginPackageException("Plugin is not compatible with this host API version.");
        if (!AllowedRuntimeTypes.Contains(manifest.RuntimeType))
            throw new PluginPackageException("Plugin runtime type is not supported.");
        ValidatePackagePath(manifest.Entrypoint, allowManifestFiles: false);
        if (!manifest.Entrypoint.StartsWith("payload/", StringComparison.Ordinal))
            throw new PluginPackageException("Plugin entrypoint must be located under payload/.");

        if (manifest.Capabilities is null || manifest.Capabilities.Count > 32
            || manifest.Capabilities.Distinct(StringComparer.Ordinal).Count() != manifest.Capabilities.Count
            || manifest.Capabilities.Any(capability => !AllowedCapabilities.Contains(capability)))
            throw new PluginPackageException("Plugin capabilities are missing, duplicated or unsupported.");

        if (manifest.Permissions is null || manifest.Permissions.Count > 64)
            throw new PluginPackageException("Plugin permissions are missing or exceed the limit.");
        var permissionKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var permission in manifest.Permissions)
        {
            if (permission is null || !AllowedPermissions.Contains(permission.Name))
                throw new PluginPackageException("Plugin requests an unsupported permission.");
            if (string.IsNullOrWhiteSpace(permission.Scope) || permission.Scope.Length > 256
                || permission.Scope.Contains("..", StringComparison.Ordinal)
                || permission.Scope.Contains('*')
                || permission.Scope.Contains(':')
                || permission.Scope.StartsWith("/", StringComparison.Ordinal)
                || permission.Scope.Contains('\\')
                || permission.Scope.Any(char.IsControl))
                throw new PluginPackageException("Plugin permission scope is invalid or too broad.");
            if (permission.Name is "filesystem.read" or "filesystem.write")
            {
                // Filesystem access must be narrowed to a relative package-style path.
                // Wildcards, dot segments and empty path segments are intentionally denied.
                ValidatePackagePath(permission.Scope, allowManifestFiles: true);
            }
            if (!permissionKeys.Add(permission.Name + "|" + permission.Scope))
                throw new PluginPackageException("Plugin contains a duplicate permission request.");
            if (permission.Name == "network.connect")
            {
                if (!Uri.TryCreate("https://" + permission.Scope, UriKind.Absolute, out var uri)
                    || !string.Equals(uri.Host, permission.Scope, StringComparison.OrdinalIgnoreCase)
                    || uri.UserInfo.Length > 0 || uri.Port is not (443 or -1))
                    throw new PluginPackageException("Network permissions must specify an exact hostname only.");
            }
        }

        if (manifest.Dependencies is null || manifest.Dependencies.Count > 64)
            throw new PluginPackageException("Plugin dependency list is missing or exceeds the limit.");
        var dependencyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dependency in manifest.Dependencies)
        {
            if (dependency is null || !IsPluginId(dependency.PluginId)
                || (!IsVersion(dependency.Version) && dependency.Version != "*")
                || !dependencyIds.Add(dependency.PluginId)
                || dependency.PluginId == manifest.PluginId)
                throw new PluginPackageException("Plugin dependency declaration is invalid or duplicated.");
        }
    }

    public static void ValidatePackagePath(string path, bool allowManifestFiles, bool allowDirectory = false)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 512
            || path.StartsWith("/", StringComparison.Ordinal)
            || path.StartsWith("\\\\", StringComparison.Ordinal)
            || path.Contains('\\')
            || path.Contains(':')
            || path.Any(char.IsControl))
            throw new PluginPackageException("Package path is invalid or absolute.");

        var normalized = allowDirectory && path.EndsWith("/", StringComparison.Ordinal)
            ? path[..^1]
            : path;
        var segments = normalized.Split('/');
        if (segments.Any(segment => segment is "" or "." or ".."))
            throw new PluginPackageException("Package path contains an empty or traversal segment.");
        if (!allowManifestFiles && string.Equals(path, "manifest.json", StringComparison.Ordinal))
            throw new PluginPackageException("The plugin manifest cannot be used as an entrypoint.");
    }

    public static bool VersionAtLeast(string actual, string minimum)
    {
        var actualCore = actual.Split('-', '+')[0];
        var minimumCore = minimum.Split('-', '+')[0];
        var left = actualCore.Split('.').Select(int.Parse).ToArray();
        var right = minimumCore.Split('.').Select(int.Parse).ToArray();
        for (var index = 0; index < 3; index++)
        {
            if (left[index] != right[index])
                return left[index] > right[index];
        }

        return true;
    }
}

public sealed class PluginPackageException : Exception
{
    public PluginPackageException(string message) : base(message) { }
    public PluginPackageException(string message, Exception innerException) : base(message, innerException) { }
}
