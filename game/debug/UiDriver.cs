using Godot;
using Majik.Client.Game.Table;
using Majik.Client.Game.Table.Prompts;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Core.Api.Commands;
using MatchScreen = Majik.Client.Game.Scenes.Match;

namespace Majik.Client.Game.Debug;

/// <summary>How the driver reaches a control: the mouse (move, press, release at its centre) or
/// the keyboard only (Tab until it has focus, then Enter; Space for the big button, Esc to cancel).</summary>
public enum DriveInput { Mouse, Keyboard }

/// <summary>A click (or key) a player would make that did not work.</summary>
public sealed record DriverFailure(string Frame, string PromptKind, string Target, string NodePath, string Reason, string? Screenshot);

/// <summary>
/// Layer 2 of the visual check (debug only): answers a prompt the way a player would. It is told
/// WHAT to answer (a <see cref="GameCommand"/> from the scripted answerer, used only for its ids),
/// finds the on-screen control for each id, and sends real input events through the viewport.
/// A control that is missing, hidden, disabled, covered at its centre, unreachable by Tab, or a
/// click that produces no command (or a different one) is a <see cref="DriverFailure"/>; the
/// answer is then submitted directly so the game can go on.
/// </summary>
public partial class UiDriver : Node
{
    private readonly DriveInput _input;
    private readonly Func<string, string?> _capture;
    private MatchScreen? _match;
    private MatchViewModel? _vm;
    private PromptModel? _prompt;
    private GameCommand? _want;
    private readonly Queue<Step> _steps = new();
    private Step? _current;
    private int _phase;
    private int _frames;
    private double _wait;
    private int _tabs;
    private GameCommand? _sent;
    private string _frame = "";

    public UiDriver(DriveInput input, Func<string, string?> capture)
    {
        _input = input;
        _capture = capture;
    }

    public DriveInput Input => _input;
    public bool Busy => _phase != 0;
    public List<DriverFailure> Failures { get; } = new();

    /// <summary>Prompt kind → answers driven through the screen.</summary>
    public SortedDictionary<string, int> Exercised { get; } = new();

    /// <summary>Prompt kinds the client answered itself (auto-pass) before the driver acted.</summary>
    public SortedDictionary<string, int> AutoAnswered { get; } = new();

    /// <summary>A step: find the control to act on (null = not on screen), and how.</summary>
    private sealed record Step(string What, Func<Control?> Find, bool OnlyIfUnanswered = false, Key? Key = null);

    public void Drive(MatchScreen match, MatchViewModel vm, PromptModel prompt, GameCommand want, string frame)
    {
        _match = match;
        _vm = vm;
        _prompt = prompt;
        _want = want;
        _frame = frame;
        _sent = null;
        _steps.Clear();
        _current = null;
        vm.Submitted -= OnSubmitted;
        vm.Submitted += OnSubmitted;
        foreach (var s in Plan(prompt, want)) _steps.Enqueue(s);
        _phase = 1; // settle
        _frames = 0;
        _wait = 0;
    }

    private void OnSubmitted(GameCommand c) => _sent ??= c;

    private static string KindOf(PromptModel p) => p.GetType().Name.Replace("Prompt", "");

