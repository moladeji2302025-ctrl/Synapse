using Synapse.Agent.Net;

namespace Synapse.Agent.Tests;

public class DevicePresenceTests
{
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 15, 0, 0, TimeSpan.Zero);
    private static DeviceStatus Device(DateTimeOffset? seen, DateTimeOffset? until) => new("d", "Pixel", "android", seen, until);

    [Fact]
    public void OnlineUntilItsTimeRunsOut()
    {
        Assert.True(Device(Now.AddSeconds(-30), Now.AddMinutes(2)).Online(Now));
        Assert.False(Device(Now.AddMinutes(-3), Now.AddSeconds(-1)).Online(Now));
        Assert.False(Device(null, null).Online(Now));
    }

    [Theory]
    [InlineData(-30, 120, "Online")]
    [InlineData(-0.5, -0.1, "Last seen just now")]
    [InlineData(-120, -100, "Last seen 13:00")]
    [InlineData(-60 * 24, -60 * 24 + 2, "Last seen yesterday 15:00")]
    public void Labels(double seenMinutes, double untilMinutes, string expected)
    {
        var d = Device(Now.AddMinutes(seenMinutes), Now.AddMinutes(untilMinutes));
        Assert.Equal(expected, DevicePresence.Label(d, Now, TimeZoneInfo.Utc));
    }

    [Fact]
    public void OlderShowsTheDateAndNeverSeenSaysSo()
    {
        Assert.StartsWith("Last seen 3 ", DevicePresence.Label(Device(Now.AddDays(-7), Now.AddDays(-7)), Now, TimeZoneInfo.Utc));
        Assert.Equal("Not seen yet", DevicePresence.Label(Device(null, null), Now, TimeZoneInfo.Utc));
    }
}
