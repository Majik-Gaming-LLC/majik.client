#nullable enable
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Epic.OnlineServices;
using Epic.OnlineServices.Lobby;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Online.Eos;

/// <summary>
/// <see cref="ILobbyBackend"/> over Epic's Lobby and P2P interfaces for one logged-in
/// <see cref="EosRuntime"/>. Public games are <c>PUBLICADVERTISED</c> lobbies found by bucket;
/// private ones are <c>JOINVIAPRESENCE</c> lobbies joined by id; both allow join by id, have two
/// seats, no presence, no invites and no host migration. Locking sets <c>INVITEONLY</c>. Every
/// attribute is public (a member cannot read another's private attribute). Member lists are kept
/// from Epic's notifications so <see cref="Members"/> answers without an Epic call.
/// </summary>
public sealed class EosLobbyBackend : ILobbyBackend
{
    private readonly EosRuntime _runtime;
    private readonly ConcurrentDictionary<string, string[]> _members = new();
    private readonly ConcurrentDictionary<string, byte> _owned = new();
    private readonly Channel<(string LobbyId, string UserId)> _joins = Channel.CreateUnbounded<(string, string)>();
    private volatile IReadOnlyDictionary<string, string[]> _searched = new Dictionary<string, string[]>();
    private ulong _statusNotify;
    private ulong _updateNotify;
    private int _disposed;

    private EosLobbyBackend(EosRuntime runtime)
    {
        _runtime = runtime;
        LocalUserId = runtime.LocalUserId;
    }

    /// <summary>A backend for <paramref name="runtime"/>'s user. Dispose it to leave its lobbies.</summary>
    public static EosLobbyBackend Create(EosRuntime runtime)
    {
        var backend = new EosLobbyBackend(runtime);
        EosRuntime.Post(backend.Listen); // queued first, so it runs before any call made through the backend
        return backend;
    }

    public string LocalUserId { get; }

    public ChannelReader<(string LobbyId, string UserId)> MemberJoins => _joins.Reader;

    private LobbyInterface Lobby => _runtime.Platform.GetLobbyInterface();

    private void Listen()
    {
        var status = new AddNotifyLobbyMemberStatusReceivedOptions();
        _statusNotify = Lobby.AddNotifyLobbyMemberStatusReceived(ref status, null,
            (ref LobbyMemberStatusReceivedCallbackInfo i) => OnMemberStatus(i.LobbyId, i.TargetUserId, i.CurrentStatus));
        var update = new AddNotifyLobbyUpdateReceivedOptions();
        _updateNotify = Lobby.AddNotifyLobbyUpdateReceived(ref update, null, (ref LobbyUpdateReceivedCallbackInfo i) =>
        {
            string id = i.LobbyId;
            if (_members.ContainsKey(id)) Refresh(id);
        });
    }

    private void OnMemberStatus(string lobbyId, ProductUserId? target, LobbyMemberStatus status)
    {
        if (!_members.ContainsKey(lobbyId) || target == null) return;
        var user = target.ToString();
        if (status == LobbyMemberStatus.Closed || (user == LocalUserId && status is LobbyMemberStatus.Kicked or LobbyMemberStatus.Left))
        {
            _members.TryRemove(lobbyId, out _);
            return;
        }
        var members = Refresh(lobbyId).ToHashSet();
        // The notice may come before the lobby's cached state catches up: apply it.
        if (status is LobbyMemberStatus.Joined or LobbyMemberStatus.Promoted) members.Add(user);
        else if (status is LobbyMemberStatus.Left or LobbyMemberStatus.Kicked or LobbyMemberStatus.Disconnected) members.Remove(user);
        _members[lobbyId] = members.ToArray();
        if (status == LobbyMemberStatus.Joined && user != LocalUserId) _joins.Writer.TryWrite((lobbyId, user));
    }

    /// <summary>EOS thread: re-reads a joined lobby's members from Epic's copy.</summary>
    private string[] Refresh(string lobbyId)
    {
        var details = Details(lobbyId);
        if (details == null) return _members.TryGetValue(lobbyId, out var known) ? known : [];
        try
        {
            var members = MembersOf(details);
            _members[lobbyId] = members;
            return members;
        }
        finally { details.Release(); }
    }

    private LobbyDetails? Details(string lobbyId)
    {
        var options = new CopyLobbyDetailsHandleOptions { LobbyId = lobbyId, LocalUserId = _runtime.User };
        return Lobby.CopyLobbyDetailsHandle(ref options, out var details) == Result.Success ? details : null;
    }

