using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Ui.Online;
using Microsoft.Extensions.Time.Testing;

namespace Majik.Client.Ui.Tests;

public sealed class PublicGamesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private static LobbyListing Game(string id, int minutesAgo) =>
        new(id, "host-" + id, "Host " + id, T0.AddMinutes(-minutesAgo), "K7FQ2M");

    /// <summary>A search the test completes by hand, counting how many are in flight at once.</summary>
    private sealed class Searches
    {
        public readonly List<TaskCompletionSource<IReadOnlyList<LobbyListing>>> Started = new();
        public int InFlight;
        public int MostInFlight;

        public Task<IReadOnlyList<LobbyListing>> Search(CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<IReadOnlyList<LobbyListing>>();
            Started.Add(tcs);
            MostInFlight = Math.Max(MostInFlight, ++InFlight);
            return tcs.Task;
        }

        public void Complete(params LobbyListing[] games)
        {
            InFlight--;
            Started[^1].SetResult(games);
        }

        public void Fail()
        {
            InFlight--;
            Started[^1].SetException(new InvalidOperationException("service down"));
        }
    }

    [Fact]
    public void FirstUpdateSearchesAndSaysItIsLooking()
    {
        var s = new Searches();
        var games = new PublicGames(s.Search, new FakeTimeProvider(T0));
        games.Update();
        s.Started.Should().HaveCount(1);
        games.Status.Should().Be(OnlineCopy.LookingForGames);
    }

    [Fact]
    public void ListIsOldestFirst()
    {
        var s = new Searches();
        var games = new PublicGames(s.Search, new FakeTimeProvider(T0));
        games.Update();
        s.Complete(Game("b", 1), Game("a", 7), Game("c", 3));
        games.Update().Should().BeTrue();
        games.Games.Select(g => g.LobbyId).Should().Equal("a", "c", "b");
        games.Status.Should().BeNull();
    }

    [Fact]
    public void RefreshesEveryFiveSecondsAfterTheLastSearchEnded()
    {
        var s = new Searches();
        var time = new FakeTimeProvider(T0);
        var games = new PublicGames(s.Search, time);
        games.Update();
        time.Advance(TimeSpan.FromSeconds(3));
        s.Complete(Game("a", 1));
        games.Update();
        time.Advance(TimeSpan.FromSeconds(4.9));
        games.Update();
        s.Started.Should().HaveCount(1);
        time.Advance(TimeSpan.FromSeconds(0.1));
        games.Update();
        s.Started.Should().HaveCount(2);
    }

    [Fact]
    public void NeverTwoSearchesAtOnce()
    {
        var s = new Searches();
        var time = new FakeTimeProvider(T0);
        var games = new PublicGames(s.Search, time);
        games.Update();
        games.Refresh();
        games.Refresh();
        time.Advance(TimeSpan.FromSeconds(30));
        games.Update();
        s.MostInFlight.Should().Be(1);
        s.Started.Should().HaveCount(1);
    }

    [Fact]
    public void RefreshButtonSearchesAtOnceOrRightAfterTheOneInFlight()
    {
        var s = new Searches();
        var time = new FakeTimeProvider(T0);
        var games = new PublicGames(s.Search, time);
        games.Update();
        s.Complete();
        games.Update();
        games.Refresh();
        s.Started.Should().HaveCount(2, "nothing was in flight, so the button searches now");

        games.Refresh(); // one in flight: queued
        s.Started.Should().HaveCount(2);
        s.Complete(Game("a", 1));
        games.Update();
        s.Started.Should().HaveCount(3, "the queued refresh runs as soon as the search in flight ends");
        s.MostInFlight.Should().Be(1);
    }

    [Fact]
    public void EmptyListSaysSo()
    {
        var s = new Searches();
        var games = new PublicGames(s.Search, new FakeTimeProvider(T0));
        games.Update();
        s.Complete();
        games.Update();
        games.Games.Should().BeEmpty();
        games.Status.Should().Be(OnlineCopy.NoPublicGames);
    }

    [Fact]
    public void FailedSearchKeepsTheLastListAndSaysTheServiceIsUnreachable()
    {
        var s = new Searches();
        var time = new FakeTimeProvider(T0);
        var games = new PublicGames(s.Search, time);
        games.Update();
        s.Complete(Game("a", 1));
        games.Update();
        time.Advance(PublicGames.RefreshEvery);
        games.Update();
        s.Fail();
        games.Update();
        games.Games.Should().ContainSingle();
        games.Status.Should().Be(OnlineCopy.EpicUnreachable);
    }

    [Fact]
    public void StopCancelsAndStartsNoMore()
    {
        var s = new Searches();
        var time = new FakeTimeProvider(T0);
        var games = new PublicGames(s.Search, time);
        games.Update();
        games.Stop();
        time.Advance(TimeSpan.FromMinutes(1));
        games.Update();
        games.Refresh();
        s.Started.Should().HaveCount(1);
    }
}