    // ── What to press for an answer ──────────────────────────────────────
    private IEnumerable<Step> Plan(PromptModel prompt, GameCommand want)
    {
        var primary = new Step("the primary action", () => _match!.Cluster.Primary, Key: Key.Space);
        var modalPrimary = new Step("the modal's main button", ModalPrimary);
        Step CardOrTile(Guid id) => new($"card {NameOf(id)}", () => (Control?)Tile(id) ?? Card(id));
        Step Tagged(string tag, string what) => new(what, () => ByTag(tag));

        switch (want)
        {
            case PassPriorityCommand:
                yield return primary;
                break;
            case PlayLandCommand l:
                yield return CardOrTile(l.LandInstanceId);
                break;
            case CastSpellCommand c:
                yield return CardOrTile(c.CardInstanceId);
                break;
            case ActivateAbilityCommand a:
                yield return CardOrTile(a.PermanentInstanceId);
                yield return Tagged($"ability:{a.AbilityId}|", "its ability in the menu") with { OnlyIfUnanswered = true };
                break;
            case ActivateLoyaltyAbilityCommand a:
                yield return CardOrTile(a.PermanentInstanceId);
                yield return Tagged($"ability:{a.LoyaltyAbilityId}|", "its ability in the menu") with { OnlyIfUnanswered = true };
                break;
            case ActivateManaAbilityCommand m:
                yield return CardOrTile(m.PermanentInstanceId);
                yield return new Step("its mana ability in the menu", () => ByTagPrefix("ability:", $"|{m.Color}")) { OnlyIfUnanswered = true };
                break;
            case MulliganCommand m:
                yield return new Step(m.Keep ? "Keep hand" : "Mulligan", () => ModalButton(m.Keep ? "Keep hand" : "Mulligan"));
                break;
            case ChooseCardsToBottomCommand b:
                foreach (var id in b.CardInstanceIds) yield return CardOrTile(id);
                yield return modalPrimary;
                break;
            case ChooseTargetsCommand t:
                foreach (var id in t.TargetInstanceIds)
                    yield return new Step($"target {NameOf(id)}", () => Player(id) ?? Card(id) ?? Tile(id)) { OnlyIfUnanswered = true };
                yield return primary with { OnlyIfUnanswered = true };
                break;
            case ChooseXCommand x:
                foreach (var s in StepTo("", x.X)) yield return s;
                yield return modalPrimary;
                break;
            case ChooseModeCommand m:
                yield return Tagged($"mode:{m.ModeIndex}", $"mode {m.ModeIndex}");
                break;
            case ChooseManaCommand { SourceInstanceIds.Count: 0 }:
                yield return primary;
                break;
            case ChooseManaCommand pay:
                foreach (var id in pay.SourceInstanceIds) yield return CardOrTile(id);
                yield return primary with { OnlyIfUnanswered = true };
                break;
            case CancelCastCommand:
                yield return new Step("Cancel", () => _match!.Cluster.Secondary.FirstOrDefault(b => b.Text.StartsWith("Cancel", StringComparison.Ordinal)), Key: Key.Escape);
                break;
            case DeclareAttackersCommand a:
                foreach (var d in a.Attackers) yield return CardOrTile(d.AttackerInstanceId);
                yield return primary;
                break;
            case DeclareBlockersCommand b:
                foreach (var d in b.Blockers)
                {
                    yield return CardOrTile(d.BlockerInstanceId);
                    yield return CardOrTile(d.AttackerInstanceId);
                }
                yield return primary;
                break;
            case OrderTriggersCommand o:
                foreach (var s in Reorder(o.StackObjectIdsInOrder)) yield return s;
                yield return modalPrimary;
                break;
            case ChooseScryCommand s:
                foreach (var id in s.ToBottomInstanceIds) yield return CardOrTile(id);
                yield return modalPrimary;
                break;
            case ChooseSurveilCommand s:
                foreach (var id in s.ToGraveyardInstanceIds) yield return CardOrTile(id);
                yield return modalPrimary;
                break;
            case ChooseLibraryPickCommand { SelectedInstanceId: Guid id }:
                yield return CardOrTile(id);
                yield return modalPrimary;
                break;
            case ChooseLibraryPickCommand:
                yield return new Step("Find nothing", () => ModalButton("Find nothing"));
                break;
            case ChooseFromRevealedCommand { InstanceId: Guid id }:
                yield return CardOrTile(id);
                yield return modalPrimary;
                break;
            case ChooseFromRevealedCommand:
                yield return new Step("Take nothing", () => ModalButton("Take nothing"));
                break;
            case ChooseYesNoCommand y when prompt is YesNoPrompt q:
                yield return new Step(y.Answer ? q.YesLabel : q.NoLabel, () => ModalButton(y.Answer ? q.YesLabel : q.NoLabel));
                break;
            case ChoiceCommand { YesNo: var yes } when prompt is ChoicePrompt { IsYesNo: true }:
                yield return new Step(yes ? "Yes" : "No", () => ModalButtons().FirstOrDefault(b => !b.Disabled && (yes ? IsPrimary(b) : !IsPrimary(b))));
                break;
            case ChoiceCommand c:
                foreach (var id in c.SelectedInstanceIds) yield return CardOrTile(id) with { Find = () => (Control?)ByTag(id.ToString()) ?? Tile(id) };
                yield return modalPrimary with { OnlyIfUnanswered = true };
                break;
            case ChooseDamageDivisionCommand d:
                foreach (var a in d.Allocations) foreach (var s in StepTo($":{a.TargetId}", a.Amount)) yield return s;
                yield return modalPrimary;
                break;
            default:
                yield return new Step($"(no on-screen mapping for {want.GetType().Name})", () => null);
                break;
        }
    }