    private static string[] MembersOf(LobbyDetails details)
    {
        var count = new LobbyDetailsGetMemberCountOptions();
        var n = details.GetMemberCount(ref count);
        var members = new List<string>();
        for (uint k = 0; k < n; k++)
        {
            var at = new LobbyDetailsGetMemberByIndexOptions { MemberIndex = k };
            var member = details.GetMemberByIndex(ref at);
            if (member != null) members.Add(member.ToString());
        }
        return members.ToArray();
    }

    private static Dictionary<string, string> AttributesOf(LobbyDetails details)
    {
        var count = new LobbyDetailsGetAttributeCountOptions();
        var n = details.GetAttributeCount(ref count);
        var attributes = new Dictionary<string, string>();
        for (uint k = 0; k < n; k++)
        {
            var at = new LobbyDetailsCopyAttributeByIndexOptions { AttrIndex = k };
            if (details.CopyAttributeByIndex(ref at, out var attribute) != Result.Success || attribute?.Data is not { } data) continue;
            if (data.Value.ValueType != AttributeType.String) continue;
            string key = data.Key;
            string value = data.Value.AsUtf8;
            // Epic may return keys in another case than they were set in.
            attributes[key.ToLowerInvariant()] = value;
        }
        return attributes;
    }

    /// <summary>Lobby errors that mean the lobby is gone, full or locked.</summary>
    private static bool Unavailable(Result r) => r == Result.NotFound || ((int)r >= 9000 && (int)r < 10000);

    private static void Check(Result r, string what)
    {
        if (r == Result.Success) return;
        if (Unavailable(r)) throw new LobbyUnavailableException($"{what}: the lobby is not available ({r}).");
        throw new EosException($"{what} failed ({r}).", r);
    }

    public async Task<string> CreateAsync(LobbyVisibility v, string bucket, IReadOnlyDictionary<string, string> attributes, CancellationToken ct)
    {
        var (result, lobbyId) = await _runtime.CallAsync<(Result, string)>(done =>
        {
            var options = new CreateLobbyOptions
            {
                LocalUserId = _runtime.User, MaxLobbyMembers = 2,
                PermissionLevel = v == LobbyVisibility.Public ? LobbyPermissionLevel.Publicadvertised : LobbyPermissionLevel.Joinviapresence,
                PresenceEnabled = false, AllowInvites = false, BucketId = bucket, DisableHostMigration = true, EnableJoinById = true,
            };
            Lobby.CreateLobby(ref options, null, (ref CreateLobbyCallbackInfo i) => done.TrySetResult((i.ResultCode, i.LobbyId ?? "")));
        }, ct).ConfigureAwait(false);
        if (result != Result.Success) throw new EosException($"Creating a lobby failed ({result}).", result);
        _owned[lobbyId] = 0;
        _members[lobbyId] = [LocalUserId];
        try
        {
            await SetAttributesAsync(lobbyId, attributes, ct).ConfigureAwait(false);
        }
        catch
        {
            try { await LeaveAsync(lobbyId, CancellationToken.None).ConfigureAwait(false); } catch (Exception) { }
            throw;
        }
        return lobbyId;
    }

    public Task SetAttributesAsync(string lobbyId, IReadOnlyDictionary<string, string> attributes, CancellationToken ct) =>
        ModifyAsync(lobbyId, "Setting the lobby's attributes", modification =>
        {
            foreach (var (key, value) in attributes)
            {
                var add = new LobbyModificationAddAttributeOptions
                {
                    Attribute = new AttributeData { Key = key, Value = value }, Visibility = LobbyAttributeVisibility.Public,
                };
                var r = modification.AddAttribute(ref add);
                if (r != Result.Success) return r;
            }
            return Result.Success;
        }, ct);

    public Task LockAsync(string lobbyId, CancellationToken ct) =>
        ModifyAsync(lobbyId, "Locking the lobby", modification =>
        {
            var level = new LobbyModificationSetPermissionLevelOptions { PermissionLevel = LobbyPermissionLevel.Inviteonly };
            return modification.SetPermissionLevel(ref level);
        }, ct);

    private async Task ModifyAsync(string lobbyId, string what, Func<LobbyModification, Result> change, CancellationToken ct)
    {
        var result = await _runtime.CallAsync<Result>(done =>
        {
            var options = new UpdateLobbyModificationOptions { LocalUserId = _runtime.User, LobbyId = lobbyId };
            var r = Lobby.UpdateLobbyModification(ref options, out var modification);
            if (r != Result.Success) { done.TrySetResult(r); return; }
            r = change(modification);
            if (r != Result.Success)
            {
                modification.Release();
                done.TrySetResult(r);
                return;
            }
            var update = new UpdateLobbyOptions { LobbyModificationHandle = modification };
            Lobby.UpdateLobby(ref update, null, (ref UpdateLobbyCallbackInfo i) =>
            {
                modification.Release();
                done.TrySetResult(i.ResultCode);
            });
        }, ct).ConfigureAwait(false);
        Check(result, what);
    }

