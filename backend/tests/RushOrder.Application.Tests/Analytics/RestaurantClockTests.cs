using FluentAssertions;
using RushOrder.Application.Analytics.Home;

namespace RushOrder.Application.Tests.Analytics;

public sealed class RestaurantClockTests
{
    private const string Madrid = "Europe/Madrid";

    [Fact]
    public void Today_IsTheRestaurantsDay_NotTheServers()
    {
        // 23:30 UTC on 10 December is 00:30 on the 11th in Madrid.
        var clock = RestaurantClock.For(Madrid, new DateTimeOffset(2026, 12, 10, 23, 30, 0, TimeSpan.Zero));

        clock.Today.Should().Be(new DateOnly(2026, 12, 11));
        clock.TodayRange().Should().Be((
            new DateTimeOffset(2026, 12, 10, 23, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 11, 23, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void TodayRange_FollowsDaylightSaving()
    {
        // Clocks go forward at 02:00 on 28 March 2027: that day lasts 23 hours.
        var clock = RestaurantClock.For(Madrid, new DateTimeOffset(2027, 3, 28, 12, 0, 0, TimeSpan.Zero));

        var (start, end) = clock.TodayRange();

        start.Should().Be(new DateTimeOffset(2027, 3, 27, 23, 0, 0, TimeSpan.Zero));
        end.Should().Be(new DateTimeOffset(2027, 3, 28, 22, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void SalesWindows_CompareWithLastWeekUpToTheSameTimeOfDay_AndTheFourWeeksBefore()
    {
        // 19:42 in Madrid on Thursday 10 December.
        var clock = RestaurantClock.For(Madrid, new DateTimeOffset(2026, 12, 10, 18, 42, 0, TimeSpan.Zero));

        var windows = clock.SalesWindows();

        windows.TodayStart.Should().Be(new DateTimeOffset(2026, 12, 9, 23, 0, 0, TimeSpan.Zero));
        windows.TodayEnd.Should().Be(new DateTimeOffset(2026, 12, 10, 23, 0, 0, TimeSpan.Zero));
        windows.LastWeekStart.Should().Be(new DateTimeOffset(2026, 12, 2, 23, 0, 0, TimeSpan.Zero));
        windows.LastWeekEnd.Should().Be(new DateTimeOffset(2026, 12, 3, 18, 42, 0, TimeSpan.Zero));
        windows.BaselineStart.Should().Be(new DateTimeOffset(2026, 11, 11, 23, 0, 0, TimeSpan.Zero));
        windows.BaselineEnd.Should().Be(windows.TodayStart);
    }

    [Theory]
    [InlineData(10, 0, "12:30", "00:00", ServicePeriod.Closed)]
    [InlineData(13, 15, "12:30", "00:00", ServicePeriod.Lunch)]
    [InlineData(16, 59, "12:30", "00:00", ServicePeriod.Lunch)]
    [InlineData(17, 0, "12:30", "00:00", ServicePeriod.Dinner)]
    [InlineData(23, 59, "12:30", "00:00", ServicePeriod.Dinner)]
    [InlineData(0, 30, "12:30", "01:00", ServicePeriod.Dinner)]
    [InlineData(1, 30, "12:30", "01:00", ServicePeriod.Closed)]
    [InlineData(10, 0, "09:00", "23:00", ServicePeriod.Lunch)]
    [InlineData(10, 0, "not a time", "23:00", ServicePeriod.Lunch)]
    public void Service_IsClosedOutsideOpeningHours_AndSplitsLunchFromDinnerAtFive(
        int hour, int minute, string opening, string closing, ServicePeriod expected)
    {
        // UTC, so the wall clock is the given time.
        var clock = RestaurantClock.For("UTC", new DateTimeOffset(2026, 12, 10, hour, minute, 0, TimeSpan.Zero));

        clock.Service(opening, closing).Should().Be(expected);
    }

    [Theory]
    [InlineData(16, 30, null, ServicePeriod.Lunch)]
    [InlineData(16, 30, "16:00", ServicePeriod.Dinner)]
    [InlineData(18, 30, "19:00", ServicePeriod.Lunch)]
    [InlineData(18, 30, "not a time", ServicePeriod.Dinner)]
    public void Service_SplitsAtTheRestaurantsDinnerStart_OrAtFive(int hour, int minute, string? dinnerStartsAt, ServicePeriod expected)
    {
        var clock = RestaurantClock.For("UTC", new DateTimeOffset(2026, 12, 10, hour, minute, 0, TimeSpan.Zero));

        clock.Service("12:00", "00:00", dinnerStartsAt).Should().Be(expected);
    }

    [Theory]
    [InlineData("12:30", "00:00", new[] { 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23 })]
    [InlineData("09:00", "16:00", new[] { 9, 10, 11, 12, 13, 14, 15 })]
    [InlineData("20:00", "01:30", new[] { 0, 1, 20, 21, 22, 23 })]
    [InlineData("not a time", "23:00", new int[0])]
    public void ServiceHours_ListEveryHourTheRestaurantIsOpenForPartOf(string opening, string closing, int[] expected)
    {
        RestaurantClock.ServiceHours(opening, closing).Should().Equal(expected);
    }

    [Fact]
    public void AnUnknownTimezone_FallsBackToUtc()
    {
        var now = new DateTimeOffset(2026, 12, 10, 23, 30, 0, TimeSpan.Zero);

        RestaurantClock.For("Mars/Olympus_Mons", now).Today.Should().Be(new DateOnly(2026, 12, 10));
    }
}
