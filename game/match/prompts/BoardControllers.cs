using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Ui;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Dtos;
using MatchScreen = Majik.Client.Game.Scenes.Match;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table.Prompts;

/// <summary>Priority (CR 117): click a glowing card to play or cast it, a permanent to activate
/// one of its listed abilities; the big button passes (or lets the top of the stack resolve).</summary>
public sealed class PriorityController(MatchScreen screen, PriorityPrompt prompt) : PromptController(screen)
{
    private PopupPanel? _menu;

    public override void Enter()
    {
        if (!Debug.Autoplay.Active && AutoPass.ShouldPass(prompt, View, Screen.Settings.FullControl, Screen.Settings.PhaseStops))
        {
            Cluster.Set("Passing", "Nothing to play here.");
            Cluster.SetPrimary(PriorityCopy.Primary(View), null);
            Submit(Intents.Pass());
            return;
        }
        Show();
    }

    public override void Refresh() => Show();

    private void Show()
    {
        Cluster.Set(PriorityCopy.Heading(prompt, View), PriorityCopy.Hint(prompt, View));
        Cluster.SetPrimary(PriorityCopy.Primary(View) + "  ·  Space", () => Submit(Intents.Pass()));
        Cluster.SetSecondary(FullControlToggle(Screen));
        Cluster.Primary.CallDeferred(Control.MethodName.GrabFocus);
    }

    public override void Exit()
    {
        _menu?.QueueFree();
        _menu = null;
        CloseHow();
    }

    public override void CardClicked(CardNode node)
    {
        if (node.Card is not { } card) return;
        if (prompt.PlayableLandIds.Contains(card.InstanceId))
        {
            Submit(Intents.PlayLand(card.InstanceId));
            return;
        }
        if (prompt.CastableCardIds.Contains(card.InstanceId))
        {
            Cast(card.InstanceId);
            return;
        }
        var abilities = prompt.AbilitiesOf(card.InstanceId);
        var choices = new List<(string Label, Action Do, string Tag)>();
        foreach (var a in abilities)
        {
            var text = card.Abilities.FirstOrDefault(d => d.Id == a.AbilityId)?.Description;
            if (a.Kind == "Mana" && card.ProducedManaColors.Length > 1)
            {
                foreach (var colour in card.ProducedManaColors)
                    choices.Add(($"Add {{{colour}}}", () => Submit(Intents.Activate(a, colour.ToString())), $"ability:{a.AbilityId}|{colour}"));
            }
            else
            {
                var label = text is { Length: > 0 } ? text : a.Kind == "Mana" ? $"Add {{{card.ProducedManaColors}}}" : $"{a.Kind} ability";
                choices.Add((label, () => Submit(Intents.Activate(a)), $"ability:{a.AbilityId}|"));
            }
        }
        if (choices.Count == 1)
        {
            choices[0].Do();
            return;
        }
        if (choices.Count == 0) return;
        Menu(choices);
    }

    /// <summary>The prompt's castable cards in <paramref name="zone"/> (graveyard / exile), for
    /// the zone viewer to light.</summary>
    public IReadOnlyList<Guid> CastableFrom(string zone) => prompt.CastableFrom(zone);

    /// <summary>Cast a castable card (CR 601.2b): at once when the engine lists one way, else a
    /// menu of the engine's labels (cast normally, a pitch cost, flashback).</summary>
    public void Cast(Guid cardInstanceId)
    {
        switch (CastChoice.For(prompt, cardInstanceId))
        {
            case CastChoice.Direct d:
                Submit(Intents.Cast(cardInstanceId, d.OptionId));
                break;
            case CastChoice.Ask ask:
                AskHow(cardInstanceId, ask.Options);
                break;
        }
    }

    // Several ways to cast: a small sheet (the engine's labels, in its order) over the board, the
    // way a modal prompt asks; Cancel or Esc closes it and nothing is cast.
    private ModalShell? _how;

