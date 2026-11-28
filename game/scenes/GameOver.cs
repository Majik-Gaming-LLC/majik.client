using Godot;
using FileAccess = Godot.FileAccess;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Ui;
using Majik.Client.Session;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>Game over (End.dc.html, right half): result, a few facts from the final board,
/// play again / change decks / review the log / menu. A fault says so plainly and can save the log.</summary>
public partial class GameOver : Control
{
    private static SessionHost Host => SessionHost.Instance;

    public override void _Ready()
    {
        Debug.MotionTrace.Mark("game-over", null);
        var r = Host.LastResult;
        if (r == null)
        {
            Host.GoTo(Screens.MainMenu);
            return;
        }
        var outcome = r.Ended.Outcome;
        // The loop safety net ends a runaway game as a draw (both players lose at once, CR 104.4a):
        // a draw in the neutral layout, but said to be an engine fault, with the log to save.
        var safetyNet = outcome == GameOutcome.Draw && r.SafetyNet != null;
        var centre = outcome switch
        {
            GameOutcome.Won => Tokens.VictoryCentre,
            GameOutcome.Lost => Tokens.DefeatCentre,
            _ => Tokens.DrawCentre,
        };
        AddChild(new TableBackground(centre, 0.5f, 0.42f).Full());

        var view = r.FinalView;
        var title = outcome switch
        {
            GameOutcome.Won => "Victory",
            GameOutcome.Lost => "Defeat",
            GameOutcome.Draw => "Draw",
            _ => "The engine stopped",
        };
        var reason = outcome switch
        {
            GameOutcome.Won when view.Opponent.Life <= 0 => "The bot's life reached 0.",
            GameOutcome.Won => "The bot lost the game.",
            GameOutcome.Lost when view.You.Life <= 0 => "Your life reached 0.",
            GameOutcome.Lost => "You lost the game.",
            GameOutcome.Draw when safetyNet => "The game was stopped as a draw because it stopped making progress. This is an engine fault.",
            GameOutcome.Draw when view.TurnNumber >= r.Options.MaxTurns => $"The game reached the {r.Options.MaxTurns}-turn limit.",
            GameOutcome.Draw => "The game was drawn.",
            _ => "The rules engine hit an error and the game could not continue. This is a defect, not your doing.",
        };
        var titleLabel = Label(title, V.ResultTitle, HorizontalAlignment.Center);
        var column = VBox(10,
            Label($"Turn {view.TurnNumber} · {r.Options.PlayerDeck} against {r.Options.BotDeck}", V.Eyebrow, HorizontalAlignment.Center),
            titleLabel,
            Label(reason, V.Small, HorizontalAlignment.Center, wrap: true).MinSize(560, 0));

        if (outcome == GameOutcome.Faulted)
        {
            var fault = new RichTextLabel { Text = r.Ended.FaultText ?? "(no details)", SelectionEnabled = true, FitContent = false }.MinSize(640, 160);
            column.AddChild(Panel(V.Info, fault));
        }
        else
        {
            var stats = HBox(12,
                Stat(view.You.Life.ToString(), "your life at the end"),
                Stat(view.Opponent.Life.ToString(), "the bot's life at the end"),
                Stat(view.TurnNumber.ToString(), "turns played"));
            stats.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            column.AddChild(Margin(stats, 0, 16, 0, 0));
        }

        var status = Label("", V.Muted, HorizontalAlignment.Center, wrap: true).MinSize(420, 0);
        var buttons = VBox(12,
            Button("Play again", V.Primary, PlayAgain, 64),
            Button("Change decks", V.Secondary, () => Host.GoTo(Screens.DeckSelect), 52),
            Button("Review the game log", V.Secondary, () => AddChild(new LogModal(r.Log)), 52),
            Button(outcome == GameOutcome.Faulted || safetyNet ? "Save the log to a file" : "Save the log", V.Secondary, () => status.Text = SaveLog(r), 52),
            Button("Back to menu", V.Secondary, () => Host.GoTo(Screens.MainMenu), 52)).MinSize(340, 0);
        buttons.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        column.AddChild(Spacer());
        column.AddChild(buttons);
        column.AddChild(status);
        AddChild(Margin(column, 80, 70, 80, 50).Full());
        buttons.GetChild<Button>(0).CallDeferred(Control.MethodName.GrabFocus);
    }

    private static Control Stat(string value, string caption) =>
        Panel(V.Info, VBox(2, Label(value, V.ModalTitle), Label(caption, V.Muted))).MinSize(170, 0);

    /// <summary>Same decks, a new seed.</summary>
    public void PlayAgain()
    {
        var o = Host.LastResult!.Options;
        var seed = Host.Args.Has("autoplay") ? o.Seed + 1 : System.Random.Shared.Next(1, 1_000_000);
        Host.StartLocalGame(o with { Seed = seed });
    }

    private static string SaveLog(MatchResult r)
    {
        var dir = "user://logs";
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var path = $"{dir}/game-{SessionHost.Now:yyyyMMdd-HHmmss}.txt";
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (f == null) return $"Could not write {path}.";
        f.StoreLine($"{r.Options.PlayerDeck} against {r.Options.BotDeck}, seed {r.Options.Seed}: {r.Ended.Outcome}");
        if (r.Ended.FaultText is { } fault) f.StoreLine("Fault: " + fault);
        if (r.SafetyNet is { } net) f.StoreLine("Loop safety net: " + net);
        foreach (var e in r.Log) f.StoreLine($"[{e.Seq}] {e.Text}");
        return "Saved to " + ProjectSettings.GlobalizePath(path);
    }
}

/// <summary>The game log in a modal.</summary>
public partial class LogModal : ModalShell
{
    public LogModal(IReadOnlyList<Presentation.Match.LogEntry> log)
    {
        PanelWidth = 720;
        Set("Game log", "What happened", $"{log.Count} entries, oldest first.");
        var text = new RichTextLabel { SelectionEnabled = true, ScrollFollowing = false }.MinSize(0, 480);
        text.Text = string.Join('\n', Presentation.Match.LogSections.Of(log)
            .SelectMany(sec => (sec.Header != null ? new[] { $"── {sec.Header} ──" } : []).Concat(sec.Lines.Select(e => e.Text))));
        Body.AddChild(text);
        AddButton("Close", V.Secondary, QueueFree);
        FocusFirstButton();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            QueueFree();
            GetViewport().SetInputAsHandled();
        }
    }
}
