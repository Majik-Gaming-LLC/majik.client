using Godot;
using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Ui.Online;
#if MAJIK_EOS
using Majik.Client.Online.Eos;
#endif

namespace Majik.Client.Game.Autoload;

/// <summary>
/// Finds the lobby service for public and private games. A build made with Epic's SDK
/// (<c>MAJIK_EOS</c>) and credentials signs in with this OS user's device id the first time it is
/// asked; any other build, or a failed sign-in, has none, and <see cref="UnavailableReason"/> says
/// why in a line that points at Direct connect. One backend is kept for the app's life and made
/// again when the player's name or Hide my IP address changed (only between games) or after a
/// failed attempt. Main thread only.
/// Debug: <c>--fake-lobbies=N</c> (with <c>--autoplay</c> or <c>--gallery</c>) uses an in-memory
/// service with N public games by other players, <c>--fake-lobbies=unavailable</c> one that cannot
/// be reached; <c>--eos-fresh-device</c> signs in as a new Epic user with its own cache (a second
/// client on the same PC).
/// </summary>
public static class OnlineServices
{
    private static Task<ILobbyBackend?>? _backend;
    private static IAsyncDisposable? _owner;
    private static (string Name, bool HideIp)? _key;
    private static volatile string? _reason;
    private static volatile bool _retry;

    public static readonly TimeSpan SignInTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Why there is no lobby service (null while there is one or before the first ask).</summary>
    public static string? UnavailableReason => _reason;

    /// <summary>Whether this build was made with Epic's SDK.</summary>
    public static bool InBuild =>
#if MAJIK_EOS
        true;
#else
        false;
#endif

    /// <summary>The lobby service, or null (see <see cref="UnavailableReason"/>).</summary>
    public static Task<ILobbyBackend?> GetBackendAsync()
    {
        var host = SessionHost.Instance;
        var name = Handshake.CleanName(host.Settings.OnlineName) ?? "Player";
        var key = (name, host.Settings.HideIp);
        if (_backend != null)
        {
            if (!_backend.IsCompleted) return _backend;
            if (_key == key && !_retry) return _backend;
            Release();
        }
        _key = key;
        _retry = false;
        _reason = null;
        var fake = host.Args.Get("fake-lobbies") is { } f && (host.Args.Has("autoplay") || host.Args.Has("gallery")) ? f : null;
        // Godot paths are resolved here, on the main thread.
        var fresh = host.Args.Has("eos-fresh-device");
        var cache = ProjectSettings.GlobalizePath(fresh ? "user://eos-fresh" : "user://eos");
        _backend = fake != null ? FakeAsync(fake) : StartAsync(new SignIn(cache, name, key.HideIp, fresh));
        return _backend;
    }

    private sealed record SignIn(string CacheDirectory, string Name, bool HideIp, bool FreshDevice);

    private static Task<ILobbyBackend?> StartAsync(SignIn signIn)
    {
#if MAJIK_EOS
        if (!EosRuntime.CredentialsAvailable) return Unavailable(OnlineCopy.NoLobbiesInThisBuild, retry: false);
        FindEpicLibrary();
        return Task.Run<ILobbyBackend?>(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(SignInTimeout);
                var runtime = await EosRuntime.StartAsync(new EosOptions(signIn.CacheDirectory, signIn.Name, signIn.HideIp, signIn.FreshDevice), timeout.Token)
                    .ConfigureAwait(false);
                var backend = EosLobbyBackend.Create(runtime);
                _owner = new Owned(backend, runtime);
                return backend;
            }
            catch (EosException ex)
            {
                // The result names no id; the message is ours.
                GD.PushWarning($"[online] sign-in refused: {ex.Result}");
                return Fail(OnlineCopy.EpicSignInFailed);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[online] the online service could not be reached: {ex.GetType().Name}");
                return Fail(OnlineCopy.EpicUnreachable);
            }
        });
#else
        _ = signIn;
        return Unavailable(OnlineCopy.NoLobbiesInThisBuild, retry: false);
#endif
    }