public sealed class PastedInviteTests
{
    [Fact]
    public void LobbyInviteGoesToTheLobby()
    {
        var p = PastedInvite.Read("majik://eos/abc123#k7fq2m", out var error);
        error.Should().BeNull();
        p!.Kind.Should().Be(InviteKind.Lobby);
        p.Lobby.Should().Be(new LobbyInvite("abc123", "K7FQ2M"));
        p.Direct.Should().BeNull();
    }

    [Theory]
    [InlineData("majik://100.101.1.2:42420#K7FQ2M")]
    [InlineData("100.101.1.2:42420#K7FQ2M")]
    public void DirectInviteGoesOverTheAddress(string text)
    {
        var p = PastedInvite.Read(text, out var error);
        error.Should().BeNull();
        p!.Kind.Should().Be(InviteKind.Direct);
        p.Direct.Should().Be(new Invite("100.101.1.2", 42420, "K7FQ2M"));
        p.Lobby.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("majik://eos/abc123")]
    [InlineData("hello")]
    public void BadInviteSaysWhy(string text)
    {
        PastedInvite.Read(text, out var error).Should().BeNull();
        error.Should().NotBeNullOrWhiteSpace();
    }
}

public sealed class PlayOnlineCopyTests
{
    [Theory]
    [InlineData(0, "waiting under a minute")]
    [InlineData(59, "waiting under a minute")]
    [InlineData(60, "waiting 1 min")]
    [InlineData(150, "waiting 2 min")]
    [InlineData(59 * 60 + 59, "waiting 59 min")]
    [InlineData(3600, "waiting over an hour")]
    [InlineData(-30, "waiting under a minute")]
    public void WaitingFor(int seconds, string text) => OnlineCopy.WaitingFor(TimeSpan.FromSeconds(seconds)).Should().Be(text);

    [Fact]
    public void EveryUnavailableReasonPointsAtDirectConnect()
    {
        foreach (var reason in new[] { OnlineCopy.NoLobbiesInThisBuild, OnlineCopy.EpicUnreachable, OnlineCopy.EpicSignInFailed })
            reason.Should().Contain("Direct connect");
    }

    [Fact]
    public void CopyNamesNoEpicOrMagicTerm()
    {
        foreach (var line in new[]
                 {
                     OnlineCopy.NoLobbiesInThisBuild, OnlineCopy.EpicUnreachable, OnlineCopy.EpicSignInFailed,
                     OnlineCopy.NoPublicGames, OnlineCopy.Listed, OnlineCopy.PrivateNote, OnlineCopy.HideIp, OnlineCopy.LobbyInviteNeedsLobbies,
                 })
        {
            line.Should().NotContain("Epic").And.NotContain("Magic").And.NotContain("…", "only states in progress end in an ellipsis");
            line.Should().NotBeNullOrWhiteSpace();
        }
        OnlineCopy.HideIp.Should().Be("Hide my IP address (slower)");
    }
}
