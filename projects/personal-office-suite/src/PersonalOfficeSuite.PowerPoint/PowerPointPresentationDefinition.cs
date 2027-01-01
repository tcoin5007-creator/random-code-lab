namespace PersonalOfficeSuite.PowerPoint;

/// <summary>
/// Describes a presentation containing one or more slides.
/// This contract intentionally models text-only first-slice content.
/// </summary>
public sealed record PowerPointPresentationDefinition(
    string Title,
    IReadOnlyList<PowerPointSlideDefinition> Slides);

/// <summary>
/// Describes one slide and its ordered body paragraphs.
/// </summary>
public sealed record PowerPointSlideDefinition(
    string Title,
    IReadOnlyList<string> BodyParagraphs);

/// <summary>
/// Read-only information returned from a saved PPTX package.
/// </summary>
public sealed record PowerPointSlideInfo(
    int Index,
    string Title,
    IReadOnlyList<string> BodyParagraphs);

/// <summary>
/// Summarizes the current supported presentation package profile.
/// </summary>
public sealed record PowerPointPresentationInfo(
    string Title,
    int SlideCount,
    long SlideWidthEmu,
    long SlideHeightEmu,
    IReadOnlyList<PowerPointSlideInfo> Slides);