#if MAJIK_EOS
    private static int _resolverSet;

    /// <summary>Godot loads the game's assemblies from memory in its own load context, which
    /// looks for native libraries in none of the game's folders: Epic's library is looked for
    /// next to the program (where release exports put it), in an export's data folder and in a
    /// project run's build folder.</summary>
    private static void FindEpicLibrary()
    {
        if (Interlocked.Exchange(ref _resolverSet, 1) != 0) return;
        var exeDir = System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        var folders = new List<string> { exeDir };
        if (System.IO.Directory.Exists(exeDir)) folders.AddRange(System.IO.Directory.GetDirectories(exeDir, "data_*"));
        foreach (var config in new[] { "Debug", "ExportDebug", "Release", "ExportRelease" })
            folders.Add(ProjectSettings.GlobalizePath($"res://.godot/mono/temp/bin/{config}"));
        // Absolute folders only: an export globalizes res:// to a relative path, which would be
        // looked up from the current directory (a planted DLL there must never load).
        folders.RemoveAll(f => f.Length == 0 || !System.IO.Path.IsPathFullyQualified(f));
        System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(EosRuntime).Assembly, (name, _, _) =>
        {
            if (!name.StartsWith("EOSSDK", StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
            var file = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll";
            foreach (var folder in folders)
            {
                var path = System.IO.Path.Combine(folder, file);
                if (System.IO.File.Exists(path) && System.Runtime.InteropServices.NativeLibrary.TryLoad(path, out var handle)) return handle;
            }
            return IntPtr.Zero;
        });
    }
#endif

    private static ILobbyBackend? Fail(string reason)
    {
        _reason = reason;
        _retry = true;
        return null;
    }

    private static Task<ILobbyBackend?> Unavailable(string reason, bool retry)
    {
        _reason = reason;
        _retry = retry;
        return Task.FromResult<ILobbyBackend?>(null);
    }

    /// <summary>An in-memory service: the local user plus <paramref name="spec"/> other players
    /// hosting public games (opened 1, 4, 12, ... minutes before <see cref="SessionHost.Now"/>).</summary>
    private static async Task<ILobbyBackend?> FakeAsync(string spec)
    {
        if (spec == "unavailable") return Fail(OnlineCopy.EpicUnreachable);
        var network = new FakeLobbyNetwork();
        var local = network.NewUser();
        var now = new DateTimeOffset(SessionHost.Now).ToUniversalTime();
        string[] names = ["Sam", "Alex", "Robin", "Kai", "Jo", "Mika", "Noor", "Tess"];
        int[] minutes = [1, 4, 12, 0, 25, 40, 61, 3];
        var count = int.TryParse(spec, out var n) ? Math.Clamp(n, 0, names.Length) : 3;
        for (var i = 0; i < count; i++)
        {
            var other = network.NewUser();
            await other.CreateAsync(LobbyVisibility.Public, LobbyBrowser.Bucket, new Dictionary<string, string>
            {
                [LobbyAttributes.Name] = names[i],
                [LobbyAttributes.Since] = now.AddMinutes(-minutes[i]).UtcDateTime.ToString(LobbyAttributes.SinceFormat, System.Globalization.CultureInfo.InvariantCulture),
                [LobbyAttributes.Code] = JoinCode.New(),
                [LobbyAttributes.State] = LobbyAttributes.Open,
            }, CancellationToken.None).ConfigureAwait(false);
        }
        return local;
    }

    /// <summary>The folder Epic caches in for this player (<c>user://eos</c>), resolved on the main thread.</summary>
    public static string CacheDirectory => ProjectSettings.GlobalizePath("user://eos");

    /// <summary>Settings > Forget my online id: leaves every lobby and signs out, has Epic delete this
    /// computer's device id (a new id and user at the next sign-in), deletes the cache folder, and
    /// returns the line to show. Epic builds only (see <see cref="InBuild"/>). Main thread to start.</summary>
    public static Task<string> ForgetOnlineIdAsync()
    {
        var cache = CacheDirectory;
        var backend = _backend;
        var owner = _owner;
        _backend = null;
        _owner = null;
        _key = null;
        _reason = null;
        _retry = false;
        return Task.Run(() => ForgetOnlineId.RunAsync(
            async () =>
            {
                if (backend == null) return;
                try
                {
                    if (owner != null) await owner.DisposeAsync().ConfigureAwait(false);
                    else if (await backend.ConfigureAwait(false) is { } b) await b.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception) { /* the id is deleted next whatever state the old session was in */ }
            },
            async ct =>
            {
#if MAJIK_EOS
                if (!EosRuntime.CredentialsAvailable) return; // nothing was ever signed in
                FindEpicLibrary();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(SignInTimeout);
                await EosRuntime.ForgetDeviceIdAsync(cache, timeout.Token).ConfigureAwait(false);
#else
                await Task.CompletedTask.ConfigureAwait(false);
#endif
            },
            cache, CancellationToken.None));
    }

    /// <summary>Stops using the backend (leaving its lobbies) in the background.</summary>
    private static void Release()
    {
        var backend = _backend;
        var owner = _owner;
        _backend = null;
        _owner = null;
        if (backend == null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                if (owner != null) await owner.DisposeAsync().ConfigureAwait(false);
                else if (await backend.ConfigureAwait(false) is { } b) await b.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception) { }
        });
    }

    /// <summary>Leaves every lobby and signs out (quitting); bounded by the caller.</summary>
    public static Task ShutdownAsync()
    {
        var backend = _backend;
        var owner = _owner;
        _backend = null;
        _owner = null;
        if (backend is not { IsCompletedSuccessfully: true }) return Task.CompletedTask;
        return Task.Run(async () =>
        {
            if (owner != null) await owner.DisposeAsync().ConfigureAwait(false);
            else if (backend.Result is { } b) await b.DisposeAsync().ConfigureAwait(false);
        });
    }

    /// <summary>The backend and the runtime it runs on, disposed in that order.</summary>
    private sealed class Owned(IAsyncDisposable backend, IAsyncDisposable runtime) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try { await backend.DisposeAsync().ConfigureAwait(false); }
            finally { await runtime.DisposeAsync().ConfigureAwait(false); }
        }
    }
}
