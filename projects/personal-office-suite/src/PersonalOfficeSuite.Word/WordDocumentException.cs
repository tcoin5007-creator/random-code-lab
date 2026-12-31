namespace PersonalOfficeSuite.Word;

/// <summary>
/// Represents a rejected or failed Word Engine document operation.
/// </summary>
public sealed class WordDocumentException : Exception
{
    public WordDocumentException(string message)
        : base(message)
    {
    }

    public WordDocumentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
