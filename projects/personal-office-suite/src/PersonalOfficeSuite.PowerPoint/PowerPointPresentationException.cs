namespace PersonalOfficeSuite.PowerPoint;

/// <summary>
/// Represents a rejected or failed presentation package operation.
/// </summary>
public sealed class PowerPointPresentationException : Exception
{
    public PowerPointPresentationException(string message)
        : base(message)
    {
    }

    public PowerPointPresentationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
