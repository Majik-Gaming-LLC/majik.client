using System.Diagnostics;
using Majik.Client.Session;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;

namespace Majik.Client.Online.Eos.Tests;

/// <summary>Real-Epic tests open Epic's P2P sockets, so they run only on request (#124):
/// <c>MAJIK_EOS_TESTS=1</c> (the build already needs <c>EOS_SDK_DIR</c>) and a credentials file.</summary>
public static class EosOptIn
{
    public const string Variable = "MAJIK_EOS_TESTS";

    public static bool Requested => Environment.GetEnvironmentVariable(Variable) == "1";

    /// <summary>Why the real-Epic tests are skipped, or null when they should run.</summary>
    public static string? SkipReason(bool requested, bool credentialsAvailable) =>
        !requested ? $"Opt-in: set {Variable}=1 (and EOS_SDK_DIR) to run the tests that talk to Epic; they open network sockets."
        : !credentialsAvailable ? "No EOS credentials file at build time (EOS_CREDENTIALS, default <user profile>/.majik/eos-dev.json)."
        : null;

    public static string? SkipReason() => SkipReason(Requested, EosRuntime.CredentialsAvailable);
}

/// <summary>A test that talks to Epic: skipped unless opted in with MAJIK_EOS_TESTS=1 and the
/// build found a credentials file.</summary>
public sealed class EosFactAttribute : FactAttribute
{
    public EosFactAttribute() => Skip = EosOptIn.SkipReason();
}

/// <summary>The real-Epic tests run one at a time (they share two logged-in users and Epic's
/// rate limits) and never alongside anything else.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EosCollection : ICollectionFixture<EosPair>
{
    public const string Name = "Eos";
}

/// <summary>Two users logged in to Epic in this process: the host reuses this OS user's device
/// id; the guest deletes it and makes a new one, which gives it a different user (the host's
/// session is unaffected). Started host first, so the two never race for the device id.</summary>
public sealed class EosPair : IAsyncLifetime
{
    public EosRuntime Host { get; private set; } = null!;
    public EosRuntime Guest { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (EosOptIn.SkipReason() != null) return;
        (Host, Guest) = await StartPairAsync(hideIp: false, freshHost: false);
    }

    /// <summary>Starts a host then a guest runtime with distinct users.</summary>
    public static async Task<(EosRuntime Host, EosRuntime Guest)> StartPairAsync(bool hideIp, bool freshHost)
    {
        var host = await EosRuntime.StartAsync(Options("Host", hideIp, freshHost), default);
        try
        {
            var guest = await EosRuntime.StartAsync(Options("Guest", hideIp, freshDevice: true), default);
            return (host, guest);
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    public static EosOptions Options(string name, bool hideIp, bool freshDevice) =>
        new(Path.Combine(Path.GetTempPath(), "majik-eos-tests", Guid.NewGuid().ToString("N")), name, hideIp, freshDevice);

    public async Task DisposeAsync()
    {
        if (Guest != null) await Guest.DisposeAsync();
        if (Host != null) await Host.DisposeAsync();
    }
}

internal static class Eventually
{
    /// <summary>Waits (real time) until <paramref name="condition"/> holds.</summary>
    public static async Task True(Func<bool> condition, TimeSpan within, string because = "")
    {
        var until = Stopwatch.StartNew();
        while (!condition())
        {
            if (until.Elapsed > within) throw new TimeoutException($"Condition never held. {because}");
            await Task.Delay(20);
        }
    }
}

/// <summary>What one seat did in a scripted game.</summary>
internal sealed class SeatResult
{
    public readonly List<string> Problems = new();
    public EndedMessage? Ended;
    public int Answers;
}

/// <summary>Plays one seat of a two-human game to the end with the scripted player.</summary>
internal static class ScriptedSeat
{
    public static async Task<SeatResult> PlayAsync(IGameSession session, Func<int, Task>? afterAnswer = null)
    {
        var answerer = new SimplePromptAnswerer(AnswerPolicy.Active);
        var result = new SeatResult();
        var silence = Stopwatch.StartNew();
        var limit = TimeSpan.FromSeconds(90);
        while (silence.Elapsed < limit)
        {
            if (!session.TryDequeue(out var message))
            {
                await Task.Delay(2);
                continue;
            }
            silence.Restart();
            switch (message)
            {
                case PromptMessage p:
                    var state = session.GetState();
                    if (state == null) { result.Problems.Add("no state at a prompt"); return result; }
                    GameCommand command;
                    try { command = answerer.Answer(p.Prompt, state); }
                    catch (UnanswerablePromptException ex) { result.Problems.Add($"unanswerable: {ex.Reason}"); return result; }
                    var submitted = await session.SubmitAsync(command).WaitAsync(limit);
                    if (!submitted.Accepted)
                    {
                        if (submitted.RejectionReason == "The game has ended.") break;
                        result.Problems.Add($"{command.GetType().Name} rejected: {submitted.RejectionReason}");
                        return result;
                    }
                    result.Answers++;
                    if (afterAnswer != null) await afterAnswer(result.Answers);
                    break;
                case EndedMessage ended:
                    result.Ended = ended;
                    return result;
            }
        }
        result.Problems.Add($"silence for {limit.TotalSeconds:F0} s after {result.Answers} answers");
        return result;
    }
}

/// <summary>A guest transport that counts the links it opened (a resume opens another).</summary>
internal sealed class CountingGuest(LobbyGuestTransport inner) : Majik.Client.Session.Online.Transport.IGuestTransport
{
    private int _opened;
    public int Opened => Volatile.Read(ref _opened);

    public async Task<Stream> ConnectAsync(CancellationToken ct)
    {
        var s = await inner.ConnectAsync(ct);
        Interlocked.Increment(ref _opened);
        return s;
    }
}
