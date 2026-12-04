using Synapse.Agent.Companion;
using Synapse.Agent.Engine;
using Xunit;

namespace Synapse.Agent.Tests;

public class HabitsTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    // Thursday 3 December 2026, 15:10.
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 15, 10, 0, TimeSpan.Zero);

    private static AppStretch S(string app, DateTimeOffset start, int minutes) =>
        new(app, start.ToUnixTimeMilliseconds(), start.AddMinutes(minutes).ToUnixTimeMilliseconds());

    /// <summary>Code from 15:00 for an hour, then chrome for 20 minutes, on each of the last four Thursdays.</summary>
    private static List<AppStretch> Thursdays()
    {
        var list = new List<AppStretch>();
        for (var w = 1; w <= 4; w++)
        {
            var day = new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero).AddDays(-7 * w);
            list.Add(S("Code", day, 60));
            list.Add(S("chrome", day.AddMinutes(62), 20));
        }
        return list;
    }

    [Fact]
    public void Usual_now_names_the_apps_seen_on_this_weekday_at_this_hour_with_counts()
    {
        var v = Habits.Compute(Thursdays(), Now, "Code", Utc);
        Assert.Contains(v.UsualNow, u => u.StartsWith($"{Insight.AppName("Code")}, 4 of 4 Thursdays around 15:00"));
    }

    [Fact]
    public void After_names_what_usually_follows_the_current_app()
    {
        var v = Habits.Compute(Thursdays(), Now, "Code", Utc);
        Assert.Contains(v.After, a => a.Contains(Insight.AppName("chrome")) && a.Contains("4 of 4"));
        Assert.Empty(Habits.Compute(Thursdays(), Now, "notepad", Utc).After);
    }

    [Fact]
    public void Recent_sums_the_last_ninety_minutes_only()
    {
        var all = Thursdays();
        all.Add(S("Code", Now.AddMinutes(-40), 30));
        all.Add(S("chrome", Now.AddMinutes(-8), 6));
        var v = Habits.Compute(all, Now, "chrome", Utc);
        Assert.Contains($"{Insight.AppName("Code")} 30 min", v.Recent);
        Assert.Contains($"{Insight.AppName("chrome")} 6 min", v.Recent);
    }

    [Fact]
    public void One_off_use_is_not_a_habit()
    {
        var once = new List<AppStretch> { S("Code", Now.AddDays(-7).AddMinutes(-10), 60), S("chrome", Now.AddDays(-7).AddMinutes(52), 10) };
        var v = Habits.Compute(once, Now, "Code", Utc);
        Assert.Empty(v.UsualNow);
        Assert.Empty(v.After);
    }

    [Fact]
    public void Never_touched_apps_and_empty_history_say_nothing()
    {
        Assert.True(Habits.Compute([], Now, "Code", Utc).IsEmpty);
        Assert.Equal("", Habits.Prompt(HabitView.Empty));
    }

    [Fact]
    public void Prompt_is_short_plain_text_with_counts()
    {
        var text = Habits.Prompt(Habits.Compute(Thursdays(), Now, "Code", Utc));
        Assert.Contains("Usually at this time:", text);
        Assert.Contains($"After {Insight.AppName("Code")} you go to {Insight.AppName("chrome")} (4 of 4 times)", text);
        Assert.True(text.Length <= 800);
    }
}
