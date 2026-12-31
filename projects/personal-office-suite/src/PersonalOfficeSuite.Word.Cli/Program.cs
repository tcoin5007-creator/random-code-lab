using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalOfficeSuite.Word;
using PersonalOfficeSuite.Word.Cli;

return await WordCli.RunAsync(args);

internal static class WordCli
{
    private const long MaximumDefinitionFileBytes = 16L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        MaxDepth = 32,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            PrintHelp();
            return 0;
        }

        var service = new WordDocumentService();
        var richService = new WordRichDocumentService();

        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "create":
                    return await CreateAsync(service, args);
                case "rich-create":
                    return await RichCreateAsync(richService, args);
                case "read":
                    return Read(service, args);
                case "inspect":
                    return Inspect(richService, args);
                case "append":
                    return Append(service, args);
                case "apply":
                    return await ApplyAsync(richService, args);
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
            Console.Error.WriteLine($"Invalid operation JSON: {exception.Message}");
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

        var definition = await ReadJsonFileAsync<WordDocumentDefinition>(args[1]);
        service.Create(Path.GetFullPath(args[2]), definition, overwrite: args.Length == 4);
        Console.WriteLine($"Created DOCX: {Path.GetFullPath(args[2])}");
        return 0;
    }

    private static async Task<int> RichCreateAsync(WordRichDocumentService service, string[] args)
    {
        if (args.Length is < 3 or > 4 || (args.Length == 4 && args[3] != "--overwrite"))
        {
            Console.Error.WriteLine("Invalid rich-create arguments.");
            PrintHelp();
            return 2;
        }

        var definition = await ReadJsonFileAsync<WordRichDocumentDefinition>(args[1]);
        service.Create(Path.GetFullPath(args[2]), definition, overwrite: args.Length == 4);
        Console.WriteLine($"Created rich DOCX: {Path.GetFullPath(args[2])}");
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

    private static int Inspect(WordRichDocumentService service, string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Invalid inspect arguments.");
            PrintHelp();
            return 2;
        }

        var inspection = service.Inspect(Path.GetFullPath(args[1]));
        Console.WriteLine(JsonSerializer.Serialize(inspection, JsonOptions));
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

    private static async Task<int> ApplyAsync(WordRichDocumentService service, string[] args)
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("Invalid apply arguments.");
            PrintHelp();
            return 2;
        }

        var documentPath = Path.GetFullPath(args[1]);
        var request = await ReadJsonFileAsync<WordCliOperation>(args[2]);

        switch (request.Operation.Trim().ToLowerInvariant())
        {
            case "append-paragraph":
                service.AppendParagraph(
                    documentPath,
                    request.Paragraph ?? throw new JsonException("paragraph is required."));
                Console.WriteLine("Appended rich paragraph.");
                break;

            case "append-table":
                service.AppendTable(
                    documentPath,
                    request.Table ?? throw new JsonException("table is required."));
                Console.WriteLine("Appended table.");
                break;

            case "page-break":
                service.InsertPageBreak(documentPath);
                Console.WriteLine("Inserted page break.");
                break;

            case "page-layout":
                service.UpdatePageLayout(
                    documentPath,
                    request.PageLayout ?? throw new JsonException("pageLayout is required."));
                Console.WriteLine("Updated page layout.");
                break;

            case "set-header":
                service.SetDefaultHeader(documentPath, request.HeaderText);
                Console.WriteLine("Updated default header.");
                break;

            case "set-footer":
                service.SetDefaultFooter(documentPath, request.FooterText, request.IncludePageNumber);
                Console.WriteLine("Updated default footer.");
                break;

            case "comment":
                service.AddCommentToFirstParagraph(
                    documentPath,
                    request.Author ?? throw new JsonException("author is required."),
                    request.Initials ?? string.Empty,
                    request.Text ?? throw new JsonException("text is required."));
                Console.WriteLine("Added comment.");
                break;

            case "footnote":
                service.AddFootnoteToFirstParagraph(
                    documentPath,
                    request.Text ?? throw new JsonException("text is required."));
                Console.WriteLine("Added footnote.");
                break;

            case "endnote":
                service.AddEndnoteToFirstParagraph(
                    documentPath,
                    request.Text ?? throw new JsonException("text is required."));
                Console.WriteLine("Added endnote.");
                break;

            case "replace":
                var replaced = service.ReplaceText(
                    documentPath,
                    request.Find ?? throw new JsonException("find is required."),
                    request.Replacement ?? throw new JsonException("replacement is required."));
                Console.WriteLine($"Replaced {replaced} occurrence(s).");
                break;

            case "tracked-insert":
                service.AddTrackedInsertionToFirstParagraph(
                    documentPath,
                    request.Text ?? throw new JsonException("text is required."),
                    request.Author ?? "Personal Office Suite",
                    request.Timestamp);
                Console.WriteLine("Added tracked insertion.");
                break;

            case "tracked-replace":
                var tracked = service.ReplaceFirstTextWithTrackedChanges(
                    documentPath,
                    request.Find ?? throw new JsonException("find is required."),
                    request.Replacement ?? throw new JsonException("replacement is required."),
                    request.Author ?? "Personal Office Suite",
                    request.Timestamp);
                if (!tracked)
                {
                    Console.WriteLine("No matching text was found.");
                    return 8;
                }
                Console.WriteLine("Added tracked replacement.");
                break;

            case "accept-changes":
                Console.WriteLine($"Accepted {service.AcceptAllTrackedChanges(documentPath)} tracked change(s).");
                break;

            case "reject-changes":
                Console.WriteLine($"Rejected {service.RejectAllTrackedChanges(documentPath)} tracked change(s).");
                break;

            case "bookmark":
                service.AddBookmarkToFirstParagraph(
                    documentPath,
                    request.BookmarkName ?? throw new JsonException("bookmarkName is required."));
                Console.WriteLine("Added bookmark.");
                break;

            case "hyperlink":
                service.AddExternalHyperlinkToFirstParagraph(
                    documentPath,
                    request.Text ?? throw new JsonException("text is required."),
                    request.Url ?? throw new JsonException("url is required."));
                Console.WriteLine("Added external hyperlink.");
                break;

            case "image":
                service.AddImageToFirstParagraph(
                    documentPath,
                    request.ImagePath ?? throw new JsonException("imagePath is required."),
                    request.AltText ?? throw new JsonException("altText is required."),
                    request.WidthInches ?? throw new JsonException("widthInches is required."),
                    request.HeightInches ?? throw new JsonException("heightInches is required."));
                Console.WriteLine("Added inline image.");
                break;

            default:
                Console.Error.WriteLine($"Unsupported operation: {request.Operation}");
                return 2;
        }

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

    private static async Task<T> ReadJsonFileAsync<T>(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var file = new FileInfo(fullPath);
        if (!file.Exists)
        {
            throw new FileNotFoundException("The JSON input file does not exist.", fullPath);
        }

        if (file.Length <= 0 || file.Length > MaximumDefinitionFileBytes)
        {
            throw new WordDocumentException(
                $"The JSON input must be between 1 byte and {MaximumDefinitionFileBytes} bytes.");
        }

        var json = await File.ReadAllTextAsync(fullPath);
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new JsonException("The JSON input cannot be null.");
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            Personal Office Suite — Word Engine DOCX CLI

            Core commands:
              pos-word create <definition.json> <output.docx> [--overwrite]
              pos-word rich-create <rich-definition.json> <output.docx> [--overwrite]
              pos-word read <document.docx>
              pos-word inspect <document.docx>
              pos-word append <document.docx> <text> [--bold] [--italic]
              pos-word validate <document.docx>

            Rich mutation:
              pos-word apply <document.docx> <operation.json>

            Supported JSON operation names:
              append-paragraph, append-table, page-break, page-layout,
              set-header, set-footer, comment, footnote, endnote, replace,
              tracked-insert, tracked-replace, accept-changes, reject-changes,
              bookmark, hyperlink, image

            The operation JSON accepts only documented fields for the selected
            operation. Image paths are local file paths; PNG and JPEG are accepted.
            Macro-enabled DOCM and legacy DOC files are not accepted. Imported
            macros and external hyperlinks are never executed or fetched.

            Sensitive document text should be placed in JSON files with restrictive
            permissions rather than command-line arguments on multi-user systems.
            """);
    }
}