    private void AskHow(Guid cardInstanceId, IReadOnlyList<CastOptionDto> options)
    {
        CloseHow();
        var name = View.FindCard(cardInstanceId)?.Name is { Length: > 0 } n ? n : "this card";
        var sheet = _how = new ModalShell().Set("Cast " + name, "How do you cast it?");
        sheet.PanelWidth = Tokens.CastChoiceWidth;
        foreach (var o in options)
            sheet.Body.AddChild(ModalController.Tagged(new RichRow(CastChoice.RowText(o), () =>
            {
                CloseHow();
                Submit(Intents.Cast(cardInstanceId, o.Id));
            }, minHeight: 48), $"cast:{o.Id}"));
        sheet.AddButton("Cancel", V.Secondary, CloseHow);
        Screen.ModalLayer.AddChild(sheet);
        sheet.EnsureFocus(0);
    }

    private void CloseHow()
    {
        _how?.Close();
        _how = null;
    }

    public override void Cancel() => CloseHow();

    private void Menu(List<(string Label, Action Do, string Tag)> choices)
    {
        // A small list of rows with pips ("Add {C}"), keyboard-focusable; Esc closes it.
        _menu?.QueueFree();
        var menu = _menu = new PopupPanel();
        var rows = UiKit.VBox(4);
        var width = Tokens.MenuNarrow;
        foreach (var (label, act, tag) in choices)
            rows.AddChild(ModalController.Tagged(new RichRow(label, () => { menu.Hide(); act(); }, minHeight: 40).MinSize(width, 0), tag));
        menu.AddChild(UiKit.Margin(rows, 6, 6, 6, 6));
        Screen.ModalLayer.AddChild(menu);
        menu.Position = (Vector2I)GetMouse();
        menu.Popup();
        ((Control)rows.GetChild(0)).CallDeferred(Control.MethodName.GrabFocus);
    }

    private Vector2 GetMouse() => Screen.GetViewport().GetMousePosition() + Screen.GetWindow().Position;
}

/// <summary>Choose targets (CR 601.2c): click glowing cards, players or spells; confirm.
/// The engine offers no cancel here (activation cancel is a known engine gap, bg9m9r/majik#3504).</summary>
public sealed class TargetsController(MatchScreen screen, TargetsPrompt prompt) : PromptController(screen)
{
    private readonly TargetPick _pick = new(prompt);
    private Guid? _hover;

    public override void Enter() => Show();

    public override void Refresh() => Show();

    private void Show()
    {
        var hint = _pick.IsFree
            ? "The engine sent no list of legal targets: click any card or player and the engine will check it."
            : "Everything outlined in blue is a legal target.";
        var chosen = _pick.Selected.Count == 0 ? null
            : "[b]Chosen:[/b] " + string.Join(", ", _pick.Selected.Select(NameOf));
        var hovered = _hover is Guid h && !_pick.Selected.Contains(h) ? $"[color=#{Tokens.CyanBright.ToHtml(false)}]{NameOf(h)}[/color]" : null;
        var info = string.Join("\n", new[] { hovered, chosen }.Where(s => s != null));
        Cluster.Set(prompt.Text, hint, info.Length > 0 ? info : null);
        if (_pick.CanConfirm)
            Cluster.SetPrimary(_pick.Selected.Count == 1 ? $"Target {NameOf(_pick.Selected[0])}" : $"Confirm {_pick.Selected.Count} targets",
                () => Submit(_pick.Command()));
        else
            Cluster.SetPrimary("Click a target", null);
        // Esc clears a pick first; with nothing picked it takes the cast back (CR 601.2).
        var clear = new SecondaryAction(_pick.Selected.Count > 0 || !prompt.CanCancelCast ? "Clear  ·  Esc" : "Clear", Clear, _pick.Selected.Count > 0);
        if (prompt.CanCancelCast)
            Cluster.SetSecondary(clear, new SecondaryAction(_pick.Selected.Count > 0 ? "Cancel" : "Cancel  ·  Esc", () => Submit(Intents.CancelCast())));
        else Cluster.SetSecondary(clear);
    }

