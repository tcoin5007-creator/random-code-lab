namespace PersonalOfficeSuite.Core;

/// <summary>
/// Read-only registry for the six approved product engines.
/// Lifecycle status describes verified bounded implementation slices; it never
/// implies complete compatibility with the corresponding Microsoft application.
/// </summary>
public static class EngineRegistry
{
    private static readonly IReadOnlyList<EngineDescriptor> Engines =
        Array.AsReadOnly<EngineDescriptor>(
        [
            new("word", "Word Engine", "partial", "0.1", "Verified rich DOCX authoring and inspection slices for controlled fixtures; broad document preservation, layout, rendering and editor capabilities remain in progress."),
            new("excel", "Excel Engine", "partial", "0.1", "Verified XLSX package, bounded formula kernel, worksheet/style/validation/table operations, AutoFilter metadata and native column/line charts across staged delivery branches; full spreadsheet semantics, filter execution, chart parity and UI remain in progress."),
            new("powerpoint", "PowerPoint Engine", "partial", "0.1", "Verified bounded PPTX creation, slide title/body text, inspection, append/remove and Open XML package-validation slice; arbitrary-deck editing, shapes, media, charts, layout authoring, transitions, rendering and interchange remain in progress."),
            new("outlook", "Outlook Engine", "partial", "0.1", "Verified bounded RFC 5322/MIME EML message creation, inspection, multipart alternatives and attachment round-trip; mailbox synchronization, provider connectors, calendar, contacts, tasks, rules and UI remain in progress."),
            new("onenote", "OneNote Engine", "partial", "0.1", "Verified native .posnote notebook package slice with sections, pages, text/heading/ToDo blocks, bounded attachments, integrity hashes, atomic page mutations and ZIP safety; Microsoft .one/.onepkg compatibility, free-form canvas, ink, search, sync and UI remain in progress."),
            new("access", "Access Engine", "partial", "0.1", "Verified native .posdb SQLite-backed relational slice with typed table schema, primary/unique/foreign-key constraints, parameterized row writes, transactional rollback, paged reads and integrity checks; .accdb/.mdb, Access SQL parity, forms, reports and UI remain unsupported or in progress.")
        ]);

    public static IReadOnlyList<EngineDescriptor> GetAll() => Engines;
}
