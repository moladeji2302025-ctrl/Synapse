using Synapse.Agent.Core;
using Xunit;

namespace Synapse.Agent.Tests;

public class ActivityStatsTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 15, 30, 0);
    private static AppSpan S(string app, int h1, int m1, int h2, int m2, int day = 0) =>
        new(app, Now.Date.AddDays(day).AddHours(h1).AddMinutes(m1), Now.Date.AddDays(day).AddHours(h2).AddMinutes(m2));

    [Fact]
    public void Totals_split_across_hours_and_days()
    {
        var st = ActivityStats.From([S("code", 9, 30, 10, 30), S("chrome", 11, 0, 11, 15), S("code", 20, 0, 21, 0, day: -1)], Now);
        Assert.Equal(75, st.TodayMinutes, 3);
        Assert.Equal(60, st.YesterdayMinutes, 3);
        Assert.Equal(30, st.Hours[9], 3);
        Assert.Equal(30, st.Hours[10], 3);
        Assert.Equal(15, st.Hours[11], 3);
        Assert.Equal(75, st.Week[6], 3);
        Assert.Equal(2, st.AppCount);
        Assert.Equal("code", st.TopApps[0].App);
    }

    [Fact]
    public void A_session_running_past_midnight_counts_only_its_part_today()
    {
        var st = ActivityStats.From([new AppSpan("code", Now.Date.AddMinutes(-30), Now.Date.AddMinutes(20))], Now);
        Assert.Equal(20, st.TodayMinutes, 3);
        Assert.Equal(30, st.YesterdayMinutes, 3);
        Assert.Equal(20, st.TopApps[0].Minutes, 3);
    }

    [Fact]
    public void Focus_joins_short_gaps_in_one_app_but_not_other_apps()
    {
        var st = ActivityStats.From([S("code", 9, 0, 9, 40), S("code", 9, 41, 10, 0), S("chrome", 10, 0, 10, 5), S("code", 10, 5, 10, 30)], Now);
        Assert.Equal(60, st.LongestFocusMinutes, 3);
        Assert.Equal("code", st.LongestFocusApp);
    }

    [Theory]
    [InlineData(0, "0m")]
    [InlineData(45, "45m")]
    [InlineData(185, "3h 05m")]
    public void Durations_read_plainly(double minutes, string text) => Assert.Equal(text, ActivityStats.Duration(minutes));

    [Fact]
    public void Change_needs_something_to_compare_with()
    {
        Assert.Null(ActivityStats.Change(30, 0));
        Assert.Equal(50, ActivityStats.Change(90, 60));
        Assert.Equal(-25, ActivityStats.Change(45, 60));
    }

    [Theory]
    [InlineData("WINWORD.EXE", "Word")]
    [InlineData("chrome", "Chrome")]
    [InlineData("someapp", "Someapp")]
    public void App_names_are_readable(string process, string name) => Assert.Equal(name, ActivityStats.AppName(process));

    [Fact]
    public void Spans_read_the_payload_times()
    {
        var start = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var ev = new QueuedEvent("1", "pc_active_window", "app_use", start, "code", null,
            $$"""{"started":{{start}},"ended":{{start + 600_000}},"duration_s":600}""", "{}");
        var spans = ActivityStats.Spans([ev, ev with { Type = "screen" }], TimeZoneInfo.Utc);
        Assert.Single(spans);
        Assert.Equal(10, spans[0].Minutes, 3);
    }
}
