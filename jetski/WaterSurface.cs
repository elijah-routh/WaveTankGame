using Godot;

/// <summary>
/// Wave clock shared by the GPU water shader and hull physics.
/// Press F8 to deform the mesh on the CPU instead. That path is only for checking that HeightAt matches the surface.
/// </summary>
public partial class WaterSurface : MeshInstance3D
{
    [ExportGroup("Swell")]
    [Export] public Vector2 SwellDirection = new(1f, 0.15f);
    [Export] public float SwellLength = 32f;
    [Export] public float SwellSpeed = 6f;
    [Export] public float SwellAmplitude = 1.4f;

    [ExportGroup("Chop")]
    [Export] public Vector2 ChopDirectionA = new(0.2f, 1f);
    [Export] public float ChopLengthA = 11f;
    [Export] public float ChopSpeedA = 3.5f;
    [Export] public float ChopAmplitudeA = 0.35f;

    [Export] public Vector2 ChopDirectionB = new(-0.6f, 0.8f);
    [Export] public float ChopLengthB = 7f;
    [Export] public float ChopSpeedB = 2.5f;
    [Export] public float ChopAmplitudeB = 0.22f;

    [Export] public Vector2 ChopDirectionC = new(0.7f, -0.7f);
    [Export] public float ChopLengthC = 5f;
    [Export] public float ChopSpeedC = 2f;
    [Export] public float ChopAmplitudeC = 0.12f;

    [ExportGroup("Debug")]
    [Export] public bool FreezeWaves = true;
    [Export] public bool DebugCpuWaves = false;

    public bool IsInitialized { get; private set; }
    public float WaveTime { get; private set; }

    private ShaderMaterial _shader;
    private Mesh _sourceMesh;
    private StandardMaterial3D _cpuMaterial;

    private ArrayMesh _cpuMesh;
    private Godot.Collections.Array _meshArrays;
    private Vector3[] _originalVertices;
    private Vector3[] _vertices;
    private Color[] _colors;
    private bool _cpuReady;

    private readonly Vector2[] _direction = new Vector2[4];
    private readonly float[] _length = new float[4];
    private readonly float[] _speed = new float[4];
    private readonly float[] _amplitude = new float[4];
    private float _peak = 1f;

    public override void _Ready()
    {
        AddToGroup("water_surface");
        ProcessPhysicsPriority = -100;

        _sourceMesh = Mesh;
        _shader = CreateShaderMaterial();
        RebuildWaveSet();
        ApplyWaveMode();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key)
            return;

        if (!key.Pressed || key.Echo || key.Keycode != Key.F8)
            return;

