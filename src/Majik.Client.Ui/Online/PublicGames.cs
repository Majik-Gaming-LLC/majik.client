using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Lobbies;

namespace Majik.Client.Ui.Online;

/// <summary>
/// The Play online screen's list of public games (pure, tested). <see cref="Update"/> is called
/// every frame: it takes in a finished search and starts the next one <see cref="RefreshEvery"/>
/// after the last one ended, so at most one search is ever in flight (the lobby service allows
/// about 30 searches, creates and joins a minute per user). The Refresh button searches at once,
/// or right after the search in flight.
/// </summary>
public sealed class PublicGames(Func<CancellationToken, Task<IReadOnlyList<LobbyListing>>> search, TimeProvider time)
{
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource _stop = new();
    private Task<IReadOnlyList<LobbyListing>>? _search;
    private DateTimeOffset? _lastEnded;
    private bool _wanted;
    private bool _searched;
    private bool _stopped;

    /// <summary>The games of the last search that worked, oldest first.</summary>
    public IReadOnlyList<LobbyListing> Games { get; private set; } = [];

    /// <summary>The last search failed (the list is the one before it).</summary>
    public bool Failed { get; private set; }

    public bool Searching => _search != null;

    /// <summary>The line over the list, or null when the list speaks for itself.</summary>
    public string? Status =>
        Failed ? OnlineCopy.EpicUnreachable
        : !_searched ? OnlineCopy.LookingForGames
        : Games.Count == 0 ? OnlineCopy.NoPublicGames
        : null;

    /// <summary>Takes in a finished search and starts one when due. True when the list or the
    /// status changed.</summary>
    public bool Update()
    {
        var changed = false;
        if (_search is { IsCompleted: true } done)
        {
            _search = null;
            _lastEnded = time.GetUtcNow();
            if (!_stopped)
            {
                if (done.IsCompletedSuccessfully)
                {
                    Games = done.Result.OrderBy(g => g.Since).ToList();
                    Failed = false;
                    _searched = true;
                }
                else Failed = true;
                changed = true;
            }
        }
        if (_search == null && !_stopped && (_wanted || _lastEnded is not { } last || time.GetUtcNow() - last >= RefreshEvery))
        {
            _wanted = false;
            Start();
        }
        return changed;
    }

    /// <summary>The Refresh button: search now, or right after the search in flight.</summary>
    public void Refresh()
    {
        if (_stopped) return;
        _wanted = true;
        Update();
    }

    /// <summary>Leaving the screen: cancels the search in flight and starts no more.</summary>
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        _stop.Cancel();
    }

    private void Start()
    {
        try { _search = search(_stop.Token); }
        catch (Exception ex) { _search = Task.FromException<IReadOnlyList<LobbyListing>>(ex); }
        // A faulted or cancelled search is read through IsCompletedSuccessfully; never left unobserved.
        _ = _search.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }
}

public enum InviteKind { Direct, Lobby }

/// <summary>A pasted invite of either kind: a lobby invite ("majik://eos/&lt;id&gt;#CODE") joins
/// through the lobby service; a direct one ("majik://host:port#CODE") over the address.</summary>
public sealed record PastedInvite(InviteKind Kind, Invite? Direct, LobbyInvite? Lobby)
{
    public static PastedInvite? Read(string? text, out string? error)
    {
        if (!InviteText.TryParse(text, out var direct, out var lobby, out error)) return null;
        return lobby != null ? new PastedInvite(InviteKind.Lobby, null, lobby) : new PastedInvite(InviteKind.Direct, direct, null);
    }
}
