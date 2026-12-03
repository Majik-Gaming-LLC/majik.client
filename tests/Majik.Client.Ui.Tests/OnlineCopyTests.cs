using Majik.Client.Session.Online;
using Majik.Client.Ui.Online;

namespace Majik.Client.Ui.Tests;

public sealed class OnlineCopyTests
{
    [Theory]
    [InlineData(90, "1:30")]
    [InlineData(72.4, "1:13")]
    [InlineData(9, "0:09")]
    [InlineData(0, "0:00")]
    [InlineData(-5, "0:00")]
    public void Countdown(double seconds, string text) => OnlineCopy.Countdown(TimeSpan.FromSeconds(seconds)).Should().Be(text);

    [Fact]
    public void Banner_SaysWhoIsWaitingForWhom()
    {
        OnlineCopy.Banner(ConnectionState.Reconnecting, isHost: true, "Sam", TimeSpan.FromSeconds(72)).Should().Be("Sam lost connection. Waiting 1:12");
        OnlineCopy.Banner(ConnectionState.Reconnecting, isHost: false, "Brett", TimeSpan.FromSeconds(80)).Should().Be("Connection lost. Reconnecting… 1:20");
        OnlineCopy.Banner(ConnectionState.Connected, isHost: true, "Sam", TimeSpan.Zero).Should().BeNull();
        OnlineCopy.Banner(ConnectionState.Ended, isHost: false, "Sam", TimeSpan.Zero).Should().BeNull();
    }

    [Fact]
    public void Notes_NameThePort()
    {
        OnlineCopy.ReachNote(42420).Should().Contain("forward port 42420").And.Contain("Tailscale");
        OnlineCopy.PortInUse(5000).Should().StartWith("Port 5000 is already in use");
    }
}
