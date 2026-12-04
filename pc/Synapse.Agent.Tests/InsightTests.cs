using Synapse.Agent.Companion;
using Synapse.Agent.Ui;
using Xunit;

namespace Synapse.Agent.Tests;

public class InsightTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 13, 30, 0);
    private static DayItem Block(int h, int m, int mins, string label, string state = "") =>
        new(Now.Date.AddHours(h).AddMinutes(m), Now.Date.AddHours(h).AddMinutes(m + mins), label, "Plan", state);

    [Theory]
    [InlineData("chrome", "Intro to Graphs - Google Chrome", "Intro to Graphs")]
    [InlineData("chrome", "(3) Inbox - Mail - Google Chrome", "Inbox - Mail")]
    [InlineData("code", "Program.cs - Synapse - Visual Studio Code", "Program.cs")]
    [InlineData("code", "● Program.cs - Synapse - Visual Studio Code", "Program.cs")]
    [InlineData("notepad", "notes.txt - Notepad", "notes.txt")]
    public void Topic_drops_the_app_name(string app, string title, string expected) =>
        Assert.Equal(expected, Insight.Topic(app, title));

    [Fact]
    public void Heads_names_what_is_on_now()
    {
        var day = new List<DayItem> { Block(13, 0, 90, "Algorithms lecture") };
        Assert.Equal("Algorithms lecture is on until 14:30", Insight.Heads(day, Now));
    }

    [Fact]
    public void Heads_counts_down_to_the_next_block()
    {
        var day = new List<DayItem> { Block(14, 0, 60, "Study group"), Block(17, 0, 60, "Gym") };
        Assert.Equal("Study group in 30 min", Insight.Heads(day, Now));
    }

    [Fact]
    public void Heads_gives_the_time_when_it_is_far_off_and_skips_skipped_blocks()
    {
        var day = new List<DayItem> { Block(14, 0, 60, "Skipped one", "skipped"), Block(17, 0, 60, "Gym") };
        Assert.Equal("Next: Gym at 17:00", Insight.Heads(day, Now));
    }

    [Fact]
    public void Heads_is_empty_when_the_day_is_done()
    {
        Assert.Equal("", Insight.Heads([Block(8, 0, 60, "Breakfast")], Now));
        Assert.Equal("", Insight.Heads([], Now));
    }

    [Fact]
    public void Soon_is_true_just_before_and_just_after_a_block_starts_and_otherwise_false()
    {
        Assert.True(Insight.Soon([Block(13, 38, 60, "Lab")], Now));       // in 8 minutes
        Assert.True(Insight.Soon([Block(13, 27, 60, "Lab")], Now));       // started 3 minutes ago
        Assert.False(Insight.Soon([Block(14, 0, 60, "Lab")], Now));       // in 30 minutes
        Assert.False(Insight.Soon([Block(13, 38, 60, "Lab", "skipped")], Now));
        Assert.False(Insight.Soon([], Now));
    }

    [Fact]
    public void Read_describes_the_window_from_its_title_with_app_tips_and_a_search()
    {
        var w = new WindowText(IntPtr.Zero, "code", "Program.cs - Synapse - Visual Studio Code", "");
        var r = Insight.Read(w, []);
        Assert.Equal("Editing Program.cs", r.Doing);
        Assert.Contains(r.Steps, s => s.StartsWith("Ctrl+P"));
        Assert.Contains(r.Links, l => l.Url.StartsWith("https://www.bing.com/search?q="));
        Assert.Empty(r.Plan);
        Assert.False(r.Online);
    }

    [Fact]
    public void Read_copes_with_an_app_it_does_not_know()
    {
        var w = new WindowText(IntPtr.Zero, "MyStudyApp", "Chapter 4", "");
        var r = Insight.Read(w, []);
        Assert.Equal("Working in “Chapter 4”", r.Doing);
        Assert.NotEmpty(r.Links);
    }

    [Fact]
    public void Intent_answers_questions_about_the_day_from_its_own_data()
    {
        var day = new List<DayItem> { Block(14, 0, 60, "Study group"), Block(17, 0, 60, "Gym") };
        var tasks = new List<TaskItem> { new("1", "dnd_on", "Do not disturb on", "Anytime", "ask_first", "always", "Learned", "") };
        Assert.NotNull(Insight.Intent("what's next?", day, tasks, ""));
        Assert.Equal("Today", Insight.Intent("show my plan", day, tasks, "")!.Doing);
        var t = Insight.Intent("my tasks", day, tasks, "")!;
        Assert.Equal("1 task", t.Doing);
        Assert.Contains("ask first", t.Steps[0]);
        Assert.Null(Insight.Intent("how do I reverse a linked list", day, tasks, ""));
        Assert.Null(Insight.Intent("what is on my screen right now?", day, tasks, ""));
        Assert.Null(Insight.Intent("what should I do about this error today", day, tasks, ""));
        Assert.Null(Insight.Intent("explain the time complexity of quicksort", day, tasks, ""));
    }

    [Fact]
    public void Searches_turn_a_question_into_links()
    {
        var w = new WindowText(IntPtr.Zero, "chrome", "Linked lists - Google Chrome", "");
        var r = Insight.Searches("reverse a linked list", w, []);
        Assert.Equal(2, r.Links.Count);
        Assert.Contains("reverse%20a%20linked%20list", r.Links[0].Url);
    }
}