    private void Clear()
    {
        foreach (var id in _pick.Selected.ToList()) _pick.Toggle(id);
        Show();
        Restyle();
    }

    public override void Cancel()
    {
        if (_pick.Selected.Count > 0 || !prompt.CanCancelCast) Clear();
        else Submit(Intents.CancelCast());
    }

    public override void CardClicked(CardNode node)
    {
        var id = node.Zone == BoardZone.Stack ? node.Key : node.Card?.InstanceId ?? Guid.Empty;
        if (_pick.Toggle(id))
        {
            Show();
            Restyle();
        }
    }

    public override void PlayerClicked(Guid playerId)
    {
        if (_pick.Toggle(playerId))
        {
            Show();
            Restyle();
        }
    }

    public override void Hover(CardNode? node)
    {
        var id = node == null ? (Guid?)null : node.Zone == BoardZone.Stack ? node.Key : node.Card?.InstanceId;
        if (id is Guid g && !_pick.CanSelect(g)) id = null;
        if (id == _hover) return;
        _hover = id;
        Show();
        Restyle();
    }

    public override bool PlayerSelectable(Guid playerId) => _pick.CanSelect(playerId);

    public override bool PlayerChosen(Guid playerId) => _pick.Selected.Contains(playerId);

    public override string? PlateStatus(bool you) =>
        PlayerSelectable(you ? View.You.Id : View.Opponent.Id) && !_pick.IsFree ? "Legal target" : null;

    public override CardLook Look(CardView card, BoardZone zone, CardLook fallback)
    {
        if (_pick.Selected.Contains(card.InstanceId) || _hover == card.InstanceId) return new CardLook(CardGlow.Chosen, false);
        if (_pick.IsFree && zone == BoardZone.Battlefield) return new CardLook(CardGlow.Selectable, false);
        return fallback;
    }

    public override (string? Text, CardGlow Colour) Tag(CardView card, BoardZone zone) =>
        _pick.Selected.Contains(card.InstanceId) ? ("Target", CardGlow.Chosen) : (null, CardGlow.None);

    public override CardLook StackLook(StackItemView item, CardLook fallback) =>
        _pick.Selected.Contains(item.Id) || _hover == item.Id ? new CardLook(CardGlow.Chosen, false) : fallback;

    // While you choose: arrows from your spell to the hovered and chosen candidates. Objects
    // already on the stack draw their own arrows from StackItemView.Targets (Match.StackArrows).
    public override IEnumerable<Arrow> Arrows()
    {
        // From your spell being cast (the top stack entry, CR 601.2a), else your topmost object
        // on the stack (an ability being activated is not shown on the stack: no arrow then).
        var mine = View.Stack.FirstOrDefault(s => s.IsBeingCast && s.ControllerId == View.ViewerId)
            ?? View.Stack.FirstOrDefault(s => s.ControllerId == View.ViewerId);
        if (mine == null || CentreOf(mine.Id) is not Vector2 from) yield break;
        foreach (var id in _pick.Selected.Concat(_hover is Guid h ? [h] : []).Distinct())
        {
            var to = id == View.You.Id ? PlateCentre(true) : id == View.Opponent.Id ? PlateCentre(false) : CentreOf(id);
            if (to is Vector2 t) yield return new Arrow(from, t, Tokens.Cyan);
        }
    }

    public override void DebugStage()
    {
        _hover = _pick.Candidates.FirstOrDefault(id => View.FindCard(id) != null);
        if (_hover == Guid.Empty) _hover = _pick.Candidates.FirstOrDefault();
        Show();
        Restyle();
    }
}

/// <summary>Declare attackers (CR 508.1): click glowing creatures to send them in; they attack the bot.</summary>
public sealed class AttackersController(MatchScreen screen, AttackersPrompt prompt) : PromptController(screen)
{
    private readonly AttackPlan _plan = new(prompt);

