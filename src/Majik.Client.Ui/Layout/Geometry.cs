namespace Majik.Client.Ui.Layout;

/// <summary>A rectangle in logical pixels (Godot-free stand-in for <c>Rect2</c>).</summary>
public readonly record struct Box(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public float CentreX => X + Width / 2;
    public float CentreY => Y + Height / 2;
}

/// <summary>Where one card goes: its unrotated rectangle, rotation about its centre, and draw order.</summary>
public readonly record struct Placement(Box Rect, float RotationDegrees, int Z);
