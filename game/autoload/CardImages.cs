using Godot;

namespace Majik.Client.Game.Autoload;

/// <summary>Card image textures for the board (filled in by the image-cache task).</summary>
public partial class CardImages : Node
{
    public static CardImages? Instance { get; private set; }

    public override void _Ready() => Instance = this;

    public void SetOnline(bool online) { }

    public void Clear() { }

    /// <summary>The cached texture for <paramref name="cardName"/>, or null (then
    /// <paramref name="onReady"/> runs on the main thread once it arrives).</summary>
    public Texture2D? Get(string cardName, Action<string, Texture2D>? onReady = null) => null;
}
