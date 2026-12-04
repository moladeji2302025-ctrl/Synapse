using Synapse.Agent.Act;
using Xunit;

namespace Synapse.Agent.Tests;

public class SpeakerTests
{
    [Fact]
    public void Clean_leaves_one_plain_line()
    {
        Assert.Equal("Algorithms lecture in 25 min", Speaker.Clean("  Algorithms\tlecture\r\nin   25 min \0"));
    }

    [Fact]
    public void Clean_drops_empty_input_and_caps_the_length()
    {
        Assert.Equal("", Speaker.Clean(null));
        Assert.Equal("", Speaker.Clean("  \n\t "));
        Assert.True(Speaker.Clean(new string('a', 1000)).Length <= 300);
    }
}
