using Godot;
using Environment = Godot.Environment;

/// <summary>Camera-only water visuals. Does not alter the ocean simulation.</summary>
public partial class UnderwaterController : Node
{
    [Export] public WaterSurface Water { get; set; }
    [Export] public bool EffectsEnabled { get; set; } = true;
    [ExportGroup("Underwater Fog")]
    [Export] public Color FogTint { get; set; } = new Color(0.035f, 0.25f, 0.34f);
    [Export(PropertyHint.Range, "0,1,0.005")] public float FogDensity { get; set; } = 0.09f;
    [Export(PropertyHint.Range, "0,1,0.01")] public float SkyFogInfluence { get; set; } = 0.8f;
    [Export(PropertyHint.Range, "0,0.2,0.005")] public float SurfaceTolerance { get; set; } = 0.02f;
    [Export] public bool DebugTransitions { get; set; } = false;

    public bool IsUnderwater { get; private set; }
    public float Submersion { get; private set; }
    private Camera3D _camera;
    private Environment _originalCameraEnvironment;
    private Environment _underwaterEnvironment;
    private ShaderMaterial _material;
    private bool _fogApplied;

    public override void _Ready()
    {
        ProcessPriority = 100; // Run after ordinary camera movement in _Process.
        Water ??= GetParent() as WaterSurface;
        Water ??= GetTree().GetFirstNodeInGroup("water_surface") as WaterSurface;
    }

    public override void _Process(double delta)
    {
        if (!GodotObject.IsInstanceValid(Water))
            Water = GetTree().GetFirstNodeInGroup("water_surface") as WaterSurface;
        Camera3D current = GetViewport().GetCamera3D();
        if (current != _camera)
        {
            RestoreCamera();
            _camera = current;
            IsUnderwater = false;
        }

        if (!EffectsEnabled || !GodotObject.IsInstanceValid(Water) ||
            !GodotObject.IsInstanceValid(_camera))
        {
            SetSurfaceState(false);
            RestoreCamera();
            IsUnderwater = false;
            Submersion = 0f;
            return;
        }

        // WaterSurface duplicates its material at runtime; always use that copy.
        ShaderMaterial active = Water.MaterialOverride as ShaderMaterial;
        if (active != _material)
        {
            SetSurfaceState(false);
            _material = active;
        }
        Vector3 p = _camera.GetCameraTransform().Origin;
        Submersion = Water.HeightAt(p.X, p.Z) - p.Y;
        float tolerance = Mathf.Max(SurfaceTolerance, 0f);
        bool next = IsUnderwater ? Submersion > -tolerance : Submersion > tolerance;
        if (next != IsUnderwater && DebugTransitions)
            GD.Print($"Underwater: {next}, camera submersion: {Submersion:F3} m");
        IsUnderwater = next;
        SetSurfaceState(next);
        if (next)
            ApplyFog();
        else
            RestoreCamera();
    }

    private void SetSurfaceState(bool underwater)
    {
        if (GodotObject.IsInstanceValid(_material))
            _material.SetShaderParameter("camera_underwater", underwater);
    }

    private void ApplyFog()
    {
        if (!_fogApplied)
        {
            _originalCameraEnvironment = _camera.Environment;
            World3D world = _camera.GetWorld3D();
            Environment source = _originalCameraEnvironment ?? world.Environment ?? world.FallbackEnvironment;
            _underwaterEnvironment = source != null ? (Environment)source.Duplicate() : new Environment();
            _fogApplied = true;
            _camera.Environment = _underwaterEnvironment;
        }
        // The original WorldEnvironment resource is never edited.
        _underwaterEnvironment.FogEnabled = true;
        _underwaterEnvironment.FogMode = Environment.FogModeEnum.Exponential;
        _underwaterEnvironment.FogLightColor = FogTint;
        _underwaterEnvironment.FogLightEnergy = 1f;
        _underwaterEnvironment.FogDensity = Mathf.Max(FogDensity, 0f);
        _underwaterEnvironment.FogSkyAffect = Mathf.Clamp(SkyFogInfluence, 0f, 1f);
        _underwaterEnvironment.FogHeightDensity = 0f;
        _underwaterEnvironment.FogAerialPerspective = 0f;
        _underwaterEnvironment.FogSunScatter = 0f;
    }

    private void RestoreCamera()
    {
        if (_fogApplied && GodotObject.IsInstanceValid(_camera) &&
            _camera.Environment == _underwaterEnvironment)
            _camera.Environment = _originalCameraEnvironment;
        _fogApplied = false;
        _underwaterEnvironment = null;
        _originalCameraEnvironment = null;
    }

    public override void _ExitTree()
    {
        SetSurfaceState(false);
        RestoreCamera();
    }
}