    /// <summary>Steps that press + / - until the value labelled "value{tag}" reads <paramref name="target"/>
    /// (decided one press at a time, from what the screen shows).</summary>
    private IEnumerable<Step> StepTo(string tag, int target)
    {
        for (var i = 0; i < 40; i++)
            yield return new Step($"the stepper towards {target}", () =>
            {
                if (ByTag("value" + tag) is not Label l || !int.TryParse(l.Text, out var v) || v == target) return Skip;
                return ByTag((v < target ? "plus" : "minus") + tag);
            });
    }

    /// <summary>Up presses (one per step, from the order on screen) until the list matches.</summary>
    private IEnumerable<Step> Reorder(IReadOnlyList<Guid> order)
    {
        for (var i = 0; i < 30; i++)
            yield return new Step("Up to reorder", () =>
            {
                if (_prompt is not OrderTriggersPrompt t) return Skip;
                var shown = ShownOrder(t);
                for (var k = 1; k < shown.Count; k++)
                    if (order.ToList().IndexOf(shown[k]) < order.ToList().IndexOf(shown[k - 1])) return ByTag($"up:{k}");
                return Skip;
            });
    }

    // The trigger rows in screen order, by their "N." label and text.
    private List<Guid> ShownOrder(OrderTriggersPrompt t)
    {
        var labels = ModalLayer.FindChildren("*", nameof(Label), true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text).ToList();
        var result = new List<(int, Guid)>();
        foreach (var x in t.Triggers)
        {
            var text = $"{x.SourceName}: {x.Text}";
            var at = labels.IndexOf(text);
            if (at >= 0) result.Add((at, x.TriggerId));
        }
        return result.OrderBy(r => r.Item1).Select(r => r.Item2).ToList();
    }

    /// <summary>A sentinel: this step has nothing left to do.</summary>
    private static readonly Control Skip = new();

    // ── Finding controls ─────────────────────────────────────────────────
    private Control ModalLayer => _match!.ModalLayer;

    private IEnumerable<Node> All(Node root)
    {
        foreach (var c in root.GetChildren())
        {
            if (c.IsQueuedForDeletion()) continue;
            yield return c;
            foreach (var d in All(c)) yield return d;
        }
    }

    private CardNode? Card(Guid id) => _match!.Board.NodeOf(id);

    private Control? Tile(Guid id) => All(ModalLayer).OfType<Control>()
        .FirstOrDefault(c => c.IsVisibleInTree() && c.HasMeta(ModalController.AnswerMeta) && (string)c.GetMeta(ModalController.AnswerMeta) == id.ToString()) is CardTile t
        ? t.GetChildren().OfType<CardNode>().FirstOrDefault() : null;

    private Control? ByTag(string tag) => All(ModalLayer).OfType<Control>()
        .FirstOrDefault(c => c.IsVisibleInTree() && c.HasMeta(ModalController.AnswerMeta) && (string)c.GetMeta(ModalController.AnswerMeta) == tag) is { } found
        ? found is CardTile t ? t.GetChildren().OfType<CardNode>().FirstOrDefault() : found : null;

    private Control? ByTagPrefix(string prefix, string suffix) => All(ModalLayer).OfType<Control>()
        .FirstOrDefault(c => c.IsVisibleInTree() && c.HasMeta(ModalController.AnswerMeta)
            && ((string)c.GetMeta(ModalController.AnswerMeta)) is var s && s.StartsWith(prefix, StringComparison.Ordinal) && s.EndsWith(suffix, StringComparison.Ordinal));

    private Control? Player(Guid id)
    {
        var v = _vm!.View;
        return id == v.You.Id ? _match!.YourPlate.LifeRing : id == v.Opponent.Id ? _match!.OppPlate.LifeRing : null;
    }

    private IEnumerable<Button> ModalButtons() => All(ModalLayer).OfType<Button>().Where(b => b.IsVisibleInTree() && !b.HasMeta(ModalController.AnswerMeta));

    private static bool IsPrimary(Button b) => b.ThemeTypeVariation == Theme.NightglassTheme.V.Primary;

    private Control? ModalPrimary() => ModalButtons().FirstOrDefault(IsPrimary);

    private Control? ModalButton(string text) => ModalButtons().FirstOrDefault(b => b.Text == text);

    private string NameOf(Guid id)
    {
        if (_match!.Board.NodeOf(id) is { } n && n.Face.Name.Length > 0) return n.Face.Name;
        var v = _vm!.View;
        return id == v.You.Id ? "You" : id == v.Opponent.Id ? v.Opponent.ShortName : id.ToString()[..8];
    }

