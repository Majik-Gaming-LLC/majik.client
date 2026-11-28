using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>Match screen (placeholder): life totals, the prompt text, Pass and Concede.</summary>
public partial class Match : Control
{
    private MatchViewModel _vm = null!;
    private Label _status = null!;
    private Label _prompt = null!;
    private Button _pass = null!;
    private double _endedFor = -1;

    public override void _Ready()
    {
        if (SessionHost.Instance.ViewModel is not { } vm)
        {
            SessionHost.Instance.GoTo(Screens.MainMenu);
            return;
        }
        _vm = vm;
        AddChild(new TableBackground().Full());
        _status = Label("", V.Heading);
        _prompt = Label("", V.Sub, wrap: true);
        _pass = Button("Pass", V.Primary, () => _ = _vm.Submit(Intents.Pass()), 72);
        var concede = Button("Concede", V.Secondary, () => _ = _vm.Concede(), 44);
        AddChild(Margin(VBox(16, _status, _prompt, _pass, concede).MinSize(400, 0), 60, 60, 60, 60).Full());
        _vm.Changed += Render;
        Render();
    }

    public override void _ExitTree()
    {
        if (_vm != null) _vm.Changed -= Render;
    }

    private void Render()
    {
        var v = _vm.View;
        _status.Text = $"Turn {v.TurnNumber} · {v.Phase} · You {v.You.Life} · {v.Opponent.Name} {v.Opponent.Life}";
        _prompt.Text = (_vm.CurrentPrompt?.Text ?? "Waiting for the engine...") + (_vm.LastRejection is { } r ? $"\n{r}" : "");
        _pass.Disabled = _vm.CurrentPrompt is not PriorityPrompt;
        if (_vm.Ended != null && _endedFor < 0) _endedFor = 0;
    }

    /// <summary>Autoplay hook: stage and capture a screenshot for this prompt; true while busy.</summary>
    public bool TryDebugShot(PromptModel prompt, Debug.Screenshots? shots, ISet<string> seen) => false;

    public override void _Process(double delta)
    {
        if (_endedFor < 0) return;
        _endedFor += delta;
        if (_endedFor > 0.8)
        {
            _endedFor = double.MinValue;
            var host = SessionHost.Instance;
            host.FinishMatch(new MatchResult(_vm.Ended!, _vm.View, _vm.Log.ToList(), host.Options!));
        }
    }
}
