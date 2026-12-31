using System.Security.Cryptography;
using System.Text.Json;
using PersonalOfficeSuite.Plugins;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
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
                    var store = new PluginPackageStore(
                        RequiredOption(args, "--store", optional: true) ?? Path.Combine(Path.GetTempPath(), "pos-plugin-inspect"),
                        verifier);
                    var result = await store.InspectAsync(args[1]).ConfigureAwait(false);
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
