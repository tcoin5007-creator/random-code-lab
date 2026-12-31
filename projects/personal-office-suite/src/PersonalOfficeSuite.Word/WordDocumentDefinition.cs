namespace PersonalOfficeSuite.Word;

/// <summary>
/// Input model for the first Word Engine capability.
/// The current scope is text-only document authoring with explicit paragraph formatting.
/// </summary>
public sealed record WordDocumentDefinition(
    string Title,
    IReadOnlyList<WordParagraph> Paragraphs);

/// <summary>
/// A text paragraph in a newly created Word document.
/// </summary>
public sealed record WordParagraph(
    string Text,
    bool Bold = false,
    bool Italic = false);