    public async Task KickAsync(string lobbyId, string userId, CancellationToken ct)
    {
        var result = await _runtime.CallAsync<Result>(done =>
        {
            var target = ProductUserId.FromString(userId);
            var options = new KickMemberOptions { LobbyId = lobbyId, LocalUserId = _runtime.User, TargetUserId = target };
            Lobby.KickMember(ref options, null, (ref KickMemberCallbackInfo i) => done.TrySetResult(i.ResultCode));
        }, ct).ConfigureAwait(false);
        if (result == Result.Success || Unavailable(result))
        {
            if (_members.TryGetValue(lobbyId, out var members)) _members[lobbyId] = members.Where(m => m != userId).ToArray();
            return;
        }
        throw new EosException($"Kicking a member failed ({result}).", result);
    }

    public async Task LeaveAsync(string lobbyId, CancellationToken ct)
    {
        var owned = _owned.TryRemove(lobbyId, out _);
        _members.TryRemove(lobbyId, out _);
        var result = await _runtime.CallAsync<Result>(done =>
        {
            if (owned)
            {
                var options = new DestroyLobbyOptions { LocalUserId = _runtime.User, LobbyId = lobbyId };
                Lobby.DestroyLobby(ref options, null, (ref DestroyLobbyCallbackInfo i) => done.TrySetResult(i.ResultCode));
            }
            else
            {
                var options = new LeaveLobbyOptions { LocalUserId = _runtime.User, LobbyId = lobbyId };
                Lobby.LeaveLobby(ref options, null, (ref LeaveLobbyCallbackInfo i) => done.TrySetResult(i.ResultCode));
            }
        }, ct).ConfigureAwait(false);
        if (result != Result.Success && !Unavailable(result)) throw new EosException($"Leaving the lobby failed ({result}).", result);
    }

    public IReadOnlyCollection<string> Members(string lobbyId) =>
        _members.TryGetValue(lobbyId, out var members) ? members
        : _searched.TryGetValue(lobbyId, out var found) ? found
        : [];

