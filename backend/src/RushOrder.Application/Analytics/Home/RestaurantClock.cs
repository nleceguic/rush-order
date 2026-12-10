using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Analytics.Home;

public enum ServicePeriod { Closed, Lunch, Dinner }

/// <summary>The restaurant's own calendar: "today" and the service under way are read on its
/// clock, not the server's, so a figure means the same at 00:30 in Madrid as on a UTC server.</summary>
public sealed class RestaurantClock
{
    // The restaurant only records when it opens and closes, not when lunch ends, so the split
    // between the two services is the usual Spanish one.
    private static readonly TimeOnly LunchStartsAt = new(5, 0);
    private static readonly TimeOnly DefaultDinnerStartsAt = new(17, 0);

    private const int BaselineDays = 28;

    private readonly TimeZoneInfo _zone;

    public DateTimeOffset UtcNow { get; }
    public DateTimeOffset LocalNow { get; }
    public DateOnly Today => DateOnly.FromDateTime(LocalNow.DateTime);

    private RestaurantClock(TimeZoneInfo zone, DateTimeOffset utcNow)
    {
        _zone = zone;
        UtcNow = utcNow.ToUniversalTime();
        LocalNow = TimeZoneInfo.ConvertTime(UtcNow, zone);
    }

    public static RestaurantClock For(Restaurant restaurant, DateTimeOffset utcNow) => For(restaurant.Timezone, utcNow);

    public static RestaurantClock For(string timezone, DateTimeOffset utcNow) => new(FindZone(timezone), utcNow);

    /// <summary>When the given local day starts, as a UTC instant. Daylight saving changes make
    /// some days 23 or 25 hours long, so days are never measured in fixed hours.</summary>
    public DateTimeOffset StartOf(DateOnly day) => ToUtc(day.ToDateTime(TimeOnly.MinValue));

    public (DateTimeOffset Start, DateTimeOffset End) TodayRange() => (StartOf(Today), StartOf(Today.AddDays(1)));

    /// <summary>Today so far; the same day last week up to the same time of day, so a lunchtime
    /// figure is not set against a whole evening; and the four weeks before today.</summary>
    public SalesWindows SalesWindows()
    {
        var (todayStart, todayEnd) = TodayRange();
        var lastWeek = Today.AddDays(-7);
        return new SalesWindows(
            todayStart, todayEnd,
            StartOf(lastWeek), ToUtc(lastWeek.ToDateTime(TimeOnly.FromDateTime(LocalNow.DateTime))),
            StartOf(Today.AddDays(-BaselineDays)), todayStart);
    }

    /// <summary>Closed outside the opening hours; otherwise lunch until dinner starts (17:00 when
    /// the restaurant has not said) and dinner after. A closing time at or before the opening time
    /// means the restaurant closes after midnight. Hours that cannot be read leave the restaurant
    /// open, rather than hiding the service.</summary>
    public ServicePeriod Service(string openingTime, string closingTime, string? dinnerStartsAt = null)
    {
        var dinner = TimeOnly.TryParse(dinnerStartsAt, out var starts) ? starts : DefaultDinnerStartsAt;
        var now = TimeOnly.FromDateTime(LocalNow.DateTime);
        if (TimeOnly.TryParse(openingTime, out var opens) && TimeOnly.TryParse(closingTime, out var closes)
            && !IsOpen(now, opens, closes))
            return ServicePeriod.Closed;

        return now >= LunchStartsAt && now < dinner ? ServicePeriod.Lunch : ServicePeriod.Dinner;
    }

    /// <summary>The hours of the day the restaurant is open for at least part of, in order; none
    /// when its hours cannot be read.</summary>
    public static IReadOnlyList<int> ServiceHours(string openingTime, string closingTime)
    {
        if (!TimeOnly.TryParse(openingTime, out var opens) || !TimeOnly.TryParse(closingTime, out var closes))
            return [];
        return Enumerable.Range(0, 24).Where(h => h == opens.Hour || IsOpen(new TimeOnly(h, 0), opens, closes)).ToList();
    }

    private static bool IsOpen(TimeOnly now, TimeOnly opens, TimeOnly closes) =>
        closes > opens ? now >= opens && now < closes : now >= opens || now < closes;

    private DateTimeOffset ToUtc(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // A wall-clock time skipped by the spring change does not exist; take the first instant after it.
        while (_zone.IsInvalidTime(unspecified)) unspecified = unspecified.AddMinutes(30);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(unspecified, _zone), TimeSpan.Zero);
    }

    private static TimeZoneInfo FindZone(string timezone) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var zone) ? zone : TimeZoneInfo.Utc;
}
