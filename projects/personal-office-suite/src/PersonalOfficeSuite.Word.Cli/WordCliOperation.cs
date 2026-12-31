using PersonalOfficeSuite.Word;

namespace PersonalOfficeSuite.Word.Cli;

/// <summary>
/// A bounded, JSON-serializable local automation request for one Word Engine operation.
/// Unused properties are omitted; the operation name selects the required payload fields.
/// </summary>
public sealed record WordCliOperation
{
    public required string Operation { get; init; }
    public string? Text { get; init; }
    public string? Find { get; init; }
    public string? Replacement { get; init; }
    public string? Author { get; init; }
    public string? Initials { get; init; }
    public string? Url { get; init; }
    public string? BookmarkName { get; init; }
    public string? ImagePath { get; init; }
    public string? AltText { get; init; }
    public double? WidthInches { get; init; }
    public double? HeightInches { get; init; }
    public WordRichParagraph? Paragraph { get; init; }
    public WordTableDefinition? Table { get; init; }
    public WordPageLayout? PageLayout { get; init; }
    public string? HeaderText { get; init; }
    public string? FooterText { get; init; }
    public bool IncludePageNumber { get; init; }
    public DateTimeOffset? Timestamp { get; init; }
}
