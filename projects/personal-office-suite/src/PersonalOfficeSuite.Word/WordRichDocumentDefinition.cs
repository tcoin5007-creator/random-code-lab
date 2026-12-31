namespace PersonalOfficeSuite.Word;

public sealed record WordRichDocumentDefinition(
    string Title,
    IReadOnlyList<WordRichParagraph> Paragraphs,
    IReadOnlyList<WordTableDefinition>? Tables = null,
    WordPageLayout? PageLayout = null,
    string? HeaderText = null,
    string? FooterText = null,
    bool IncludePageNumber = false,
    bool IncludeTableOfContents = false,
    WordDocumentMetadata? Metadata = null);

public sealed record WordRichParagraph(
    string Text,
    string StyleId = "Normal",
    IReadOnlyList<WordRichRun>? Runs = null,
    WordParagraphAlignment Alignment = WordParagraphAlignment.Left,
    WordListKind ListKind = WordListKind.None,
    bool KeepWithNext = false,
    bool PageBreakBefore = false,
    int? OutlineLevel = null,
    int? SpacingBeforePoints = null,
    int? SpacingAfterPoints = null);

public sealed record WordRichRun(
    string Text,
    bool Bold = false,
    bool Italic = false,
    bool Underline = false,
    bool Strike = false,
    bool Superscript = false,
    bool Subscript = false,
    string? FontFamily = null,
    double? FontSizePoints = null,
    string? ColorHex = null,
    string? Highlight = null,
    string? HyperlinkUrl = null);

public sealed record WordTableDefinition(
    IReadOnlyList<WordTableRow> Rows,
    bool FirstRowIsHeader = true,
    string? StyleId = null,
    IReadOnlyList<int>? ColumnWidthsTwips = null);

public sealed record WordTableRow(IReadOnlyList<string> Cells);

public sealed record WordPageLayout(
    double WidthInches = 8.5,
    double HeightInches = 11,
    double TopMarginInches = 1,
    double RightMarginInches = 1,
    double BottomMarginInches = 1,
    double LeftMarginInches = 1,
    bool Landscape = false);

public sealed record WordDocumentMetadata(
    string? Subject = null,
    string? Author = null,
    string? Keywords = null,
    string? Description = null);

public enum WordParagraphAlignment
{
    Left,
    Center,
    Right,
    Justify
}

public enum WordListKind
{
    None,
    Bullet,
    Numbered
}

public sealed record WordDocumentInspection(
    string MainPartContentType,
    IReadOnlyList<string> Paragraphs,
    int TableCount,
    int HyperlinkCount,
    int BookmarkCount,
    int CommentCount,
    int FootnoteCount,
    int EndnoteCount,
    int ImageCount,
    int HeaderPartCount,
    int FooterPartCount,
    int InsertedRevisionCount,
    int DeletedRevisionCount,
    bool HasTableOfContents);