    // ── Running the steps ────────────────────────────────────────────────
    public override void _Process(double delta)
    {
        if (_phase == 0 || _vm == null || _match == null) return;
        _frames++;
        _wait += delta;
        switch (_phase)
        {
            case 1: // settle: let moves finish before measuring where to click
                if (_sent != null) { Count(AutoAnswered); _auto = true; _phase = 4; _wait = 0; return; }
                if (_frames < 4 || _wait < 0.3 || _match.Board.LiveNodes.Any(n => n.IsMoving)) return;
                _phase = 2;
                NextStep();
                break;
            case 2: // act on the current step
                Act();
                break;
            case 3: // a step was sent: give the UI a few frames to react
                if (_frames < 3) return;
                NextStep();
                break;
            case 4: // every step done: wait for the command, then for the prompt to change
                if (_sent == null)
                {
                    if (_wait < 4) return;
                    Fail(_current?.What ?? "the answer", null, "no command was submitted within 4 s of the last input");
                    return;
                }
                if (_wait > 10 || !ReferenceEquals(_vm.CurrentPrompt, _prompt) || _vm.LastRejection != null || _vm.Ended != null)
                {
                    if (_vm.LastRejection != null && ReferenceEquals(_vm.CurrentPrompt, _prompt))
                        GD.Print($"[via-ui] refused after input: {_vm.LastRejection}");
                    Finish();
                }
                break;
        }
    }

    private void NextStep()
    {
        _frames = 0;
        _wait = 0;
        _tabs = 0;
        while (_steps.Count > 0)
        {
            var s = _steps.Dequeue();
            if (s.OnlyIfUnanswered && _sent != null) continue;
            _current = s;
            _phase = 2;
            return;
        }
        _phase = 4;
        _wait = 0;
        if (_sent != null) Verify();
    }

    private void Act()
    {
        var step = _current!;
        if (_sent != null && step.OnlyIfUnanswered) { NextStep(); return; }
        if (_input == DriveInput.Keyboard && step.Key is Key key)
        {
            SendKey(key);
            _phase = 3;
            _frames = 0;
            return;
        }
        var target = step.Find();
        if (ReferenceEquals(target, Skip)) { NextStep(); return; }
        if (target == null || !GodotObject.IsInstanceValid(target))
        {
            // A step that follows an answer the UI already sent (a menu that never opened because
            // the card had one ability) is not needed.
            if (_sent != null) { NextStep(); return; }
            Fail(step.What, null, "no control for it on screen");
            return;
        }
        if (!target.IsVisibleInTree()) { Fail(step.What, target, "its control is hidden"); return; }
        if (target is BaseButton { Disabled: true }) { Fail(step.What, target, "its control is disabled"); return; }
        if (_input == DriveInput.Mouse) Click(step, target);
        else Tab(step, target);
    }

    private int _clickStage;
    private bool _auto;

    /// <summary>Where a player would click: the centre, and for a card also the parts that stay
    /// visible when it is covered (a hand card's left strip and top, a stacked card's bottom edge).</summary>
    private static readonly Vector2[] CardPoints =
        [new(0.5f, 0.5f), new(0.12f, 0.3f), new(0.12f, 0.12f), new(0.5f, 0.1f), new(0.3f, 0.2f), new(0.88f, 0.3f), new(0.5f, 0.92f), new(0.12f, 0.6f)];

    private int _point;

