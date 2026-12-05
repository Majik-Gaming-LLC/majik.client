#nullable enable
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Epic.OnlineServices;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Logging;
using Epic.OnlineServices.P2P;
using Epic.OnlineServices.Platform;
using Majik.Client.Session.Online;
using Result = Epic.OnlineServices.Result;

namespace Majik.Client.Online.Eos;

/// <summary>How a runtime logs in and connects.</summary>
/// <param name="CacheDirectory">Absolute path Epic may cache in (under Godot's user folder in the game).</param>
/// <param name="DisplayName">The player's name, cleaned as the handshake cleans it.</param>
/// <param name="HideIp">Send every link through Epic's relay, so peers never see this address.</param>
/// <param name="FreshDevice">Delete this OS user's device id first, for a new Epic user (only for
/// testing two users on one PC: every use burns a user).</param>
public sealed record EosOptions(string CacheDirectory, string DisplayName, bool HideIp, bool FreshDevice);

/// <summary>An Epic call failed for a reason other than the lobby being gone.</summary>
public sealed class EosException(string message, Result result) : Exception(message)
{
    public Result Result { get; } = result;
}

/// <summary>
/// One Epic platform, logged in with this OS user's device id (no Epic account). Every Epic call
/// runs on the one process-wide EOS thread (<see cref="EosThread"/>), which ticks every 2 ms and
/// wakes at once when work or a send is queued; callbacks fire inside the tick and complete tasks
/// whose continuations run on the thread pool. Nothing outside that thread touches an Epic handle,
/// so the rest of the client sees user ids as strings and data as bytes.
/// </summary>
public sealed class EosRuntime : IAsyncDisposable
{
    private readonly EosOptions _options;
    private PlatformInterface? _platform;
    private ProductUserId? _user;
    private ulong _authNotify;
    private Action? _tick;
    private int _disposed;

    private EosRuntime(EosOptions options) => _options = options;

    /// <summary>Whether this build carries Epic credentials (generated at build time).</summary>
    public static bool CredentialsAvailable => EosCredentials.Available;

    /// <summary>Receives Epic's own warnings and errors. They can name user or lobby ids, so never
    /// route them anywhere public.</summary>
    public static Action<string>? Log { get; set; }

    /// <summary>The logged-in Epic user (a product user id).</summary>
    public string LocalUserId { get; private set; } = "";

    /// <summary>Packets Epic refused because its outgoing queue was full (each retried next tick).</summary>
    public long LimitExceededCount => Hub?.LimitExceeded ?? 0;

    /// <summary>Whether the most recently established link went through Epic's relay.</summary>
    public bool? LastConnectionRelayed => Hub?.LastRelayed;

    internal EosP2PHub? Hub { get; private set; }

    internal PlatformInterface Platform => _platform ?? throw new ObjectDisposedException(nameof(EosRuntime));

    internal ProductUserId User => _user ?? throw new InvalidOperationException("Not logged in.");