        DebugCpuWaves = !DebugCpuWaves;
        ApplyWaveMode();
        GD.Print(DebugCpuWaves ? "CPU water mesh enabled." : "GPU water shader enabled.");
        GetViewport().SetInputAsHandled();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!FreezeWaves)
            WaveTime += (float)delta;

        RebuildWaveSet();
        PushShaderParameters();

        if (!DebugCpuWaves || !_cpuReady)
            return;

        UpdateCpuMesh();
    }

    public float HeightAt(float worldX, float worldZ)
    {
        float height = 0f;

        for (int i = 0; i < 4; i++)
            height += SampleWave(i, worldX, worldZ);

        return GlobalPosition.Y + height;
    }

    private float SampleWave(int index, float worldX, float worldZ)
    {
        float k = Mathf.Tau / Mathf.Max(_length[index], 0.01f);
        float along = worldX * _direction[index].X + worldZ * _direction[index].Y;
        float phase = along * k - WaveTime * _speed[index] * k;
        return Mathf.Sin(phase) * _amplitude[index];
    }

    private void RebuildWaveSet()
    {
        float swell = Mathf.Max(SwellAmplitude, 0f);
        float chopCap = swell * 0.5f;

        WriteWave(0, SwellDirection, SwellLength, SwellSpeed, swell);
        WriteWave(1, ChopDirectionA, ChopLengthA, ChopSpeedA, Mathf.Min(Mathf.Max(ChopAmplitudeA, 0f), chopCap));
        WriteWave(2, ChopDirectionB, ChopLengthB, ChopSpeedB, Mathf.Min(Mathf.Max(ChopAmplitudeB, 0f), chopCap));
        WriteWave(3, ChopDirectionC, ChopLengthC, ChopSpeedC, Mathf.Min(Mathf.Max(ChopAmplitudeC, 0f), chopCap));

        _peak = _amplitude[0] + _amplitude[1] + _amplitude[2] + _amplitude[3];
    }

    private void WriteWave(int index, Vector2 direction, float length, float speed, float amplitude)
    {
        _direction[index] = direction.LengthSquared() < 0.0001f
            ? Vector2.Right
            : direction.Normalized();
        _length[index] = Mathf.Max(length, 0.01f);
        _speed[index] = speed;
        _amplitude[index] = amplitude;
    }

    private void ApplyWaveMode()
    {
        IsInitialized = DebugCpuWaves;

        if (!DebugCpuWaves)
        {
            Mesh = _sourceMesh;
            MaterialOverride = _shader;
            PushShaderParameters();
            return;
        }

        EnsureCpuMesh();

        if (!_cpuReady)
            return;

        Mesh = _cpuMesh;
        MaterialOverride = _cpuMaterial;
        UpdateCpuMesh();
    }

    private ShaderMaterial CreateShaderMaterial()
    {
        ShaderMaterial source = MaterialOverride as ShaderMaterial;
        source ??= GetSurfaceOverrideMaterial(0) as ShaderMaterial;

        if (source == null)
            source = GD.Load<ShaderMaterial>("res://Scene/Water/Water.tres");

        return (ShaderMaterial)source.Duplicate();
    }

    private void PushShaderParameters()
    {
        if (_shader == null)
            return;

        _shader.SetShaderParameter("wave_time", WaveTime);
        _shader.SetShaderParameter("wave_dir_x", new Vector4(
            _direction[0].X, _direction[1].X, _direction[2].X, _direction[3].X));
        _shader.SetShaderParameter("wave_dir_z", new Vector4(
            _direction[0].Y, _direction[1].Y, _direction[2].Y, _direction[3].Y));
        _shader.SetShaderParameter("wave_length", new Vector4(
            _length[0], _length[1], _length[2], _length[3]));
        _shader.SetShaderParameter("wave_speed", new Vector4(
            _speed[0], _speed[1], _speed[2], _speed[3]));
        _shader.SetShaderParameter("wave_amplitude", new Vector4(
            _amplitude[0], _amplitude[1], _amplitude[2], _amplitude[3]));
    }

    private void EnsureCpuMesh()
    {
        if (_cpuReady)
            return;

        if (_sourceMesh is not PrimitiveMesh primitive)
        {
            GD.PushError("CPU water debug requires a PlaneMesh or QuadMesh.");
            DebugCpuWaves = false;
            return;
        }

        _meshArrays = primitive.GetMeshArrays();
        _originalVertices = _meshArrays[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
        _vertices = new Vector3[_originalVertices.Length];
        _colors = new Color[_originalVertices.Length];
        _cpuMesh = new ArrayMesh();
        _cpuMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _cpuReady = true;
    }

    private void UpdateCpuMesh()
    {
        Color troughColor = new Color(0.02f, 0.08f, 0.3f);
        Color crestColor = new Color(0.2f, 0.8f, 1f);

        for (int i = 0; i < _originalVertices.Length; i++)
        {
            Vector3 worldVertex = ToGlobal(_originalVertices[i]);
            worldVertex.Y = HeightAt(worldVertex.X, worldVertex.Z);
            _vertices[i] = ToLocal(worldVertex);

            float displacement = worldVertex.Y - GlobalPosition.Y;
            float blend = Mathf.Clamp(
                0.5f + displacement / (2f * Mathf.Max(_peak, 0.001f)),
                0f,
                1f
            );
            _colors[i] = troughColor.Lerp(crestColor, blend);
        }

        _meshArrays[(int)Godot.Mesh.ArrayType.Vertex] = _vertices;
        _meshArrays[(int)Godot.Mesh.ArrayType.Color] = _colors;
        _cpuMesh.ClearSurfaces();
        _cpuMesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, _meshArrays);
    }
}