    public override void Enter() => Show();

    public override void Refresh() => Show();

    private void Show()
    {
        Cluster.Set(prompt.EligibleAttackerIds.Count == 0 ? "No creature can attack" : "Choose your attackers",
            "Click a glowing creature to send it in. Click again to pull it back.");
        var n = _plan.Attackers.Count;
        Cluster.SetPrimary(n == 0 ? "No attacks  ·  Space" : $"Attack with {n}  ·  Space",
            () => Submit(_plan.Command(View.Opponent.Id)), n == 0 ? V.Primary : V.Attack);
        Cluster.SetSecondary(
            new SecondaryAction("Attack with all", () => { _plan.All(); Changed(); }, prompt.EligibleAttackerIds.Count > 0),
            new SecondaryAction("Clear  ·  Esc", () => { _plan.Clear(); Changed(); }, n > 0));
        Cluster.Primary.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void Changed()
    {
        Show();
        Restyle();
    }

    public override void Cancel()
    {
        _plan.Clear();
        Changed();
    }

    public override void CardClicked(CardNode node)
    {
        if (node.Card is { } c && _plan.Toggle(c.InstanceId)) Changed();
    }

    public override string? PlateStatus(bool you)
    {
        if (you || _plan.Attackers.Count == 0) return null;
        // Mockup wording: what the defender may take (blocks can lower it).
        var power = _plan.Attackers.Sum(id => View.FindCard(id)?.Power ?? 0);
        return $"Taking up to {power}";
    }

    public override CardLook Look(CardView card, BoardZone zone, CardLook fallback) =>
        _plan.IsAttacking(card.InstanceId) ? new CardLook(CombatGlow.Attacker(declared: true), false) : fallback;

    public override (string? Text, CardGlow Colour) Tag(CardView card, BoardZone zone) =>
        _plan.IsAttacking(card.InstanceId) ? ("Attacking", CardGlow.Attacking) : (null, CardGlow.None);

    public override IEnumerable<Arrow> Arrows()
    {
        // Board E: no line across the board; an ember marker under the defender's life total.
        if (_plan.Attackers.Count == 0) yield break;
        // The head only, just under the defender's plate, pointing up at it. (DrawArrow stops 34 px
        // short of the target, so the target is 34 px above where the tip should be.)
        var tip = PlateFoot(false) + new Vector2(0, 2);
        yield return new Arrow(tip + new Vector2(0, 120), tip - new Vector2(0, 34), Tokens.Ember, Shaft: false);
    }

    public override void DebugStage()
    {
        if (prompt.EligibleAttackerIds.Count > 0) _plan.Toggle(prompt.EligibleAttackerIds[0]);
        Changed();
    }
}

/// <summary>Declare blockers (CR 509.1): click one of your glowing creatures, then the attacker it blocks.</summary>
public sealed class BlockersController(MatchScreen screen, BlockersPrompt prompt) : PromptController(screen)
{
    private readonly BlockPlan _plan = new(prompt);

    public override void Enter() => Show();

    public override void Refresh() => Show();

