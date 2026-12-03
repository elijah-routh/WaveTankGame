using Godot;

/// <summary>
/// Places a ring or a straight swell on the water. The node's position is the origin.
/// A line wave travels along the node's forward, which is negative Z.
/// </summary>
[Tool]
public partial class WaveGenerator : Node3D
{
    public enum WaveShape
    {
        Ring,
        Line
    }

    [Export] public NodePath WaterPath;

    private WaterSurface Water;
    [Export] public WaveShape Shape = WaveShape.Ring;
    [Export] public float Height = 1.2f;
    [Export] public float Duration = 5f;
    [Export] public float Length = 40f;
    [Export] public float RippleLength = 14f;
    [Export] public float RippleSpeed = 7f;
    [Export] public float RippleWidth = 7f;
    [Export] public bool Repeat = false;
    [Export] public float Interval = 6f;
    [Export] public bool ShowMarker = true;

    private float _wait;
    private MeshInstance3D _ring;
    private MeshInstance3D _crest;
    private MeshInstance3D _arrow;

    public override void _Ready()
    {
        EnsureMarker();
        if (Engine.IsEditorHint())
            return;

        ResolveWater();
        EmitConfigured();
        _wait = Interval;
    }

    public override void _Process(double delta)
    {
        UpdateMarker();
        if (Engine.IsEditorHint() || !Repeat)
            return;

        _wait -= (float)delta;
        if (_wait > 0f)
            return;

        EmitConfigured();
        _wait = Mathf.Max(Interval, 0.05f);
    }

    /// <summary>
    /// Ring that spreads outward from a world point.
    /// </summary>
    public void SpawnWave(Vector3 worldPosition, float height, float duration)
    {
        ResolveWater();
        Water?.SpawnWave(worldPosition, height, duration, RippleLength, RippleSpeed, RippleWidth);
    }

    /// <summary>
    /// Straight swell. Length is the crest width in meters. Direction is flattened onto the water.
    /// </summary>
    public void SpawnLineWave(Vector3 origin, Vector3 direction, float length, float height, float duration)
    {
        ResolveWater();
        Water?.SpawnLineWave(origin, direction, length, height, duration, RippleLength, RippleSpeed, RippleWidth);
    }

    private void EmitConfigured()
    {
        if (Shape == WaveShape.Line)
        {
            SpawnLineWave(GlobalPosition, -GlobalBasis.Z, Length, Height, Duration);
            return;
        }

        SpawnWave(GlobalPosition, Height, Duration);
    }

    private void ResolveWater()
    {
        if (Water != null && IsInstanceValid(Water))
            return;

        if (WaterPath != null && !WaterPath.IsEmpty)
            Water = GetNodeOrNull(WaterPath) as WaterSurface;

        Water ??= GetTree().GetFirstNodeInGroup("water_surface") as WaterSurface;
    }

    private void EnsureMarker()
    {
        _ring = GetOrMakeDisc("RingMarker", 1.6f, new Color(0.2f, 0.85f, 1f));
        _crest = GetOrMakeBox("CrestMarker", new Color(1f, 0.45f, 0.1f));
        _arrow = GetOrMakeArrow("DirectionMarker", new Color(1f, 0.85f, 0.2f));
        UpdateMarker();
    }

    private MeshInstance3D GetOrMakeDisc(string name, float radius, Color color)
    {
        MeshInstance3D marker = GetNodeOrNull<MeshInstance3D>(name);
        if (marker != null)
            return marker;

        marker = new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh
            {
                TopRadius = radius,
                BottomRadius = radius,
                Height = 0.2f
            },
            MaterialOverride = MarkerMaterial(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(marker);
        return marker;
    }

    private MeshInstance3D GetOrMakeBox(string name, Color color)
    {
        MeshInstance3D marker = GetNodeOrNull<MeshInstance3D>(name);
        if (marker != null)
            return marker;

        marker = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh(),
            MaterialOverride = MarkerMaterial(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(marker);
        return marker;
    }

    private MeshInstance3D GetOrMakeArrow(string name, Color color)
    {
        MeshInstance3D marker = GetNodeOrNull<MeshInstance3D>(name);
        if (marker != null)
            return marker;

        marker = new MeshInstance3D
        {
            Name = name,
            Position = new Vector3(0f, 0.35f, -1.4f),
            Rotation = new Vector3(-Mathf.Pi / 2f, 0f, 0f),
            Mesh = new CylinderMesh
            {
                TopRadius = 0f,
                BottomRadius = 0.45f,
                Height = 2.2f
            },
            MaterialOverride = MarkerMaterial(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(marker);
        return marker;
    }

    private void UpdateMarker()
    {
        if (_ring == null)
            EnsureMarker();

        bool line = Shape == WaveShape.Line;
        _ring.Visible = ShowMarker && !line;
        _crest.Visible = ShowMarker && line;
        _arrow.Visible = ShowMarker && line;

        if (_crest.Mesh is BoxMesh crest)
            crest.Size = new Vector3(Mathf.Max(Length, 0.5f), 0.2f, 0.45f);
    }

    private static StandardMaterial3D MarkerMaterial(Color color)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = color,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
    }
}
