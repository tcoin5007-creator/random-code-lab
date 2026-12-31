using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PersonalOfficeSuite.Plugins;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static async Task ExpectPluginException(Func<Task> action, string message)
{
    try { await action(); }
    catch (PluginPackageException) { return; }
    throw new InvalidOperationException(message);
}

static PluginManifest CreateManifest(
    string pluginId = "com.example.sample",
    string version = "1.2.0",
    IReadOnlyList<PluginDependency>? dependencies = null,
    IReadOnlyList<PluginPermission>? permissions = null) =>
    new(
        ManifestVersion: 1,
        PluginId: pluginId,
        Name: "Sample Plugin",
        Version: version,
        Publisher: "Example Publisher",
        MinimumHostApiVersion: "0.1.0",
        MaximumHostApiVersion: "2.0.0",
        RuntimeType: "dotnet-process",
        Entrypoint: "payload/Example.Plugin.dll",
        Capabilities: ["command"],
        Permissions: permissions ?? [],
        Dependencies: dependencies ?? []);

static async Task CreateSignedPackageAsync(
    string path,
    PluginManifest manifest,
    RSA signer,
    string keyId,
    IReadOnlyDictionary<string, byte[]>? additionalFiles = null)
{
    using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false))
    {
        var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
        await using (var output = manifestEntry.Open())
            await JsonSerializer.SerializeAsync(output, manifest, PluginJsonOptions());

        var payloadEntry = archive.CreateEntry("payload/Example.Plugin.dll", CompressionLevel.Optimal);
        await using (var output = payloadEntry.Open())
            await output.WriteAsync("sample-plugin-payload"u8.ToArray());

        foreach (var file in additionalFiles ?? new Dictionary<string, byte[]>())
        {
            var entry = archive.CreateEntry(file.Key, CompressionLevel.Optimal);
            await using var output = entry.Open();
            await output.WriteAsync(file.Value);
        }
    }

    await PluginPackageSigner.SignAsync(path, keyId, signer);
}

static JsonSerializerOptions PluginJsonOptions() => new()
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    PropertyNameCaseInsensitive = false,
    MaxDepth = 16
};


