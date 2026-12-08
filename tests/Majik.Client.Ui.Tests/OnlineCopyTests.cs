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

    // #219: a joiner's own format choice never applies; the screens name the host's.
    [Fact]
    public void AJoinersFormat_IsTheHosts()
    {
        OnlineCopy.FormatWhenHosting.Should().Be("Format applies when you host; a joined game uses the host's format.");
        OnlineCopy.InHostsFormat("Legacy").Should().Be("in the host's format, Legacy");
        OnlineCopy.HostsFormatLine("Legacy").Should().Be("This game is in the host's format: Legacy.");
    }

    [Fact]
    public void NoLineOffersPlayByAddress()
    {
        var lines = typeof(OnlineCopy).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!);
        lines.Should().NotBeEmpty().And.NotContain(l => l.Contains("Direct connect") || l.Contains("Tailscale") || l.Contains("port "));
        OnlineCopy.NoLobbiesInThisBuild.Should().Be("Online play is not available in this build.");
    }
}
