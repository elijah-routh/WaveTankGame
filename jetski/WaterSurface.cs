using Godot;

/// <summary>
/// Wave clock shared by the GPU water shader and hull physics.
/// Press F8 to deform the mesh on the CPU instead. That path is only for checking that HeightAt matches the surface.
/// </summary>
public partial class WaterSurface : MeshInstance3D
{
    [ExportGroup("Waves")]
    [Export] public float WaveAmplitude = 1f;
    [Export] public float WaveLength = 8f;
    [Export] public float WaveSpeed = 2f;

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

    public override void _Ready()
    {
        AddToGroup("water_surface");
        ProcessPhysicsPriority = -100;

        _sourceMesh = Mesh;
        _shader = CreateShaderMaterial();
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

        PushShaderParameters();

        if (!DebugCpuWaves || !_cpuReady)
            return;

        UpdateCpuMesh();
    }

    public float HeightAt(float worldX, float worldZ)
    {
        float k = Mathf.Tau / Mathf.Max(WaveLength, 0.01f);

        float waveX = Mathf.Sin(
            worldX * k - WaveTime * WaveSpeed * k
        );

        float waveZ = Mathf.Sin(
            worldZ * k * 0.7f
            - WaveTime * WaveSpeed * k * 0.8f
        );

        float height =
            (waveX * 0.65f + waveZ * 0.35f)
            * WaveAmplitude;

        return GlobalPosition.Y + height;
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
        _shader.SetShaderParameter("wave_amplitude", WaveAmplitude);
        _shader.SetShaderParameter("wave_length", WaveLength);
        _shader.SetShaderParameter("wave_speed", WaveSpeed);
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
                0.5f + displacement / (2f * Mathf.Max(WaveAmplitude, 0.001f)),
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
