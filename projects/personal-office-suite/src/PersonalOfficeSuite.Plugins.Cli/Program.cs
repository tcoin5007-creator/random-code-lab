using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalOfficeSuite.Plugins;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        WriteIndented = true
    };

    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            PrintUsage();
            return 0;
        }

        try
        {
            switch (args[0])
            {
                case "inspect":
                {
                    RequirePositionals(args, 2);
                    var trustStore = new FilePluginTrustStore(RequiredOption(args, "--trust-store"));
                    var verifier = new PluginPackageVerifier(trustStore, RequiredOption(args, "--host-api-version"));
                    var result = await verifier.InspectAsync(args[1]).ConfigureAwait(false);
                    Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                    return 0;
                }
                case "install":
                {
                    RequirePositionals(args, 2);
                    var trustStore = new FilePluginTrustStore(RequiredOption(args, "--trust-store"));
                    var verifier = new PluginPackageVerifier(trustStore, RequiredOption(args, "--host-api-version"));
                    var store = new PluginPackageStore(RequiredOption(args, "--store"), verifier);
                    var receipt = await store.InstallAsync(args[1]).ConfigureAwait(false);
                    Console.WriteLine(JsonSerializer.Serialize(receipt, JsonOptions));
                    return 0;
                }
                case "list":
                {
                    RequirePositionals(args, 1);
                    var store = new PluginPackageStore(RequiredOption(args, "--store"));
                    var installed = await store.ListInstalledAsync().ConfigureAwait(false);
                    Console.WriteLine(JsonSerializer.Serialize(installed, JsonOptions));
                    return 0;
                }
                case "uninstall":
                {
                    RequirePositionals(args, 3);
                    var store = new PluginPackageStore(RequiredOption(args, "--store"));
                    await store.UninstallAsync(args[1], args[2]).ConfigureAwait(false);
                    Console.WriteLine(JsonSerializer.Serialize(
                        new { removed = true, pluginId = args[1], version = args[2] },
                        JsonOptions));
                    return 0;
                }
                case "keygen":
                {
                    RequirePositionals(args, 4);
                    var keyId = RequiredOption(args, "--key-id");
                    if (!PluginKeyIdIsValid(keyId))
                        throw new CommandUsageException("Key ID must be 3–128 characters and contain only letters, numbers, dot, underscore or hyphen.");
                    var privatePath = Path.GetFullPath(args[1]);
                    var publicPath = Path.GetFullPath(args[2]);
                    var trustPath = Path.GetFullPath(args[3]);
                    if (new[] { privatePath, publicPath, trustPath }.Distinct(
                        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).Count() != 3)
                        throw new CommandUsageException("Private key, public key and trust-store paths must be different.");
                    if (new[] { privatePath, publicPath, trustPath }.Any(File.Exists))
                        throw new CommandUsageException("Key generation never overwrites existing files.");

                    var createdPaths = new List<string>();
                    try
                    {
                        using var rsa = RSA.Create(3072);
                        var privatePem = rsa.ExportPkcs8PrivateKeyPem();
                        var publicPem = rsa.ExportSubjectPublicKeyInfoPem();
                        var trustJson = JsonSerializer.Serialize(
                            new Dictionary<string, string> { [keyId] = publicPem },
                            JsonOptions);

                        WriteNewFile(privatePath, privatePem);
                        createdPaths.Add(privatePath);
                        if (!OperatingSystem.IsWindows())
                            File.SetUnixFileMode(privatePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);

                        WriteNewFile(publicPath, publicPem);
                        createdPaths.Add(publicPath);
                        WriteNewFile(trustPath, trustJson);
                        createdPaths.Add(trustPath);

                        Console.WriteLine(JsonSerializer.Serialize(new
                        {
                            created = true,
                            keyId,
                            algorithm = PluginPackageLimits.SignatureAlgorithm,
                            privateKeyPath = privatePath,
                            publicKeyPath = publicPath,
                            trustStorePath = trustPath,
                            privateKeyPermissions = OperatingSystem.IsWindows()
                                ? "platform ACL; restrict to the release operator"
                                : "owner read/write only (0600)"
                        }, JsonOptions));
                        return 0;
                    }
                    catch
                    {
                        foreach (var createdPath in createdPaths)
                        {
                            try { File.Delete(createdPath); }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                        }

                        throw;
                    }
                }
                case "pack":
                {
                    RequirePositionals(args, 3);
                    var privateKeyPath = Path.GetFullPath(RequiredOption(args, "--private-key"));
                    var keyInfo = new FileInfo(privateKeyPath);
                    if (!keyInfo.Exists || keyInfo.Length is <= 0 or > 16 * 1024)
                        throw new CommandUsageException("Private PEM key file must exist and be at most 16 KiB.");

                    var pem = await File.ReadAllTextAsync(privateKeyPath).ConfigureAwait(false);
                    using var rsa = RSA.Create();
                    rsa.ImportFromPem(pem);

                    var trustStore = new FilePluginTrustStore(RequiredOption(args, "--trust-store"));
                    var verifier = new PluginPackageVerifier(trustStore, RequiredOption(args, "--host-api-version"));
                    var builder = new PluginPackageBuilder(verifier);
                    var inspection = await builder.BuildAsync(
                        args[1],
                        args[2],
                        RequiredOption(args, "--key-id"),
                        rsa).ConfigureAwait(false);

                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        created = true,
                        package = Path.GetFullPath(args[2]),
                        inspection
                    }, JsonOptions));
                    return 0;
                }
                case "sign":
                {
                    RequirePositionals(args, 2);
                    var privateKeyPath = Path.GetFullPath(RequiredOption(args, "--private-key"));
                    var keyInfo = new FileInfo(privateKeyPath);
                    if (!keyInfo.Exists || keyInfo.Length is <= 0 or > 16 * 1024)
                        throw new CommandUsageException("Private PEM key file must exist and be at most 16 KiB.");

                    var pem = await File.ReadAllTextAsync(privateKeyPath).ConfigureAwait(false);
                    using var rsa = RSA.Create();
                    rsa.ImportFromPem(pem);
                    await PluginPackageSigner.SignAsync(
                        args[1],
                        RequiredOption(args, "--key-id"),
                        rsa).ConfigureAwait(false);
                    Console.WriteLine(JsonSerializer.Serialize(
                        new { signed = true, package = Path.GetFullPath(args[1]), keyId = RequiredOption(args, "--key-id") },
                        JsonOptions));
                    return 0;
                }
                default:
                    throw new CommandUsageException($"Unknown command '{args[0]}'.");
            }
        }
        catch (CommandUsageException exception)
        {
            Console.Error.WriteLine("Usage error: " + exception.Message);
            Console.Error.WriteLine();
            PrintUsage(Console.Error);
            return 2;
        }
        catch (PluginPackageException exception)
        {
            Console.Error.WriteLine("Plugin package error: " + exception.Message);
            return 3;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Operation cancelled.");
            return 130;
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or CryptographicException
            or JsonException
            or ArgumentException)
        {
            Console.Error.WriteLine("Plugin command failed: " + exception.Message);
            return 4;
        }
    }

    private static bool PluginKeyIdIsValid(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length is >= 3 and <= 128
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character)
            || character is '.' or '_' or '-');

    private static void WriteNewFile(string path, string content)
    {
        var directory = Path.GetDirectoryName(path)
            ?? throw new CommandUsageException("Output file path must include a valid directory.");
        Directory.CreateDirectory(directory);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
        writer.Flush();
        stream.Flush(flushToDisk: true);
    }

    private static void RequirePositionals(string[] args, int expectedCount)
    {
        var positionals = args.TakeWhile(argument => !argument.StartsWith("--", StringComparison.Ordinal)).Count();
        if (positionals != expectedCount)
            throw new CommandUsageException($"Command '{args[0]}' expects {expectedCount - 1} positional argument(s).");
    }

    private static string RequiredOption(string[] args, string name, bool optional = false)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], name, StringComparison.Ordinal))
            {
                var value = args[index + 1];
                if (value.StartsWith("--", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(value))
                    throw new CommandUsageException($"Option {name} requires a value.");
                return value;
            }
        }

        if (optional) return string.Empty;
        throw new CommandUsageException($"Required option {name} is missing.");
    }

    private static void PrintUsage(TextWriter? writer = null)
    {
        writer ??= Console.Out;
        writer.WriteLine("Personal Office Suite plugin package manager");
        writer.WriteLine();
        writer.WriteLine("Commands:");
        writer.WriteLine("  pos-plugin keygen <private.pem> <public.pem> <trust.json> --key-id <key-id>");
        writer.WriteLine("  pos-plugin pack <plugin-directory> <output.posplug> --private-key <private.pem> --key-id <id> --trust-store <trust.json> --host-api-version <version>");
        writer.WriteLine("  pos-plugin inspect <package.posplug> --trust-store <trust.json> --host-api-version <version>");
        writer.WriteLine("  pos-plugin sign <package.posplug> --private-key <private.pem> --key-id <key-id>");
        writer.WriteLine("  pos-plugin install <package.posplug> --store <directory> --trust-store <trust.json> --host-api-version <version>");
        writer.WriteLine("  pos-plugin list --store <directory>");
        writer.WriteLine("  pos-plugin uninstall <plugin-id> <version> --store <directory>");
        writer.WriteLine();
        writer.WriteLine("All installed packages remain disabled until a sandboxed runtime and permission broker are available.");
    }

    private sealed class CommandUsageException(string message) : Exception(message);
}