    private void Show()
    {
        var lines = _plan.Blocks.Select(b => $"[color=#{Tokens.Green.ToHtml(false)}][b]{NameOf(b.Blocker)}[/b][/color] blocks {NameOf(b.Attacker)}.")
            .Concat(prompt.AttackerIds.Where(a => !_plan.IsBlocked(a))
                .Select(a => $"[color=#{Tokens.Danger.ToHtml(false)}][b]{NameOf(a)}[/b][/color] is unblocked ({View.FindCard(a)?.Power ?? 0} power)."))
            .ToList();
        var hint = prompt.EligibleBlockerIds.Count == 0 ? WhatHappens()
            : _plan.Armed is Guid armed ? $"Now click the attacker {NameOf(armed)} should block."
            : "Click one of your glowing creatures, then the attacker it should block.";
        Cluster.Set(prompt.EligibleBlockerIds.Count == 0 ? "No creature can block" : "Choose your blockers", hint, string.Join("\n", lines));
        var n = _plan.Blocks.Count;
        Cluster.SetPrimary(n == 0 ? "No blocks  ·  Space" : $"Block with {n}  ·  Space", () => Submit(_plan.Command()), n == 0 ? V.Primary : V.Block);
        Cluster.SetSecondary(new SecondaryAction("Clear blocks  ·  Esc", () => { _plan.Clear(); Changed(); }, n > 0 || _plan.Armed != null));
        Cluster.Primary.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void Changed()
    {
        Show();
        Restyle();
    }

    // With nothing able to block, the hint says what happens next instead of repeating the headline.
    private string WhatHappens()
    {
        var hits = prompt.AttackerIds.Select(a => View.FindCard(a)).Where(c => c != null).ToList();
        if (hits.Count == 1) return $"{hits[0]!.Name} deals {hits[0]!.Power ?? 0} to you.";
        return $"{hits.Count} attackers deal {hits.Sum(c => c!.Power ?? 0)} to you.";
    }

    public override void Cancel()
    {
        _plan.Clear();
        Changed();
    }

    public override void CardClicked(CardNode node)
    {
        if (node.Card is { } c && _plan.Click(c.InstanceId)) Changed();
    }

    public override string? PlateStatus(bool you)
    {
        if (!you) return $"Attacking with {prompt.AttackerIds.Count}";
        var unblocked = prompt.AttackerIds.Where(a => !_plan.IsBlocked(a)).ToList();
        return unblocked.Count == 0 ? null : $"Taking {unblocked.Sum(a => View.FindCard(a)?.Power ?? 0)}";
    }

    public override CardLook Look(CardView card, BoardZone zone, CardLook fallback)
    {
        // The blocker being assigned and the assigned ones: green; the attackers it may block: cyan.
        if (_plan.Armed == card.InstanceId || _plan.AttackerOf(card.InstanceId) != null) return new CardLook(CombatGlow.Blocker(assigned: true), false);
        if (_plan.Armed != null && prompt.AttackerIds.Contains(card.InstanceId)) return new CardLook(CombatGlow.AttackerToBlock, false);
        return fallback;
    }

    public override (string? Text, CardGlow Colour) Tag(CardView card, BoardZone zone) =>
        _plan.AttackerOf(card.InstanceId) != null ? ("Blocking", CardGlow.Blocking)
        : prompt.AttackerIds.Contains(card.InstanceId) ? ("Attacking", CardGlow.Attacking)
        : (null, CardGlow.None);

    public override IEnumerable<Arrow> Arrows()
    {
        foreach (var (blocker, attacker) in _plan.Blocks)
            if (CentreOf(blocker) is Vector2 from && CentreOf(attacker) is Vector2 to)
                yield return new Arrow(from, to, Tokens.Green, Head: false);
        // Board E: no line across the board. While any attacker is unblocked, an ember marker
        // just over your plate (pointing down at it) and "Taking N" on the plate.
        if (prompt.AttackerIds.All(_plan.IsBlocked)) yield break;
        var tip = PlateHead(true) - new Vector2(0, 2);
        yield return new Arrow(tip - new Vector2(0, 120), tip + new Vector2(0, 34), Tokens.Ember, Shaft: false);
    }

    public override void DebugStage()
    {
        if (prompt.EligibleBlockerIds.Count > 0 && prompt.AttackerIds.Count > 0)
        {
            _plan.Click(prompt.EligibleBlockerIds[0]);
            _plan.Click(prompt.AttackerIds[0]);
        }
        Changed();
    }
}

/// <summary>Pay mana: automatic by default (a setting); otherwise pay automatically, or click
/// your permanents to choose the sources, or cancel the cast when the engine offers it.</summary>
public sealed class ManaController(MatchScreen screen, PayManaPrompt prompt) : PromptController(screen)
{
    private readonly List<Guid> _sources = new();