    public async Task<IReadOnlyList<LobbyListing>> SearchAsync(string bucket, CancellationToken ct)
    {
        var (result, listings, members) = await _runtime.CallAsync<(Result, List<LobbyListing>, Dictionary<string, string[]>)>(done =>
        {
            var create = new CreateLobbySearchOptions { MaxResults = 50 };
            var r = Lobby.CreateLobbySearch(ref create, out var search);
            if (r != Result.Success) { done.TrySetResult((r, [], [])); return; }
            var parameter = new LobbySearchSetParameterOptions
            {
                Parameter = new AttributeData { Key = LobbyInterface.SEARCH_BUCKET_ID, Value = bucket }, ComparisonOp = ComparisonOp.Equal,
            };
            r = search.SetParameter(ref parameter);
            if (r != Result.Success) { search.Release(); done.TrySetResult((r, [], [])); return; }
            var find = new LobbySearchFindOptions { LocalUserId = _runtime.User };
            search.Find(ref find, null, (ref LobbySearchFindCallbackInfo i) =>
            {
                var found = new List<LobbyListing>();
                var foundMembers = new Dictionary<string, string[]>();
                try
                {
                    if (i.ResultCode != Result.Success) { done.TrySetResult((i.ResultCode, found, foundMembers)); return; }
                    var countOptions = new LobbySearchGetSearchResultCountOptions();
                    var n = search.GetSearchResultCount(ref countOptions);
                    for (uint k = 0; k < n; k++)
                    {
                        var at = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = k };
                        if (search.CopySearchResultByIndex(ref at, out var details) != Result.Success || details == null) continue;
                        try
                        {
                            var infoOptions = new LobbyDetailsCopyInfoOptions();
                            if (details.CopyInfo(ref infoOptions, out var info) != Result.Success || info is not { } lobby || lobby.LobbyOwnerUserId == null) continue;
                            string id = lobby.LobbyId;
                            // A search result carries no member list (Epic returns none): its owner is the one
                            // member known, and Epic leaves out lobbies that have no owner.
                            var owner = lobby.LobbyOwnerUserId.ToString();
                            var listed = MembersOf(details);
                            foundMembers[id] = listed.Length > 0 ? listed : [owner];
                            if (LobbyListing.FromAttributes(id, owner, AttributesOf(details)) is { } listing) found.Add(listing);
                        }
                        finally { details.Release(); }
                    }
                    done.TrySetResult((Result.Success, found, foundMembers));
                }
                catch (Exception ex) { done.TrySetException(ex); }
                finally { search.Release(); }
            });
        }, ct).ConfigureAwait(false);
        if (result == Result.NotFound) listings = [];
        else if (result != Result.Success) throw new EosException($"Searching for games failed ({result}).", result);
        _searched = members;
        return listings;
    }

    public async Task<LobbyJoined> JoinAsync(string lobbyId, CancellationToken ct)
    {
        if (!_members.ContainsKey(lobbyId))
        {
            var result = await _runtime.CallAsync<Result>(done =>
            {
                var options = new JoinLobbyByIdOptions { LobbyId = lobbyId, LocalUserId = _runtime.User, PresenceEnabled = false };
                Lobby.JoinLobbyById(ref options, null, (ref JoinLobbyByIdCallbackInfo i) => done.TrySetResult(i.ResultCode));
            }, ct).ConfigureAwait(false);
            Check(result, "Joining the lobby");
        }
        var joined = await _runtime.RunAsync(() =>
        {
            var details = Details(lobbyId) ?? throw new LobbyUnavailableException("The joined lobby could not be read.");
            try
            {
                var owner = new LobbyDetailsGetLobbyOwnerOptions();
                var host = details.GetLobbyOwner(ref owner)?.ToString() ?? "";
                _members[lobbyId] = MembersOf(details);
                return new LobbyJoined(lobbyId, host, AttributesOf(details));
            }
            finally { details.Release(); }
        }).ConfigureAwait(false);
        return joined;
    }

    /// <summary>Links opened to this user on <paramref name="socketName"/>. A link to a lobby this
    /// user owns from someone its member list does not show yet waits (up to two seconds) for
    /// Epic's membership notice, which can arrive after the link: the transport above checks
    /// membership and would otherwise refuse a guest that just joined.</summary>
    public async IAsyncEnumerable<IncomingPeer> AcceptPeersAsync(string socketName, [EnumeratorCancellation] CancellationToken ct)
    {
        var hub = _runtime.Hub ?? throw new InvalidOperationException("Peer-to-peer is not open.");
        await foreach (var peer in hub.AcceptAsync(_runtime, socketName, ct).ConfigureAwait(false))
        {
            var lobbyId = _owned.Keys.FirstOrDefault(id => LobbySocket.NameFor(id) == socketName);
            if (lobbyId != null)
            {
                for (var i = 0; i < 20 && !Members(lobbyId).Contains(peer.PeerId); i++)
                {
                    await RefreshMembersAsync(lobbyId).ConfigureAwait(false);
                    if (Members(lobbyId).Contains(peer.PeerId)) break;
                    try { await Task.Delay(100, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { peer.Stream.Dispose(); yield break; }
                }
            }
            yield return peer;
        }
    }

    public Task<Stream> ConnectPeerAsync(string hostUserId, string socketName, CancellationToken ct)
    {
        var hub = _runtime.Hub ?? throw new InvalidOperationException("Peer-to-peer is not open.");
        return hub.ConnectAsync(hostUserId, socketName, ct);
    }

    /// <summary>Re-reads a joined lobby's members from Epic's copy (tests and the accept wait).</summary>
    internal Task<IReadOnlyCollection<string>> RefreshMembersAsync(string lobbyId) =>
        _runtime.RunAsync<IReadOnlyCollection<string>>(() => _members.ContainsKey(lobbyId) ? Refresh(lobbyId) : []);

    /// <summary>Whether a joined lobby is invite only (locked), as Epic's copy says.</summary>
    internal Task<bool> IsLockedAsync(string lobbyId) => _runtime.RunAsync(() =>
    {
        var details = Details(lobbyId);
        if (details == null) return false;
        try
        {
            var options = new LobbyDetailsCopyInfoOptions();
            return details.CopyInfo(ref options, out var info) == Result.Success && info?.PermissionLevel == LobbyPermissionLevel.Inviteonly;
        }
        finally { details.Release(); }
    });

    /// <summary>Leaves (or destroys) every lobby this backend is in and stops listening.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        foreach (var lobbyId in _members.Keys.ToList())
        {
            try { await LeaveAsync(lobbyId, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            catch (Exception) { }
        }
        try
        {
            await _runtime.RunAsync(() =>
            {
                Lobby.RemoveNotifyLobbyMemberStatusReceived(_statusNotify);
                Lobby.RemoveNotifyLobbyUpdateReceived(_updateNotify);
            }).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (Exception) { }
        _joins.Writer.TryComplete();
    }
}
