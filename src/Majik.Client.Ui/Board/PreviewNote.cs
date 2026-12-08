using Majik.Client.Session;

namespace Majik.Client.Ui.Board;

/// <summary>The words under a previewed card: what the screen says of this object (its state, that
/// it is face-down or on the stack), then what the game's format says of the card (#183).</summary>
public static class PreviewNote
{
    /// <param name="state">The note about the object, or null (<see cref="CardFace.StateNote"/>).</param>
    public static string? For(CardFace face, string? state, MatchFormat format)
    {
        ArgumentNullException.ThrowIfNull(face);
        // A back or a face-down permanent has no name to look up.
        var legality = face.IsHidden ? null : DeckLegality.CardNote(face.Name, format);
        if (legality == null) return state;
        return state == null ? legality : $"{state.TrimEnd('.')}. {legality}";
    }
}