    public override void Enter()
    {
        // Scripted runs (autoplay, gallery) always show the payment prompt.
        if (Screen.Settings.AutoPayMana && !Debug.Autoplay.Active && !Autoload.SessionHost.Instance.Args.Has("gallery"))
        {
            Cluster.Set("Paying mana", "");
            Cluster.SetPrimary("Paying", null);
            Submit(Intents.AutoPayMana());
            return;
        }
        Show();
    }

    public override void Refresh()
    {
        if (!Screen.Settings.AutoPayMana || Debug.Autoplay.Active || Autoload.SessionHost.Instance.Args.Has("gallery") || Vm.LastRejection != null) Show();
    }

    private void Show()
    {
        // The engine's payment view when it sends one ("Pay {1}{R} for Lightning Bolt"); else
        // today's wording from the stack.
        var spell = View.Stack.FirstOrDefault(s => s.ControllerId == View.ViewerId)?.Description;
        var heading = prompt.Heading ?? (spell != null ? $"Pay for {spell}" : "Pay the cost");
        var info = new List<string>();
        if (prompt.Remaining is { } remaining) info.Add(ManaBbcode.Pips(remaining));
        if (_sources.Count > 0) info.Add("[b]Chosen:[/b] " + string.Join(", ", _sources.Select(NameOf)));
        Cluster.Set(heading,
            prompt.CanAutoPay ? "Pay automatically, or click your lands and other mana sources to choose them."
                : "Click your lands and other mana sources to choose them.",
            info.Count == 0 ? null : string.Join(System.Environment.NewLine, info));
        var actions = new List<SecondaryAction>();
        if (prompt.CanAutoPay)
        {
            Cluster.SetPrimary("Pay automatically  ·  Space", () => Submit(Intents.AutoPayMana()));
            actions.Add(new($"Pay with {_sources.Count} chosen", () => Submit(Intents.PayMana(_sources)), _sources.Count > 0));
        }
        else Cluster.SetPrimary($"Pay with {_sources.Count} chosen  ·  Space", _sources.Count > 0 ? () => Submit(Intents.PayMana(_sources)) : null);
        if (prompt.CanCancel) actions.Add(new SecondaryAction("Cancel  ·  Esc", () => Submit(Intents.CancelCast())));
        Cluster.SetSecondary(actions.ToArray());
    }

    public override void Cancel()
    {
        if (prompt.CanCancel) Submit(Intents.CancelCast());
    }

    public override void CardClicked(CardNode node)
    {
        if (node.Card is not { } c || node.Zone != BoardZone.Battlefield || !View.You.Battlefield.Contains(c)) return;
        if (!_sources.Remove(c.InstanceId)) _sources.Add(c.InstanceId);
        Show();
        Restyle();
    }

    public override CardLook Look(CardView card, BoardZone zone, CardLook fallback) =>
        _sources.Contains(card.InstanceId) ? new CardLook(CardGlow.Chosen, false)
        // What is being paid for, when it is not on the stack yet (an ability's source permanent,
        // or the spell's card): ember, the stack's colour.
        : prompt.PaysFor is { } pays && card.InstanceId == pays.SourceCardId && !PaidEntryOnStack ? new CardLook(CardGlow.Attacking, false)
        : fallback;

    private bool PaidEntryOnStack => prompt.PaysFor is { StackEntryId: Guid e } && View.Stack.Any(s => s.Id == e);

    // On the stack: the entry being paid for stays lit; the rest dim.
    public override CardLook StackLook(StackItemView item, CardLook fallback) =>
        prompt.PaysFor is { } pays && (PaidEntryOnStack || View.Stack.Any(s => s.SourceCardId == pays.SourceCardId))
            ? item.Id == pays.StackEntryId || (!PaidEntryOnStack && item.SourceCardId == pays.SourceCardId)
                ? new CardLook(CardGlow.Attacking, false) : fallback with { Dim = true }
            : fallback;
}
