using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LeaseLedger.Infrastructure.Persistence;

/// <summary>Stores <see cref="DateTimeOffset"/> as a UTC <see cref="DateTime"/>; offsets are normalised to UTC.</summary>
internal sealed class UtcDateTimeOffsetConverter()
    : ValueConverter<DateTimeOffset, DateTime>(
        value => value.UtcDateTime,
        value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));
