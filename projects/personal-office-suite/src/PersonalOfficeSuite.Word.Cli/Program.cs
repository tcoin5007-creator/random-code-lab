using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalOfficeSuite.Word;

return await WordCli.RunAsync(args);

internal static class WordCli
{
    private const long MaximumDefinitionFileBytes = 16L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        MaxDepth = 32,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            PrintHelp();
            return 0;
        }

        var service = new WordDocumentService();

        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "create":
                    return await CreateAsync(service, args);
                case "read":
                    return Read(service, args);
                case "append":
                    return Append(service, args);
                case "validate":
                    return Validate(service, args);
                default:
                    Console.Error.WriteLine($"Unknown command: {args[0]}");
                    PrintHelp();
                    return 2;
            }
        }
        catch (WordDocumentException exception)
        {
            Console.Error.WriteLine($"DOCX operation rejected: {exception.Message}");
            return 3;
        }
        catch (JsonException exception)
        {
            Console.Error.WriteLine($"Invalid document definition JSON: {exception.Message}");
            return 4;
        }
        catch (IOException exception)
        {
            Console.Error.WriteLine($"File operation failed: {exception.Message}");
            return 5;
        }
        catch (UnauthorizedAccessException exception)
        {
            Console.Error.WriteLine($"Access denied: {exception.Message}");
            return 6;
        }
        catch (System.Security.SecurityException exception)
        {
            Console.Error.WriteLine($"Security policy denied the operation: {exception.Message}");
            return 6;
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine($"Invalid path or argument: {exception.Message}");
            return 2;
        }
        catch (NotSupportedException exception)
        {
            Console.Error.WriteLine($"Unsupported operation: {exception.Message}");
            return 2;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Unexpected Word CLI failure: {exception.Message}");
            return 1;
        }
    }

    private static async Task<int> CreateAsync(WordDocumentService service, string[] args)
    {
        if (args.Length is < 3 or > 4 || (args.Length == 4 && args[3] != "--overwrite"))
        {
            Console.Error.WriteLine("Invalid create arguments.");
            PrintHelp();
            return 2;
        }

        var definitionPath = Path.GetFullPath(args[1]);
        var definitionFile = new FileInfo(definitionPath);
        if (!definitionFile.Exists)
        {
            throw new FileNotFoundException("The document definition JSON file does not exist.", definitionPath);
        }

        if (definitionFile.Length <= 0 || definitionFile.Length > MaximumDefinitionFileBytes)
        {
            throw new WordDocumentException(
                $"The JSON definition must be between 1 byte and {MaximumDefinitionFileBytes} bytes.");
        }

        var outputPath = Path.GetFullPath(args[2]);
        var json = await File.ReadAllTextAsync(definitionPath);
        var definition = JsonSerializer.Deserialize<WordDocumentDefinition>(json, JsonOptions)
            ?? throw new JsonException("The document definition cannot be null.");

        service.Create(outputPath, definition, overwrite: args.Length == 4);
        Console.WriteLine($"Created DOCX: {outputPath}");
        return 0;
    }

    private static int Read(WordDocumentService service, string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Invalid read arguments.");
            PrintHelp();
            return 2;
        }

        var paragraphs = service.ReadParagraphs(Path.GetFullPath(args[1]));
        Console.WriteLine(JsonSerializer.Serialize(paragraphs, JsonOptions));
        return 0;
    }

    private static int Append(WordDocumentService service, string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Invalid append arguments.");
            PrintHelp();
            return 2;
        }

        var bold = args.Skip(3).Contains("--bold", StringComparer.Ordinal);
        var italic = args.Skip(3).Contains("--italic", StringComparer.Ordinal);
        var unknownOptions = args.Skip(3).Where(
            option => option is not "--bold" and not "--italic").ToArray();

        if (unknownOptions.Length > 0 || args.Skip(3).Distinct(StringComparer.Ordinal).Count() != args.Length - 3)
        {
            Console.Error.WriteLine("Unknown or duplicate append options.");
            return 2;
        }

        service.AppendParagraph(
            Path.GetFullPath(args[1]),
            new WordParagraph(args[2], Bold: bold, Italic: italic));

        Console.WriteLine("Appended paragraph.");
        return 0;
    }

    private static int Validate(WordDocumentService service, string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Invalid validate arguments.");
            PrintHelp();
            return 2;
        }

        var errors = service.ValidatePackage(Path.GetFullPath(args[1]));
        if (errors.Count == 0)
        {
            Console.WriteLine("DOCX package is valid for the Open XML SDK validator.");
            return 0;
        }

        Console.Error.WriteLine(JsonSerializer.Serialize(errors, JsonOptions));
        return 7;
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            Personal Office Suite — Word Engine DOCX CLI

            Usage:
              pos-word create <definition.json> <output.docx> [--overwrite]
              pos-word read <document.docx>
              pos-word append <document.docx> <text> [--bold] [--italic]
              pos-word validate <document.docx>
              pos-word help

            Definition JSON:
              {
                "title": "Example document",
                "paragraphs": [
                  { "text": "First paragraph" },
                  { "text": "Important paragraph", "bold": true }
                ]
              }

            Scope:
              DOCX only. Legacy DOC, macro-enabled DOCM and other formats are not
              accepted by this first capability. Imported macros are never executed.
            """);
    }
}
