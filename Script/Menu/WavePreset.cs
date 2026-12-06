using Godot;

/// <summary>
/// Named sea state. Height and speed for the swells and the chop.
/// Direction, wavelength, and displacement stay on the water surface.
/// </summary>
[GlobalClass]
public partial class WavePreset : Resource
{
    [Export] public string Title = "Calm";

    [ExportGroup("Swell")]
    [Export] public float SwellSpeed = 4f;
    [Export] public float SwellAmplitude = 0.45f;

    [ExportGroup("Swell B")]
    [Export] public bool SwellBEnabled = false;
    [Export] public float SwellSpeedB = 5f;
    [Export] public float SwellAmplitudeB = 0.2f;

    [ExportGroup("Swell C")]
    [Export] public bool SwellCEnabled = false;
    [Export] public float SwellSpeedC = 3.5f;
    [Export] public float SwellAmplitudeC = 0.12f;

    [ExportGroup("Chop")]
    [Export] public float ChopSpeedA = 2f;
    [Export] public float ChopAmplitudeA = 0.12f;
    [Export] public float ChopSpeedB = 1.6f;
    [Export] public float ChopAmplitudeB = 0.08f;
    [Export] public float ChopSpeedC = 1.2f;
    [Export] public float ChopAmplitudeC = 0.04f;

    [ExportGroup("Height")]
    [Export] public float SwellHeightVariation = 0.15f;
    [Export] public float ChopHeightVariation = 0.08f;
    [Export] public float HeightMin = 0.8f;
    [Export] public float HeightMax = 1.15f;
}
