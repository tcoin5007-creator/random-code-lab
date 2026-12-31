namespace PersonalOfficeSuite.Core;

/// <summary>
/// Read-only registry for the six approved product engines.
/// All engines intentionally remain marked as planned until independently
/// implemented and verified against their feature catalogs.
/// </summary>
public static class EngineRegistry
{
    private static readonly IReadOnlyList<EngineDescriptor> Engines =
        Array.AsReadOnly<EngineDescriptor>(
        [
            new("word", "Word Engine", "partial", "0.1", "Initial DOCX create/read/append slice; full engine remains in progress."),
            new("excel", "Excel Engine", "partial", "0.1", "Initial XLSX workbook/cell package slice; calculation and full engine remain in progress."),
            new("powerpoint", "PowerPoint Engine", "planned", "0.1", "Slide authoring and presentation."),
            new("outlook", "Outlook Engine", "planned", "0.1", "Email, calendar, contacts and tasks."),
            new("onenote", "OneNote Engine", "planned", "0.1", "Notebook and free-form note management."),
            new("access", "Access Engine", "planned", "0.1", "Relational data, queries, forms and reports.")
        ]);

    public static IReadOnlyList<EngineDescriptor> GetAll() => Engines;
}
