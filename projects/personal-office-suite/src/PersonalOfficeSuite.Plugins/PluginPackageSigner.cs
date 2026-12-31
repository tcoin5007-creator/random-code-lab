using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace PersonalOfficeSuite.Plugins;

/// <summary>
/// Offline package-signing helper for the build/release pipeline. The host only receives
/// public trust anchors; private signing keys must remain outside the plugin store and repo.
/// </summary>
public static class PluginPackageSigner
{
    public static async Task SignAsync(
        string packagePath,
        string keyId,
        RSA privateKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        if (!PluginValidation.IsKeyId(keyId))
            throw new PluginPackageException("Plugin signing key ID is invalid.");
        if (privateKey.KeySize is < 2048 or > 8192)
            throw new PluginPackageException("Plugin signing keys must be 2,048–8,192 bits.");

        var fullPath = Path.GetFullPath(packagePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists || info.Length <= 0 || info.Length > PluginPackageLimits.MaximumPackageBytes)
            throw new PluginPackageException("Plugin package is missing or exceeds 64 MiB.");

        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new PluginPackageException("Plugin package destination directory is invalid.");
        var temporaryPath = Path.Combine(
            directory,
            "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".signing.tmp");

        try
        {
            File.Copy(fullPath, temporaryPath, overwrite: false);
            cancellationToken.ThrowIfCancellationRequested();

            var placeholder = new PluginPackageSignature(
                keyId,
                PluginPackageLimits.SignatureAlgorithm,
                Convert.ToBase64String(new byte[privateKey.KeySize / 8]));

            using (var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Update))
            {
                var signatureEntries = archive.Entries
                    .Where(entry => string.Equals(entry.FullName, "signature.json", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (signatureEntries.Length > 1)
                    throw new PluginPackageException("Package contains duplicate signature entries.");
                foreach (var entry in signatureEntries)
                    entry.Delete();

                var signatureEntry = archive.CreateEntry("signature.json", CompressionLevel.Optimal);
                await using var stream = signatureEntry.Open();
                await JsonSerializer.SerializeAsync(
                    stream, placeholder, PluginJson.Options, cancellationToken).ConfigureAwait(false);
            }

            var digest = await PluginPackageDigest.ComputeAsync(temporaryPath, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var signatureBytes = privateKey.SignHash(
                digest,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pss);
            var signedDescriptor = placeholder with
            {
                SignatureBase64 = Convert.ToBase64String(signatureBytes)
            };

            using (var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Update))
            {
                var signatureEntry = archive.Entries.Single(entry =>
                    string.Equals(entry.FullName, "signature.json", StringComparison.Ordinal));
                signatureEntry.Delete();
                var replacement = archive.CreateEntry("signature.json", CompressionLevel.Optimal);
                await using var stream = replacement.Open();
                await JsonSerializer.SerializeAsync(
                    stream, signedDescriptor, PluginJson.Options, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        catch (PluginPackageException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (
            exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or CryptographicException
            or JsonException
            or ArgumentException)
        {
            throw new PluginPackageException("Plugin package signing failed; the original package was not replaced.", exception);
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