var root = Path.Combine(Path.GetTempPath(), "pos-plugin-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
using var signingKey = RSA.Create(2048);
var keyId = "test-release-key-01";
var trustStore = new MemoryTrustStore(new Dictionary<string, string>
{
    [keyId] = signingKey.ExportSubjectPublicKeyInfoPem()
});
var verifier = new PluginPackageVerifier(trustStore, "1.0.0");
var storePath = Path.Combine(root, "plugin-store");

try
{
    var packagePath = Path.Combine(root, "sample.posplug");
    await CreateSignedPackageAsync(packagePath, CreateManifest(), signingKey, keyId);

    var inspection = await verifier.InspectAsync(packagePath);
    Require(inspection.Manifest.PluginId == "com.example.sample", "Manifest plugin ID must be read.");
    Require(inspection.SignerKeyId == keyId, "Package signer key ID must be reported.");
    Require(inspection.PayloadFiles.SequenceEqual(["payload/Example.Plugin.dll"]), "Only payload files should be listed as plugin payload.");
    Require(inspection.PackageDigest.Length == 64, "SHA-256 package digest must be lowercase hexadecimal.");

    var store = new PluginPackageStore(storePath, verifier);
    var receipt = await store.InstallAsync(packagePath);
    Require(receipt.State == PluginInstallState.InstalledDisabled, "Installed plugins must remain disabled without a runtime sandbox.");
    Require(File.Exists(Path.Combine(receipt.InstalledPath, "payload", "Example.Plugin.dll")), "Payload file must be extracted into the isolated plugin store.");
    Require(File.Exists(Path.Combine(receipt.InstalledPath, "manifest.json")), "Verified manifest must be retained with the installed package.");

    var installed = await store.ListInstalledAsync();
    Require(installed.Count == 1, "Plugin inventory must list the installed plugin.");
    Require(installed[0].PluginId == "com.example.sample", "Plugin inventory ID must match the manifest.");
    Require(installed[0].State == PluginInstallState.InstalledDisabled, "Plugin inventory must preserve disabled-by-default state.");

    var installedMetadataPath = Path.Combine(receipt.InstalledPath, "installation.json");
    var originalInstalledMetadata = await File.ReadAllTextAsync(installedMetadataPath);
    await File.WriteAllTextAsync(installedMetadataPath, originalInstalledMetadata.Replace(
        receipt.InstalledPath,
        Path.Combine(root, "outside-store"),
        StringComparison.Ordinal));
    await ExpectPluginException(
        () => store.ListInstalledAsync(),
        "Installed inventory must reject metadata whose recorded path escapes its package directory.");
    await File.WriteAllTextAsync(installedMetadataPath, originalInstalledMetadata);

    await ExpectPluginException(
        () => store.InstallAsync(packagePath),
        "Installing the same plugin version twice must be rejected.");

    await store.UninstallAsync("com.example.sample", "1.2.0");
    Require((await store.ListInstalledAsync()).Count == 0, "Uninstall must remove only the isolated plugin package directory.");

    var sourceDirectory = Path.Combine(root, "source-plugin");
    Directory.CreateDirectory(Path.Combine(sourceDirectory, "payload"));
    await File.WriteAllTextAsync(
        Path.Combine(sourceDirectory, "manifest.json"),
        JsonSerializer.Serialize(CreateManifest(pluginId: "com.example.built"), PluginJsonOptions()));
    await File.WriteAllTextAsync(
        Path.Combine(sourceDirectory, "payload", "Example.Plugin.dll"),
        "built-plugin-payload");
    var builtPackagePath = Path.Combine(root, "built.posplug");
    var builder = new PluginPackageBuilder(verifier);
    var builtInspection = await builder.BuildAsync(
        sourceDirectory,
        builtPackagePath,
        keyId,
        signingKey);
    Require(File.Exists(builtPackagePath), "Package builder must create the signed output archive.");
    Require(builtInspection.Manifest.PluginId == "com.example.built", "Builder must preserve and verify source manifest identity.");
    Require(builtInspection.PayloadFiles.Contains("payload/Example.Plugin.dll"), "Builder must package its payload tree.");
    var builtInstallReceipt = await store.InstallAsync(builtPackagePath);
    Require(
        builtInstallReceipt.State == PluginInstallState.InstalledDisabled,
        "Packages created by the builder must install in the disabled-by-default state.");
    await store.UninstallAsync("com.example.built", "1.2.0");

    await ExpectPluginException(
        () => builder.BuildAsync(sourceDirectory, builtPackagePath, keyId, signingKey),
        "Package builder must not overwrite an existing destination package.");

    var tamperedPath = Path.Combine(root, "tampered.posplug");
    File.Copy(packagePath, tamperedPath);
    using (var archive = ZipFile.Open(tamperedPath, ZipArchiveMode.Update))
    {
        archive.GetEntry("payload/Example.Plugin.dll")!.Delete();
        var entry = archive.CreateEntry("payload/Example.Plugin.dll", CompressionLevel.Optimal);
        await using var output = entry.Open();
        await output.WriteAsync("tampered-payload"u8.ToArray());
    }
    await ExpectPluginException(
        () => verifier.InspectAsync(tamperedPath),
        "Modified package payload must fail detached signature verification.");

    var unknownSignerPath = Path.Combine(root, "unknown-signer.posplug");
    await CreateSignedPackageAsync(unknownSignerPath, CreateManifest(), signingKey, keyId);
    var unknownVerifier = new PluginPackageVerifier(
        new MemoryTrustStore(new Dictionary<string, string>()),
        "1.0.0");
    await ExpectPluginException(
        () => unknownVerifier.InspectAsync(unknownSignerPath),
        "Packages from untrusted signers must be rejected.");

    var dependencyPath = Path.Combine(root, "dependency.posplug");
    await CreateSignedPackageAsync(
        dependencyPath,
        CreateManifest(
            pluginId: "com.example.dependent",
            version: "1.0.0",
            dependencies: [new PluginDependency("com.example.missing", "1.0.0")]),
        signingKey,
        keyId);
    await ExpectPluginException(
        () => store.InstallAsync(dependencyPath),
        "Missing plugin dependencies must block installation.");

    var invalidPermissionPath = Path.Combine(root, "invalid-permission.posplug");
    await CreateSignedPackageAsync(
        invalidPermissionPath,
        CreateManifest(
            pluginId: "com.example.invalid-permission",
            permissions: [new PluginPermission("process.execute", "*")]),
        signingKey,
        keyId);
    await ExpectPluginException(
        () => verifier.InspectAsync(invalidPermissionPath),
        "Unknown or dangerous permission requests must be rejected.");

    var broadFilesystemScopePath = Path.Combine(root, "broad-filesystem-scope.posplug");
    await CreateSignedPackageAsync(
        broadFilesystemScopePath,
        CreateManifest(
            pluginId: "com.example.broad-filesystem",
            permissions: [new PluginPermission("filesystem.read", "*")]),
        signingKey,
        keyId);
    await ExpectPluginException(
        () => verifier.InspectAsync(broadFilesystemScopePath),
        "Filesystem wildcard permission scopes must be rejected.");

    var dotFilesystemScopePath = Path.Combine(root, "dot-filesystem-scope.posplug");
    await CreateSignedPackageAsync(
        dotFilesystemScopePath,
        CreateManifest(
            pluginId: "com.example.dot-filesystem",
            permissions: [new PluginPermission("filesystem.write", ".")]),
        signingKey,
        keyId);
    await ExpectPluginException(
        () => verifier.InspectAsync(dotFilesystemScopePath),
        "Filesystem dot-segment permission scopes must be rejected.");

    var unexpectedRootPath = Path.Combine(root, "unexpected-root.posplug");
    using (var stream = new FileStream(unexpectedRootPath, FileMode.CreateNew))
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
    {
        var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
        await using (var output = manifestEntry.Open())
            await JsonSerializer.SerializeAsync(output, CreateManifest(pluginId: "com.example.extra-root"), PluginJsonOptions());

        var signatureEntry = archive.CreateEntry("signature.json", CompressionLevel.Optimal);
        await using (var output = signatureEntry.Open())
            await JsonSerializer.SerializeAsync(
                output,
                new PluginPackageSignature(keyId, PluginPackageLimits.SignatureAlgorithm, Convert.ToBase64String(new byte[256])),
                PluginJsonOptions());

        var payloadEntry = archive.CreateEntry("payload/Example.Plugin.dll", CompressionLevel.Optimal);
        await using (var output = payloadEntry.Open())
            await output.WriteAsync("signed-payload"u8.ToArray());

        var unexpectedEntry = archive.CreateEntry("unexpected.json", CompressionLevel.Optimal);
        await using (var output = unexpectedEntry.Open())
            await output.WriteAsync("{}"u8.ToArray());
    }
    await ExpectPluginException(
        () => verifier.InspectAsync(unexpectedRootPath),
        "Unexpected non-payload root entries must be rejected before signature verification.");

    var incompatiblePath = Path.Combine(root, "incompatible.posplug");
    var incompatibleManifest = CreateManifest(pluginId: "com.example.incompatible") with
    {
        MinimumHostApiVersion = "2.0.0",
        MaximumHostApiVersion = "3.0.0"
    };
    await CreateSignedPackageAsync(incompatiblePath, incompatibleManifest, signingKey, keyId);
    await ExpectPluginException(
        () => verifier.InspectAsync(incompatiblePath),
        "Plugins requiring a newer host API must be rejected.");

    var traversalPath = Path.Combine(root, "traversal.posplug");
    using (var stream = new FileStream(traversalPath, FileMode.CreateNew))
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
    {
        var manifest = archive.CreateEntry("manifest.json");
        await using (var output = manifest.Open())
            await JsonSerializer.SerializeAsync(output, CreateManifest(), PluginJsonOptions());
        var signature = archive.CreateEntry("signature.json");
        await using (var output = signature.Open())
            await JsonSerializer.SerializeAsync(output, new PluginPackageSignature(keyId, PluginPackageLimits.SignatureAlgorithm, "AA=="), PluginJsonOptions());
        var traversal = archive.CreateEntry("../escape.txt");
        await using (var output = traversal.Open())
            await output.WriteAsync("unsafe"u8.ToArray());
    }
    await ExpectPluginException(
        () => verifier.InspectAsync(traversalPath),
        "Package path traversal must be rejected before extraction.");

    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        try
        {
            await store.InstallAsync(packagePath, cancelled.Token);
            throw new InvalidOperationException("Cancelled installation must not succeed.");
        }
        catch (OperationCanceledException)
        {
            Require((await store.ListInstalledAsync()).Count == 0, "Cancelled installation must leave no active installed package.");
        }
    }

    Console.WriteLine("PASS: signed package inspection, RSA-PSS signature verification, manifest validation and host compatibility.");
    Console.WriteLine("PASS: safe archive paths, duplicate checks, install staging, disabled-by-default state, inventory and uninstall.");
    Console.WriteLine("PASS: tamper detection, untrusted signer, missing dependency, invalid permission, host incompatibility and cancellation.");
}
finally
{
    try { Directory.Delete(root, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}

sealed class MemoryTrustStore(IReadOnlyDictionary<string, string> keys) : IPluginTrustStore
{
    public bool TryGetTrustedPublicKey(string keyId, out string publicKeyPem) =>
        keys.TryGetValue(keyId, out publicKeyPem!);
}
