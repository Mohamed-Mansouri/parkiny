using System.Globalization;

namespace Parkiny.Shared.Bookings;

/// <summary>
/// Tunisia local time (004 research.md R4, D6). Bookings are stored in UTC; the API takes and returns
/// Tunisia wall times. Conversions go through the <c>Africa/Tunis</c> zone (UTC+1 today, no daylight
/// saving), so the code stays right if the rule ever changes. Conversions run on the server; the client
/// only shows the strings it gets.
/// </summary>
public static class TunisTime
{
    /// <summary>Format of local times in the API: <c>2026-12-20T23:00</c>.</summary>
    public const string LocalFormat = "yyyy-MM-dd'T'HH:mm";

    /// <summary>Format of dates in the API: <c>2026-12-20</c>.</summary>
    public const string DateFormat = "yyyy-MM-dd";

    private static readonly Lazy<TimeZoneInfo> Zone = new(FindZone);

    /// <summary>The <c>Africa/Tunis</c> zone (Windows id <c>W. Central Africa Standard Time</c> as fallback).</summary>
    public static TimeZoneInfo TimeZone => Zone.Value;

    /// <summary>A Tunisia wall time (kind ignored) → the UTC instant (kind <see cref="DateTimeKind.Utc"/>).</summary>
    public static DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZone);

    /// <summary>A UTC instant → the Tunisia wall time (kind <see cref="DateTimeKind.Unspecified"/>).</summary>
    public static DateTime ToLocal(DateTime utc) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone), DateTimeKind.Unspecified);

    /// <summary>"Now" in Tunisia, from the server's clock.</summary>
    public static DateTime LocalNow(TimeProvider time) => ToLocal(time.GetUtcNow().UtcDateTime);

    /// <summary>A local day (midnight to midnight) as a UTC range [from, to).</summary>
    public static (DateTime FromUtc, DateTime ToUtc) DayToUtc(DateOnly day) =>
        (ToUtc(day.ToDateTime(TimeOnly.MinValue)), ToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue)));

    /// <summary><c>yyyy-MM-ddTHH:mm</c> of a local time.</summary>
    public static string Format(DateTime local) => local.ToString(LocalFormat, CultureInfo.InvariantCulture);

    /// <summary>The local string of a UTC instant.</summary>
    public static string FormatUtc(DateTime utc) => Format(ToLocal(utc));

    /// <summary>A date written <c>yyyy-MM-dd</c>; null otherwise.</summary>
    public static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value?.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "Africa/Tunis", "W. Central Africa Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        // Last resort: Tunisia's current rule.
        return TimeZoneInfo.CreateCustomTimeZone("Africa/Tunis", TimeSpan.FromHours(1), "Tunisia", "Tunisia");
    }
}