    private void Click(Step step, Control target)
    {
        var points = target is CardNode ? CardPoints : [new Vector2(0.5f, 0.5f)];
        var at = PointInWindow(target, points[_point], out var window);
        if (_clickStage == 0)
        {
            Send(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            _clickStage = 1;
            return;
        }
        if (_clickStage == 1)
        {
            // Hit test: the control under the point must be the target (or inside it).
            var hovered = window.GuiGetHoveredControl();
            _clickStage = 0;
            if (hovered == null || (hovered != target && !target.IsAncestorOf(hovered) && !hovered.IsAncestorOf(target)))
            {
                if (++_point < points.Length) return; // try the next visible part
                _point = 0;
                Fail(step.What, target, $"covered everywhere a player would click (last by {(hovered == null ? "nothing that takes the mouse" : hovered.GetPath().ToString())})");
                return;
            }
            _point = 0;
            Send(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true });
            Send(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = false });
            _phase = 3;
            _frames = 0;
        }
    }

    private void Tab(Step step, Control target)
    {
        var owner = target.GetViewport().GuiGetFocusOwner();
        if (owner == target)
        {
            SendKey(target is CardNode ? Key.Enter : Key.Enter);
            _phase = 3;
            _frames = 0;
            return;
        }
        if (_frames < 2) return; // one key per two frames: focus moves are processed in between
        _frames = 0;
        if (++_tabs > 90)
        {
            Fail(step.What, target, $"not reachable with Tab (focus stayed on {owner?.GetPath().ToString() ?? "nothing"})");
            return;
        }
        if (target.FocusMode != Control.FocusModeEnum.All)
        {
            Fail(step.What, target, "it cannot take keyboard focus");
            return;
        }
        SendKey(Key.Tab);
    }

    private static void Send(InputEvent e) => Godot.Input.ParseInputEvent(e);

    private static void SendKey(Key key)
    {
        Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
    }

    /// <summary>The control's centre in the OS window's pixels (as input events carry them).</summary>
    private Vector2 PointInWindow(Control c, Vector2 fraction, out Viewport window)
    {
        var centre = c.GetGlobalTransformWithCanvas() * (c.Size * fraction);
        window = c.GetViewport();
        var root = GetTree().Root;
        if (window is Window w && w != root) centre += w.Position;
        return root.GetFinalTransform() * centre;
    }

    // ── Results ──────────────────────────────────────────────────────────
    private void Verify()
    {
        if (_sent == null || _want == null) return;
        if (Summary(_sent) != Summary(_want))
            Failures.Add(new DriverFailure(_frame, KindOf(_prompt!), _want.GetType().Name, "",
                $"the screen sent {Summary(_sent)}, the answer was {Summary(_want)}", null));
    }

    /// <summary>A command by type and the ids it carries (order-free where the UI may order differently).</summary>
    public static string Summary(GameCommand c) => c switch
    {
        ChooseTargetsCommand t => $"Targets[{string.Join(",", t.TargetInstanceIds.Order())}]",
        DeclareAttackersCommand a => $"Attack[{string.Join(",", a.Attackers.Select(x => x.AttackerInstanceId).Order())}]",
        DeclareBlockersCommand b => $"Block[{string.Join(",", b.Blockers.Select(x => $"{x.BlockerInstanceId}>{x.AttackerInstanceId}").Order())}]",
        ChooseManaCommand m => $"Mana[{string.Join(",", m.SourceInstanceIds.Order())}]",
        ChooseCardsToBottomCommand b => $"Bottom[{string.Join(",", b.CardInstanceIds.Order())}]",
        ChooseScryCommand s => $"Scry[{string.Join(",", s.ToBottomInstanceIds.Order())}]",
        ChooseSurveilCommand s => $"Surveil[{string.Join(",", s.ToGraveyardInstanceIds.Order())}]",
        ChoiceCommand ch => $"Choice[{ch.YesNo}|{string.Join(",", ch.SelectedInstanceIds)}]",
        // The seat fills in the player; the scripted answerer already did.
        _ => (c with { PlayerId = Guid.Empty }).ToString(),
    };

    private void Fail(string what, Control? target, string reason)
    {
        var shot = _capture($"fail-{_input.ToString().ToLowerInvariant()}-{_frame}");
        var failure = new DriverFailure(_frame, KindOf(_prompt!), what, target?.GetPath().ToString() ?? "", reason, shot);
        Failures.Add(failure);
        GD.PrintErr($"[via-ui] FAIL {_frame} {failure.PromptKind}: {what}: {reason} {failure.NodePath}");
        // Keep the game going: answer directly (the failure is already recorded).
        _steps.Clear();
        if (_sent == null && ReferenceEquals(_vm!.CurrentPrompt, _prompt)) _ = _vm.Submit(_want!);
        _sent ??= _want;
        _phase = 4;
        _wait = 0;
        _clickStage = 0;
    }

    private void Finish()
    {
        if (_sent != null && !_auto && Failures.All(f => f.Frame != _frame)) Count(Exercised);
        _auto = false;
        _phase = 0;
        _vm!.Submitted -= OnSubmitted;
    }

    private void Count(SortedDictionary<string, int> into)
    {
        var kind = _prompt is ChoicePrompt { IsModes: true } ? "Choice(modes)" : KindOf(_prompt!);
        if (_want is CancelCastCommand) kind += "(cancel)";
        into[kind] = into.GetValueOrDefault(kind) + 1;
    }
}
