using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace PersonalOfficeSuite.Identity;

/// <summary>
/// Stores UTC instants as integer ticks so SQLite can compare and sort timestamps
/// deterministically instead of relying on provider-specific DateTimeOffset ordering.
/// </summary>
public sealed class UtcDateTimeOffsetToTicksConverter()
    : ValueConverter<DateTimeOffset, long>(
        value => value.UtcDateTime.Ticks,
        ticks => new DateTimeOffset(ticks, TimeSpan.Zero))
{
}

public sealed class NullableUtcDateTimeOffsetToTicksConverter()
    : ValueConverter<DateTimeOffset?, long?>(
        value => value.HasValue ? value.Value.UtcDateTime.Ticks : null,
        ticks => ticks.HasValue ? new DateTimeOffset(ticks.Value, TimeSpan.Zero) : null)
{
}