    /// <summary>Creates the platform, logs in (creating the device id if needed) and opens P2P.
    /// Throws <see cref="InvalidOperationException"/> when the build has no credentials and
    /// <see cref="EosException"/> when Epic refuses.</summary>
    public static async Task<EosRuntime> StartAsync(EosOptions options, CancellationToken ct)
    {
        if (!CredentialsAvailable) throw new InvalidOperationException("This build has no online service credentials.");
        if (!Path.IsPathFullyQualified(options.CacheDirectory))
            throw new ArgumentException("The cache directory must be an absolute path.", nameof(options));
        Directory.CreateDirectory(options.CacheDirectory);
        var runtime = new EosRuntime(options);
        try
        {
            await runtime.RunAsync(runtime.CreatePlatform).WaitAsync(ct).ConfigureAwait(false);
            if (options.FreshDevice) await runtime.DeleteDeviceIdAsync(ct).ConfigureAwait(false);
            await runtime.LoginAsync(ct).ConfigureAwait(false);
            await runtime.RunAsync(runtime.OpenP2P).WaitAsync(ct).ConfigureAwait(false);
            return runtime;
        }
        catch
        {
            await runtime.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Has Epic delete this OS user's device id (Epic keeps it in its own per-user store,
    /// not in the cache folder), so the next <see cref="StartAsync"/> makes a new one and gets a
    /// new user. Signs nobody in and creates nothing; an id that does not exist is not an error.
    /// Dispose any runtime of this process first: its login would keep using the old user.
    /// Throws <see cref="InvalidOperationException"/> when the build has no credentials and
    /// <see cref="EosException"/> when Epic refuses.</summary>
    public static async Task ForgetDeviceIdAsync(string cacheDirectory, CancellationToken ct)
    {
        if (!CredentialsAvailable) throw new InvalidOperationException("This build has no online service credentials.");
        if (!Path.IsPathFullyQualified(cacheDirectory))
            throw new ArgumentException("The cache directory must be an absolute path.", nameof(cacheDirectory));
        Directory.CreateDirectory(cacheDirectory);
        var runtime = new EosRuntime(new EosOptions(cacheDirectory, "Player", HideIp: false, FreshDevice: false));
        try
        {
            await runtime.RunAsync(runtime.CreatePlatform).WaitAsync(ct).ConfigureAwait(false);
            await runtime.DeleteDeviceIdAsync(ct).ConfigureAwait(false);
        }
        finally { await runtime.DisposeAsync().ConfigureAwait(false); }
    }

    /// <summary>Runs <paramref name="onEosThread"/> on the EOS thread.</summary>
    public Task<T> RunAsync<T>(Func<T> onEosThread)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        EosThread.Post(() =>
        {
            try { done.TrySetResult(onEosThread()); }
            catch (Exception ex) { done.TrySetException(ex); }
        });
        return done.Task;
    }

    /// <summary>Runs <paramref name="onEosThread"/> on the EOS thread.</summary>
    public Task RunAsync(Action onEosThread) => RunAsync<bool>(() => { onEosThread(); return true; });

    /// <summary>Starts an asynchronous Epic call on the EOS thread; its callback (inside a tick, on
    /// the same thread) completes the task.</summary>
    internal Task<T> CallAsync<T>(Action<TaskCompletionSource<T>> start, CancellationToken ct)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        EosThread.Post(() =>
        {
            try
            {
                if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(EosRuntime));
                start(done);
            }
            catch (Exception ex) { done.TrySetException(ex); }
        });
        return done.Task.WaitAsync(ct);
    }

    /// <summary>Queues work on the EOS thread without waiting for it.</summary>
    internal static void Post(Action onEosThread) => EosThread.Post(onEosThread);

    private void CreatePlatform()
    {
        EosThread.EnsureInitialized();
        var options = new WindowsOptions
        {
            ProductId = EosCredentials.ProductId,
            SandboxId = EosCredentials.SandboxId,
            DeploymentId = EosCredentials.DeploymentId,
            ClientCredentials = new ClientCredentials { ClientId = EosCredentials.ClientId, ClientSecret = EosCredentials.ClientSecret },
            Flags = PlatformFlags.DisableOverlay,
            IsServer = false,
            CacheDirectory = _options.CacheDirectory,
            TickBudgetInMilliseconds = 0,
            RTCOptions = null, // no voice
        };
        _platform = PlatformInterface.Create(ref options)
                    ?? throw new EosException("Could not create the online service platform.", Result.UnexpectedError);
        var platform = _platform;
        _tick = () =>
        {
            platform.Tick();
            Hub?.Pump();
        };
        EosThread.AddTicker(_tick);
    }

    private async Task DeleteDeviceIdAsync(CancellationToken ct)
    {
        var result = await CallAsync<Result>(done =>
        {
            var options = new DeleteDeviceIdOptions();
            Platform.GetConnectInterface().DeleteDeviceId(ref options, null, (ref DeleteDeviceIdCallbackInfo i) => done.TrySetResult(i.ResultCode));
        }, ct).ConfigureAwait(false);
        if (result != Result.Success && result != Result.NotFound)
            throw new EosException("Could not reset the device id.", result);
    }

    private async Task LoginAsync(CancellationToken ct)
    {
        var created = await CallAsync<Result>(done =>
        {
            var options = new CreateDeviceIdOptions { DeviceModel = "PC" };
            Platform.GetConnectInterface().CreateDeviceId(ref options, null, (ref CreateDeviceIdCallbackInfo i) => done.TrySetResult(i.ResultCode));
        }, ct).ConfigureAwait(false);
        if (created != Result.Success && created != Result.DuplicateNotAllowed)
            throw new EosException("Could not create a device id.", created);

        var name = Handshake.CleanName(_options.DisplayName) ?? "Player";
        var (result, user, token) = await CallAsync<(Result, ProductUserId?, ContinuanceToken?)>(done =>
        {
            var options = new LoginOptions
            {
                Credentials = new Credentials { Type = ExternalCredentialType.DeviceidAccessToken, Token = null },
                UserLoginInfo = new UserLoginInfo { DisplayName = name },
            };
            Platform.GetConnectInterface().Login(ref options, null,
                (ref LoginCallbackInfo i) => done.TrySetResult((i.ResultCode, i.LocalUserId, i.ContinuanceToken)));
        }, ct).ConfigureAwait(false);
        if (result == Result.InvalidUser && token != null)
        {
            (result, user) = await CallAsync<(Result, ProductUserId?)>(done =>
            {
                var options = new CreateUserOptions { ContinuanceToken = token };
                Platform.GetConnectInterface().CreateUser(ref options, null, (ref CreateUserCallbackInfo i) => done.TrySetResult((i.ResultCode, i.LocalUserId)));
            }, ct).ConfigureAwait(false);
        }
        if (result != Result.Success || user == null) throw new EosException("Could not log in to the online service.", result);

        LocalUserId = await RunAsync(() =>
        {
            _user = user;
            if (_authNotify == 0)
            {
                var options = new AddNotifyAuthExpirationOptions();
                _authNotify = Platform.GetConnectInterface().AddNotifyAuthExpiration(ref options, null,
                    (ref AuthExpirationCallbackInfo i) => _ = ReloginAsync());
            }
            return user.ToString();
        }).ConfigureAwait(false);
    }

    /// <summary>The login is about to expire: log in again with the same device id.</summary>
    private async Task ReloginAsync()
    {
        try { await LoginAsync(CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) { Log?.Invoke("Re-login failed: " + ex.Message); }
    }

    private void OpenP2P()
    {
        var p2p = Platform.GetP2PInterface();
        var relay = new SetRelayControlOptions { RelayControl = _options.HideIp ? RelayControl.ForceRelays : RelayControl.AllowRelays };
        var r = p2p.SetRelayControl(ref relay);
        if (r != Result.Success) throw new EosException("Could not set the relay mode.", r);
        Hub = new EosP2PHub(p2p, User);
    }

    /// <summary>Closes every link and releases the platform (the process keeps Epic initialised:
    /// it cannot be initialised twice).</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            await RunAsync(() =>
            {
                Hub?.Shutdown();
                if (_authNotify != 0 && _platform != null) _platform.GetConnectInterface().RemoveNotifyAuthExpiration(_authNotify);
                _authNotify = 0;
                if (_tick != null) EosThread.RemoveTicker(_tick);
                _platform?.Release();
                _platform = null;
            }).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (Exception ex) { Log?.Invoke("Release failed: " + ex.Message); }
    }
}

