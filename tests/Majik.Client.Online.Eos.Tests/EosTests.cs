using System.Security.Cryptography;
using System.Threading.Channels;
using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Ui.Online;
using Xunit.Abstractions;

namespace Majik.Client.Online.Eos.Tests;

/// <summary>
/// Against Epic's Dev sandbox, two users in one process: login, public and private lobbies, the
/// socket-name check, an 8 MiB transfer through the send queue, and whole scripted games through
/// <see cref="LobbyHostTransport"/> / <see cref="LobbyGuestTransport"/> over
/// <see cref="EosLobbyBackend"/>, direct and relay-forced. Nothing here prints a user or lobby id.
/// </summary>
[Trait("Category", "Eos")]
[Collection(EosCollection.Name)]
public sealed class EosTests(EosPair pair, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    private static IReadOnlyDictionary<string, string> PublicAttributes(string name) => new Dictionary<string, string>
    {
        [LobbyAttributes.Name] = name,
        [LobbyAttributes.Since] = DateTimeOffset.UtcNow.UtcDateTime.ToString(LobbyAttributes.SinceFormat, System.Globalization.CultureInfo.InvariantCulture),
        [LobbyAttributes.Code] = "K7FQ2M",
        [LobbyAttributes.State] = LobbyAttributes.Open,
    };

    private static async Task<(string LobbyId, string UserId)> NextJoin(ChannelReader<(string LobbyId, string UserId)> joins, string lobbyId)
    {
        using var cts = new CancellationTokenSource(Wait);
        while (true)
        {
            var join = await joins.ReadAsync(cts.Token);
            if (join.LobbyId == lobbyId) return join;
        }
    }

    [EosFact]
    public void DeviceLoginGivesUserId()
    {
        pair.Host.LocalUserId.Should().NotBeNullOrWhiteSpace();
        pair.Guest.LocalUserId.Should().NotBeNullOrWhiteSpace();
        pair.Guest.LocalUserId.Should().NotBe(pair.Host.LocalUserId, "a fresh device id is a different user");
    }

    [EosFact]
    public async Task PublicLobbyIsFoundAndJoined()
    {
        await using var host = EosLobbyBackend.Create(pair.Host);
        await using var guest = EosLobbyBackend.Create(pair.Guest);
        var lobbyId = await host.CreateAsync(LobbyVisibility.Public, LobbyBrowser.Bucket, PublicAttributes("Brett"), default);
        host.Members(lobbyId).Should().Equal(host.LocalUserId);

        LobbyListing? listing = null;
        for (var attempt = 0; attempt < 12 && listing == null; attempt++)
        {
            if (attempt > 0) await Task.Delay(2500); // a new lobby takes a moment to appear; 30 searches a minute
            listing = (await LobbyBrowser.SearchAsync(guest, default)).SingleOrDefault(l => l.LobbyId == lobbyId);
        }
        listing.Should().NotBeNull("the public lobby is listed under the build's bucket");
        listing!.HostName.Should().Be("Brett");
        listing.HostUserId.Should().Be(host.LocalUserId);
        listing.Code.Should().Be("K7FQ2M");
        guest.Members(lobbyId).Should().Contain(host.LocalUserId, "a search result's members are known");

        var joined = await guest.JoinAsync(lobbyId, default);
        joined.HostUserId.Should().Be(host.LocalUserId);
        joined.Attributes[LobbyAttributes.Name].Should().Be("Brett");
        (await NextJoin(host.MemberJoins, lobbyId)).UserId.Should().Be(guest.LocalUserId);
        await Eventually.True(() => host.Members(lobbyId).Contains(guest.LocalUserId), Wait, "the host sees the new member");
        guest.Members(lobbyId).Should().BeEquivalentTo([host.LocalUserId, guest.LocalUserId]);

        await guest.LeaveAsync(lobbyId, default);
        await host.LeaveAsync(lobbyId, default);
        var again = async () => await guest.JoinAsync(lobbyId, default);
        await again.Should().ThrowAsync<LobbyUnavailableException>("a destroyed lobby is no longer available");
    }

    [EosFact]
    public async Task PrivateLobbyJoinsById()
    {
        await using var host = EosLobbyBackend.Create(pair.Host);
        await using var guest = EosLobbyBackend.Create(pair.Guest);
        var lobbyId = await host.CreateAsync(LobbyVisibility.Private, LobbyBrowser.Bucket,
            new Dictionary<string, string> { [LobbyAttributes.Code] = "K7FQ2M", [LobbyAttributes.State] = LobbyAttributes.Open }, default);

        await Task.Delay(2500);
        (await guest.SearchAsync(LobbyBrowser.Bucket, default)).Select(l => l.LobbyId).Should().NotContain(lobbyId, "a private lobby is not listed");

        var joined = await guest.JoinAsync(lobbyId, default);
        joined.HostUserId.Should().Be(host.LocalUserId);
        joined.Attributes[LobbyAttributes.Code].Should().Be("K7FQ2M", "a member reads the public attributes");
        (await NextJoin(host.MemberJoins, lobbyId)).UserId.Should().Be(guest.LocalUserId);
    }

    [EosFact]
    public async Task WrongSocketNameIsRejected()
    {
        await using var host = EosLobbyBackend.Create(pair.Host);
        await using var guest = EosLobbyBackend.Create(pair.Guest);
        var lobbyId = await host.CreateAsync(LobbyVisibility.Private, LobbyBrowser.Bucket,
            new Dictionary<string, string> { [LobbyAttributes.Code] = "K7FQ2M", [LobbyAttributes.State] = LobbyAttributes.Open }, default);
        await guest.JoinAsync(lobbyId, default);
        var socket = LobbySocket.NameFor(lobbyId);

        using var listening = new CancellationTokenSource();
        var accepted = new List<string>();
        var links = new List<Stream>();
        var accept = Task.Run(async () =>
        {
            await foreach (var peer in host.AcceptPeersAsync(socket, listening.Token))
            {
                lock (accepted)
                {
                    accepted.Add(peer.PeerId);
                    links.Add(peer.Stream);
                }
            }
        });

        using (var wrongWait = new CancellationTokenSource(TimeSpan.FromSeconds(6)))
        {
            var wrong = async () => await guest.ConnectPeerAsync(host.LocalUserId, LobbySocket.NameFor("another lobby"), wrongWait.Token);
            await wrong.Should().ThrowAsync<OperationCanceledException>("the host refuses a socket it does not listen on");
        }
        lock (accepted) accepted.Should().BeEmpty();

        await using var right = await guest.ConnectPeerAsync(host.LocalUserId, socket, default).WaitAsync(Wait);
        await Eventually.True(() => { lock (accepted) return accepted.Count == 1; }, Wait, "the lobby's own socket is accepted");
        lock (accepted) accepted.Single().Should().Be(guest.LocalUserId);
        listening.Cancel();
        await accept;
        foreach (var link in links) await link.DisposeAsync();
    }

    [EosFact]
    public async Task LimitExceededRetriesWithoutLoss()
    {
        await using var host = EosLobbyBackend.Create(pair.Host);
        await using var guest = EosLobbyBackend.Create(pair.Guest);
        var lobbyId = await host.CreateAsync(LobbyVisibility.Private, LobbyBrowser.Bucket,
            new Dictionary<string, string> { [LobbyAttributes.Code] = "K7FQ2M", [LobbyAttributes.State] = LobbyAttributes.Open }, default);
        await guest.JoinAsync(lobbyId, default);
        var socket = LobbySocket.NameFor(lobbyId);
        using var listening = new CancellationTokenSource();
        var hostEnd = new TaskCompletionSource<Stream>();
        _ = Task.Run(async () =>
        {
            await foreach (var peer in host.AcceptPeersAsync(socket, listening.Token)) hostEnd.TrySetResult(peer.Stream);
        });

        await using var guestEnd = await guest.ConnectPeerAsync(host.LocalUserId, socket, default).WaitAsync(Wait);
        await using var hostStream = await hostEnd.Task.WaitAsync(Wait);
        var data = RandomNumberGenerator.GetBytes(8 * 1024 * 1024);
        var limitBefore = pair.Guest.LimitExceededCount;

        await guestEnd.WriteAsync(data);
        var received = new byte[data.Length];
        var got = 0;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (got < data.Length)
        {
            var n = await hostStream.ReadAsync(received.AsMemory(got), cts.Token);
            n.Should().BeGreaterThan(0, "the link stays open");
            got += n;
        }

        received.AsSpan().SequenceEqual(data).Should().BeTrue("8 MiB arrive byte-exact");
        var retries = pair.Guest.LimitExceededCount - limitBefore;
        output.WriteLine($"8 MiB sent; LimitExceeded retries: {retries}");
        retries.Should().BeGreaterThan(0, "8 MiB overflows Epic's 5 MiB outgoing queue, so the retry path ran");
        listening.Cancel();
    }

    [EosFact]
    public async Task ScriptedGameOverEos()
    {
        var relayed = await PlayScriptedGameAsync(pair.Host, pair.Guest, dropAt: null);
        output.WriteLine($"Connection relayed: {relayed}");
    }

    [EosFact]
    public async Task ScriptedGameOverEosWithHideIp()
    {
        var (host, guest) = await EosPair.StartPairAsync(hideIp: true, freshHost: true);
        await using var _h = host;
        await using var _g = guest;
        var relayed = await PlayScriptedGameAsync(host, guest, dropAt: null);
        relayed.Should().BeTrue("Hide my IP forces Epic's relay");
    }

    /// <summary>The spec's unverified point: does Epic keep a guest as a lobby member after its
    /// link closes? Either way the guest must resume; the test records which case held.</summary>
    [EosFact]
    public async Task DroppedGuestMembership()
    {
        bool? stillMember = null;
        await PlayScriptedGameAsync(pair.Host, pair.Guest, dropAt: 10, afterDrop: async (hostBackend, lobbyId, guestUser) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(3)); // give Epic time to report a change
            var members = await hostBackend.RefreshMembersAsync(lobbyId);
            stillMember = members.Contains(guestUser);
        });
        stillMember.Should().NotBeNull();
        output.WriteLine(stillMember == true
            ? "FINDING: Epic kept the dropped guest as a lobby member after its link closed."
            : "FINDING: Epic removed the dropped guest from the lobby after its link closed (the host's remembered admitted user let it resume).");
    }

    /// <summary>Hosts a public game through the lobby transports, the guest joins it from the
    /// listing, and both seats play it to the end. Returns whether the link went through the relay.</summary>
    private async Task<bool> PlayScriptedGameAsync(EosRuntime hostRuntime, EosRuntime guestRuntime, int? dropAt,
        Func<EosLobbyBackend, string, string, Task>? afterDrop = null)
    {
        await using var hostBackend = EosLobbyBackend.Create(hostRuntime);
        await using var guestBackend = EosLobbyBackend.Create(guestRuntime);
        var code = JoinCode.New();
        var transport = await LobbyHostTransport.CreateAsync(hostBackend, LobbyVisibility.Public, "Brett", code, TimeProvider.System, default);
        await using var host = OnlineHost.Start(new HostSettings("Brett", "Burn", Seed: 3, Code: code), transport);
        var lobbyId = transport.Invite.LobbyId;

        await using var guestTransport = new LobbyGuestTransport(guestBackend, lobbyId, TimeProvider.System, OnlineCopy.NoLongerAvailable, OnlineCopy.EpicUnreachable);
        var counting = new CountingGuest(guestTransport);
        var guest = await OnlineGuest.JoinAsync(counting, code, "Sam", "Prowess").WaitAsync(TimeSpan.FromSeconds(30));
        var game = await host.GameStarted.WaitAsync(Wait);
        game.GuestName.Should().Be("Sam");
        var locked = false;
        for (var i = 0; i < 50 && !locked; i++)
        {
            locked = await hostBackend.IsLockedAsync(lobbyId);
            if (!locked) await Task.Delay(200);
        }
        locked.Should().BeTrue("the lobby is locked (invite only) once the game starts");

        var a = ScriptedSeat.PlayAsync(game.HostSession);
        var b = await ScriptedSeat.PlayAsync(guest, async n =>
        {
            if (n != dropAt) return;
            await guest.DropLink();
            if (afterDrop != null) await afterDrop(hostBackend, lobbyId, guestBackend.LocalUserId);
        });
        var alice = await a;
        output.WriteLine($"Host answers {alice.Answers}, guest answers {b.Answers}, links opened {counting.Opened}");
        alice.Problems.Concat(b.Problems).Should().BeEmpty();
        b.Ended.Should().NotBeNull("the game ran to its end");
        b.Ended!.FaultText.Should().BeNull();
        if (dropAt != null) counting.Opened.Should().BeGreaterThanOrEqualTo(2, "the guest resumed over a new link");
        var relayed = guestRuntime.LastConnectionRelayed;
        await guest.DisposeAsync();
        return relayed == true;
    }
}
