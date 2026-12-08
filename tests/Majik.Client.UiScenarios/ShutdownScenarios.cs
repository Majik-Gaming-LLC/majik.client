using Majik.Client.UiScenarios.Driver;
using Xunit.Abstractions;

namespace Majik.Client.UiScenarios;

/// <summary>
/// Quitting leaves no Godot resource for a finalizer (#200). The client holds its finalizer thread
/// at quit in a scripted run, so one that is left is always named by the engine.
/// </summary>
public sealed class ShutdownScenarios(ClientProcess client, ITestOutputHelper output) : ScenarioTest(client, output)
{
    [UiScenarioFact]
    public void QuitWithBakedFacesOnScreen_ExitsCleanly()
    {
        // Two screens in one client: the first one's faces are already dropped, the second's are live.
        using (Launch(new() { Board = Boards.LibrarySearch })) { }
        using var app = Launch(new() { Board = Boards.TargetWithStack });

        var (exitCode, printed) = Client.QuitAndWait(TimeSpan.FromSeconds(30));

        printed.Should().NotContain(line => line.Contains("Leaked unsafe reference", StringComparison.Ordinal));
        printed.Should().Contain(line => line.StartsWith("[shutdown] checking", StringComparison.Ordinal), "the check ran");
        printed.Should().Contain(line => line.StartsWith("[faces] ", StringComparison.Ordinal), "faces were baked, so there was something to release");
        exitCode.Should().Be(0);
    }
}
