namespace Game.Components
{
    // Keep the previous WaterMode numeric values for the existing water modes.
    // Gliding and PoweredFlight are reserved until those behaviors are implemented.
    public enum MoveMode
    {
        Floating = 0,
        Submerged = 1,
        Sinking = 2,
        FreeSwimming = 3,
        Disabled = 4,
        Hovering = 5,
        Grounded = 6,
        Ballistic = 7,
        Gliding = 8,
        PoweredFlight = 9
    }
}
