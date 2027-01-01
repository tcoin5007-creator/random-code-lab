namespace PersonalOfficeSuite.Core;

/// <summary>
/// Read-only registry for the six approved product engines.
/// Lifecycle states describe the verified implementation slices only; they do not imply
/// that a product engine is feature-complete or compatible with every Office release.
/// </summary>
public static class EngineRegistry
{
    private static readonly IReadOnlyList<EngineDescriptor> Engines =
        Array.AsReadOnly<EngineDescriptor>(
        [
            new("word", "Word Engine", "partial", "0.1", "Initial DOCX create/read/append slice; full engine remains in progress."),
            new("excel", "Excel Engine", "partial", "0.1", "Initial XLSX workbook/cell package slice; calculation and full engine remain in progress."),
            new("powerpoint", "PowerPoint Engine", "partial", "0.1", "Initial native PPTX package and text-only slide lifecycle slice; full presentation engine remains in progress."),
            new("outlook", "Outlook Engine", "planned", "0.1", "Email, calendar, contacts and tasks."),
            new("onenote", "OneNote Engine", "planned", "0.1", "Notebook and free-form note management."),
            new("access", "Access Engine", "planned", "0.1", "Relational data, queries, forms and reports.")
        ]);

    public static IReadOnlyList<EngineDescriptor> GetAll() => Engines;
}
