using Majik.Client.Presentation.Match;

namespace Majik.Client.Ui.Board;

/// <summary>
/// How a card the engine refuses is shown (#52; owner decision 2026-11-30: a card the engine does
/// not implement in full is not playable). The verdict and the reason are the engine's
/// (<see cref="CardView.NotPlayable"/>); this only says where and in which words they show.
/// <list type="bullet">
/// <item>In your hand a refused card the prompt does not offer is grey and marked
///   (<see cref="CardLook.Refused"/>: no colour left, a slashed disc on its corner), with or
///   without a prompt: it is never castable. A card that merely can't be cast now is dimmed only
///   while a prompt is up, keeps its colour and has no mark. The hand has no room for words (a
///   covered card shows a strip, and its foot is under the window's edge): they are in the
///   preview.</item>
/// <item>A refused card the prompt does offer keeps the offered look: a two-faced card whose front
///   is refused may still be played as its back face (CR 712.3; the engine judges the front
///   face), and a refused card may still have an ability to use from the hand.</item>
/// <item>A modal that shows cards from the state (the opening hand) draws them the same way
///   with the words under the tile (<see cref="ModalTag"/>).</item>
/// <item>Wherever it is previewed as a card to cast or play, the note under the preview says
///   why (<see cref="Note"/>).</item>
/// </list>
/// </summary>
public static class RefusedCard
{
    /// <summary>The pill under a refused card on a modal tile.</summary>
    public const string TagText = "Not supported";

    /// <summary>The same for a two-faced card: the engine's verdict is about its front face.</summary>
    public const string FrontTagText = "Front not supported";

    /// <summary>The card is drawn refused: in the viewer's hand, refused, and not offered by the
    /// prompt in any way.</summary>
    public static bool LooksRefused(CardView card, BoardZone zone)
    {
        ArgumentNullException.ThrowIfNull(card);
        return zone == BoardZone.Hand && card.IsRefused && !card.IsHidden && card.Highlight == CardHighlight.None;
    }

    /// <summary>The tag of a card shown in a modal as a card of your hand (the opening hand, cards
    /// to put on the bottom): refused cards are grey and tagged there too, so a hand is judged with
    /// them in mind. Null for a playable card.</summary>
    public static string? ModalTag(CardFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        return face.NotPlayable == null ? null : face.IsDoubleFaced ? FrontTagText : TagText;
    }

    /// <summary>The preview's line for a refused card ("Not playable: Dash is not supported yet."),
    /// or null. A two-faced card says which face the verdict is about.</summary>
    public static string? Note(CardFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (face.NotPlayable is not { Length: > 0 } why) return null;
        return (face.IsDoubleFaced ? "Front face not playable: " : "Not playable: ") + why;
    }
}
