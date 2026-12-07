using Majik.Client.Presentation.Prompts;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Ui.Interaction;

/// <summary>
/// The player's state in a zone fan (#166): which card the magnifier is on and which is selected.
/// The cards that can be chosen are the prompt's; no legality is decided here.
/// </summary>
public sealed class FanPick
{
    private readonly IReadOnlyList<Guid> _cards;
    private readonly IReadOnlySet<Guid> _choosable;

    public FanPick(IReadOnlyList<Guid> cards, IReadOnlySet<Guid> choosable)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(choosable);
        _cards = cards;
        _choosable = choosable;
        // With every card choosable there is nothing to single out: none rises, none dims.
        var all = cards.All(choosable.Contains);
        Risen = all ? new HashSet<int>() : Enumerable.Range(0, cards.Count).Where(Choosable).ToHashSet();
    }

    /// <summary>The fractional card index under the magnifier, or null.</summary>
    public double? Focus { get; private set; }

    public int? FocusedIndex => Focus is double f ? (int)Math.Round(f, MidpointRounding.AwayFromZero) : null;

    public Guid? Selected { get; private set; }

    public int? SelectedIndex => Selected is Guid id ? IndexOf(id) : null;

    /// <summary>The cards lifted out of the arc.</summary>
    public IReadOnlySet<int> Risen { get; }

    public bool Choosable(int index) => _choosable.Contains(_cards[index]);

    public bool Rises(int index) => Risen.Contains(index);

    public bool Dimmed(int index) => !Choosable(index);

    /// <summary>The pointer is at <paramref name="focus"/> on the arc, or left it (null): then the
    /// magnifier goes back to the selected card, else away.</summary>
    public void PointAt(double? focus) => Focus = focus ?? (double?)SelectedIndex;

    /// <summary>Wheel or arrow keys: one card on. The first step lands on the first choosable card.</summary>
    public void Step(int delta)
    {
        if (_cards.Count == 0) return;
        if (FocusedIndex is not int at)
        {
            Focus = Enumerable.Range(0, _cards.Count).Where(Choosable).FirstOrDefault();
            return;
        }
        Focus = Math.Clamp(at + delta, 0, _cards.Count - 1);
    }

    /// <summary>A click on card <paramref name="index"/>: selects it when it can be chosen.</summary>
    public bool Click(int index)
    {
        if (index < 0 || index >= _cards.Count || !Choosable(index)) return false;
        Selected = _cards[index];
        Focus ??= index;
        return true;
    }

    /// <summary>Enter: select the focused card when it can be chosen.</summary>
    public bool SelectFocused() => FocusedIndex is int i && Click(i);

    private int? IndexOf(Guid id)
    {
        for (var i = 0; i < _cards.Count; i++)
            if (_cards[i] == id) return i;
        return null;
    }
}

/// <summary>The words over a fan.</summary>
public static class FanCopy
{
    public const string LibraryEyebrow = "Search your library";

    public const string ChooseACard = "Choose a card";

    /// <summary>The line under the buttons. Cards only glow when some can be chosen and others not.</summary>
    public static string Hint(int choosable, int total) =>
        "Move along the deck to riffle · wheel or ← → to step"
        + (choosable == 0 ? "" : choosable < total ? " · click a glowing card" : " · click a card to choose it");

    public static string LibrarySub(int choosable, int total) =>
        choosable == 0 ? "Nothing in your library can be chosen."
        : choosable < total ? $"{choosable} of {total} cards can be chosen. {(choosable == 1 ? "It rises" : "They rise")} out of the deck."
        : total == 1 ? "The 1 card in your library can be chosen."
        : $"Any of your {total} cards can be chosen.";

    public static string Take(string name) => $"Take {name}";
}

/// <summary>Several picks in a row keep one fan open: the next prompt is of the same kind and its
/// cards are in the same zone(s) of the same owner(s) (design 2026-12-06).</summary>
public static class FanContinuity
{
    public static bool Continues(PromptModel? previous, PromptModel? next) =>
        previous is LibraryPickPrompt a && next is LibraryPickPrompt b && Places(a).SetEquals(Places(b));

    private static HashSet<(string?, Guid?)> Places(LibraryPickPrompt p) =>
        p.Library.Concat(p.Candidates).Select((CardSnapshotDto c) => (c.Zone, c.OwnerId)).ToHashSet();
}