/// <summary>
/// The one thread that makes every Epic call in the process: it runs queued work, then ticks each
/// live platform (and its P2P pump), and sleeps about 2 ms or until woken. Epic is initialised on
/// it once and never shut down (Epic cannot be initialised again in the same process).
/// </summary>
internal static class EosThread
{
    private static readonly ConcurrentQueue<Action> Work = new();
    private static readonly AutoResetEvent Signal = new(false);
    private static readonly List<Action> Tickers = new();
    private static readonly object StartLock = new();
    private static Thread? _thread;
    private static int _threadId;
    private static bool _initialized;

    public static bool IsCurrent => Environment.CurrentManagedThreadId == Volatile.Read(ref _threadId);

    public static void Post(Action work)
    {
        EnsureStarted();
        Work.Enqueue(work);
        Signal.Set();
    }

    /// <summary>Wakes the thread now (a send was queued).</summary>
    public static void Wake() => Signal.Set();

    /// <summary>EOS thread only.</summary>
    public static void AddTicker(Action tick) => Tickers.Add(tick);

    /// <summary>EOS thread only.</summary>
    public static void RemoveTicker(Action tick) => Tickers.Remove(tick);

    /// <summary>EOS thread only: initialises Epic once per process.</summary>
    public static void EnsureInitialized()
    {
        if (_initialized) return;
        var options = new InitializeOptions { ProductName = "Majik", ProductVersion = "1.0" };
        var r = PlatformInterface.Initialize(ref options);
        if (r != Result.Success && r != Result.AlreadyConfigured) throw new EosException("Could not start the online service.", r);
        LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Warning);
        LoggingInterface.SetCallback((ref LogMessage m) => EosRuntime.Log?.Invoke($"{m.Level} {m.Category}: {m.Message}"));
        _initialized = true;
    }

    private static void EnsureStarted()
    {
        if (_thread != null) return;
        lock (StartLock)
        {
            if (_thread != null) return;
            var thread = new Thread(Loop) { IsBackground = true, Name = "EOS" };
            thread.Start();
            _thread = thread;
        }
    }

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint period);

    private static void Loop()
    {
        Volatile.Write(ref _threadId, Environment.CurrentManagedThreadId);
        // A 2 ms wait needs a 1 ms system timer (Windows defaults to about 15.6 ms).
        if (OperatingSystem.IsWindows()) timeBeginPeriod(1);
        while (true)
        {
            while (Work.TryDequeue(out var work))
            {
                try { work(); }
                catch (Exception ex) { EosRuntime.Log?.Invoke("EOS work failed: " + ex.Message); }
            }
            foreach (var tick in Tickers.ToArray())
            {
                try { tick(); }
                catch (Exception ex) { EosRuntime.Log?.Invoke("EOS tick failed: " + ex.Message); }
            }
            Signal.WaitOne(2);
        }
    }
}
