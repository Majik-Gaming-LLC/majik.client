using Majik.Client.Session.Tests.Online;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>A game that waits on something the seat never answers fails fast and says what it was
/// waiting on (#88), instead of hanging the whole test run.</summary>
public class UnansweredPromptGuardTests
{
    [Fact]
    public async Task ASubmitThatNeverReturns_FailsNamingThePrompt()
    {
        var session = new StuckSession();
        var log = await TwoSeatGame.PlaySeatAsync(session, new SimplePromptAnswerer(), silenceLimit: TimeSpan.FromMilliseconds(300));
        log.Problems.Should().ContainSingle().Which.Should().Contain("Prompt[").And.Contain("within");
    }

    [Fact]
    public async Task ASilentEngine_FailsNamingTheLastMessage()
    {
        var session = new StuckSession { OnlyAnEvent = true };
        var log = await TwoSeatGame.PlaySeatAsync(session, new SimplePromptAnswerer(), silenceLimit: TimeSpan.FromMilliseconds(300));
        log.Problems.Should().ContainSingle().Which.Should().Contain("silence").And.Contain("Event[");
    }

    /// <summary>Raises one priority prompt; the engine never reacts to any answer.</summary>
    private sealed class StuckSession : IGameSession
    {
        private int _sent;
        public bool OnlyAnEvent { get; init; }
        public Guid ViewerId { get; } = Guid.NewGuid();
        public GameStateDto? GetState() => State();
        public bool TryDequeue(out SessionMessage message)
        {
            message = null!;
            if (Interlocked.Exchange(ref _sent, 1) != 0) return false;
            message = OnlyAnEvent
                ? new EventMessage(new EventDto(Guid.NewGuid(), "TurnStartedEvent", DateTime.UtcNow, default))
                : new PromptMessage(new PromptDto(Guid.NewGuid(), ViewerId, [nameof(PassPriorityCommand)]));
            return true;
        }
        public Task<SubmitResult> SubmitAsync(GameCommand command, CancellationToken ct = default) => new TaskCompletionSource<SubmitResult>().Task;
        public Task ConcedeAsync() => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        private GameStateDto State()
        {
            var z = new ZoneDto([]);
            var me = new PlayerDto(ViewerId, "Me", 20, false, ManaPoolDto.Empty, z, z, z, z, z);
            return new GameStateDto(Guid.NewGuid(), 1, "PreCombatMain", ViewerId, [me], [], ViewerId);
        }
    }
}
