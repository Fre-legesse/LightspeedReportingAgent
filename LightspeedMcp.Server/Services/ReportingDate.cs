using System.Globalization;

namespace LightspeedMcp.Server.Services;

public static class ReportingDate
{
    public static TimeZoneInfo Eastern { get; } = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    public static (DateTimeOffset Start, DateTimeOffset End) UtcBounds(DateOnly date) =>
        (new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), Eastern)),
         new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.AddDays(1).ToDateTime(TimeOnly.MinValue), Eastern)));

    public static bool TryParse(string? input, DateTimeOffset now, out DateOnly date) =>
        DateOnly.TryParseExact(input, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        && date >= new DateOnly(2020, 1, 1)
        && date <= DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Eastern).DateTime);
}
