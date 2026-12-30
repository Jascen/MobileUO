/// <summary>What of MobileUO's own is on top of the game, for whichever client is running.</summary>
public static class MobileOverlay
{
    /// <summary>The console covers the whole screen, so no touch is the game's while it is open.</summary>
    public static bool ConsoleVisible { get; set; }
}
