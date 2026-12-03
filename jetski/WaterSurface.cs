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

    [ExportGroup("Swell B")]
    [Export] public bool SwellBEnabled = false;
    [Export] public Vector2 SwellDirectionB = new(0.83f, 0.55f);
    [Export] public float SwellLengthB = 48f;
    [Export] public float SwellSpeedB = 7.3f;
    [Export] public float SwellAmplitudeB = 0.7f;

    [ExportGroup("Swell C")]
    [Export] public bool SwellCEnabled = false;
    [Export] public Vector2 SwellDirectionC = new(0.98f, -0.2f);
    [Export] public float SwellLengthC = 22f;
    [Export] public float SwellSpeedC = 5f;
    [Export] public float SwellAmplitudeC = 0.45f;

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

    [ExportGroup("Shape")]
    [Export] public float GerstnerSteepness = 0.75f;
    [Export] public float StokesScale = 1f;

    [ExportGroup("Swell Displacement")]
    [Export] public float MacroOffsetStrength = 8f;
    [Export] public float MacroRegionSize = 90f;
    [Export] public float RegionalOffsetStrength = 6f;
    [Export] public float RegionalRegionSize = 35f;
    [Export] public float LocalOffsetStrength = 2f;
    [Export] public float LocalRegionSize = 16f;
    [Export] public float DomainWarpStrength = 20f;
    [Export] public float DomainWarpSize = 70f;
    [Export] public float DisplacementDriftSpeed = 0.05f;

    [ExportGroup("Variation")]
    [Export] public float SwellHeightVariation = 0.35f;
    [Export] public float ChopHeightVariation = 0.15f;
    [Export] public float SwellSpacingVariation = 0.6f;
    [Export] public float ChopSpacingVariation = 0.3f;
    [Export] public float CrestVariationDistance = 80f;
    [Export] public float BroadVariationDistance = 130f;
    [Export] public float SpacingFrequency = 0.15f;
    [Export] public float CrestVariationSpeed = 0.35f;
    [Export] public float BroadVariationSpeed = 0.15f;
    [Export] public float SpacingDrift = 0.2f;
    [Export] public float StaggerMin = 15f;
    [Export] public float StaggerMax = 70f;
    [Export] public float HeightMin = 0.55f;
    [Export] public float HeightMax = 1.45f;
    [Export] public float HeightSpacing = 1f;
    [Export] public float SpacingMin = -0.45f;
    [Export] public float SpacingMax = 0.45f;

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

    private const int WaveCount = 6;

    private readonly Vector2[] _direction = new Vector2[WaveCount];
    private readonly float[] _length = new float[WaveCount];
    private readonly float[] _speed = new float[WaveCount];
    private readonly float[] _amplitude = new float[WaveCount];
    private float _peak = 1f;

    private const int MaxRipples = 8;
    private readonly Vector2[] _rippleCenter = new Vector2[MaxRipples];
    private readonly float[] _rippleHeight = new float[MaxRipples];
    private readonly float[] _rippleAge = new float[MaxRipples];
    private readonly float[] _rippleDuration = new float[MaxRipples];
    private readonly Vector2[] _rippleTravel = new Vector2[MaxRipples];
    private readonly float[] _rippleSpan = new float[MaxRipples];
    private readonly float[] _rippleWavelength = new float[MaxRipples];
    private readonly float[] _rippleSpeed = new float[MaxRipples];
    private readonly float[] _rippleWidth = new float[MaxRipples];
    private readonly Vector4[] _rippleState = new Vector4[MaxRipples];
    private readonly Vector4[] _rippleLine = new Vector4[MaxRipples];
    private readonly Vector4[] _rippleShape = new Vector4[MaxRipples];
    private int _rippleCount;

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

        AdvanceRipples((float)delta);
        RebuildWaveSet();
        PushShaderParameters();

        if (!DebugCpuWaves || !_cpuReady)
            return;

        UpdateCpuMesh();
    }

    /// <summary>
    /// Raises a ring at a world point. It spreads outward in every direction.
    /// Height is meters at the start. The ring is gone after duration seconds.
    /// Eight waves can be alive at once; a ninth replaces the oldest.
    /// </summary>
    public void SpawnWave(Vector3 worldPosition, float height, float duration, float wavelength, float speed, float width)
    {
        AddRipple(new Vector2(worldPosition.X, worldPosition.Z), Vector2.Zero, 0f, height, duration, wavelength, speed, width);
    }

    /// <summary>
    /// Sends a straight swell along direction from origin. Length is the crest width in meters, centered on origin.
    /// Height is meters at the start. The swell is gone after duration seconds.
    /// </summary>
    public void SpawnLineWave(Vector3 origin, Vector3 direction, float length, float height, float duration, float wavelength, float speed, float width)
    {
        Vector2 travel = new Vector2(direction.X, direction.Z);
        if (travel.LengthSquared() < 0.0001f)
            return;

        AddRipple(
            new Vector2(origin.X, origin.Z),
            travel.Normalized(),
            Mathf.Max(length, 0.5f) * 0.5f,
            height,
            duration,
            wavelength,
            speed,
            width
        );
    }

    private void AddRipple(Vector2 center, Vector2 travel, float halfLength, float height, float duration, float wavelength, float speed, float width)
    {
        if (duration <= 0.01f)
            return;

        if (_rippleCount >= MaxRipples)
        {
            for (int i = 1; i < _rippleCount; i++)
            {
                _rippleCenter[i - 1] = _rippleCenter[i];
                _rippleTravel[i - 1] = _rippleTravel[i];
                _rippleSpan[i - 1] = _rippleSpan[i];
                _rippleWavelength[i - 1] = _rippleWavelength[i];
                _rippleSpeed[i - 1] = _rippleSpeed[i];
                _rippleWidth[i - 1] = _rippleWidth[i];
                _rippleHeight[i - 1] = _rippleHeight[i];
                _rippleAge[i - 1] = _rippleAge[i];
                _rippleDuration[i - 1] = _rippleDuration[i];
            }

            _rippleCount = MaxRipples - 1;
        }

        _rippleCenter[_rippleCount] = center;
        _rippleTravel[_rippleCount] = travel;
        _rippleSpan[_rippleCount] = halfLength;
        _rippleWavelength[_rippleCount] = Mathf.Max(wavelength, 0.5f);
        _rippleSpeed[_rippleCount] = speed;
        _rippleWidth[_rippleCount] = Mathf.Max(width, 0.5f);
        _rippleHeight[_rippleCount] = height;
        _rippleAge[_rippleCount] = 0f;
        _rippleDuration[_rippleCount] = duration;
        _rippleCount++;
    }

    public float HeightAt(float worldX, float worldZ)
    {
        // The mesh vertex slides toward the crest, so the water at this point started up-wave of it.
        Vector2 target = new(worldX, worldZ);
        Vector2 rest = target;
        for (int iteration = 0; iteration < 8; iteration++)
            rest = target - OceanHorizontal(rest.X, rest.Y);

        float height = 0f;
        for (int i = 0; i < WaveCount; i++)
            height += SampleWave(i, rest.X, rest.Y).Height;

        for (int i = 0; i < _rippleCount; i++)
            height += SampleRipple(i, rest.X, rest.Y);

        return GlobalPosition.Y + height;
    }

    private Vector2 OceanHorizontal(float worldX, float worldZ)
    {
        Vector2 horizontal = Vector2.Zero;
        for (int i = 0; i < WaveCount; i++)
            horizontal += SampleWave(i, worldX, worldZ).Horizontal;

        return horizontal;
    }

    // Keep this matched with ripple_packet in Water.gdshader.
    private float SampleRipple(int index, float worldX, float worldZ)
    {
        float life = 1f - _rippleAge[index] / Mathf.Max(_rippleDuration[index], 0.01f);
        if (life <= 0f)
            return 0f;

        Vector2 delta = new Vector2(worldX, worldZ) - _rippleCenter[index];
        float travel = _rippleAge[index] * _rippleSpeed[index];
        float signedDistance;
        float endFade = 1f;

        if (_rippleSpan[index] > 0f)
        {
            Vector2 travelDirection = _rippleTravel[index];
            signedDistance = delta.Dot(travelDirection);
            float across = Mathf.Abs(delta.X * -travelDirection.Y + delta.Y * travelDirection.X);
            float halfLength = Mathf.Max(_rippleSpan[index], 0.5f);
            endFade = 1f - Mathf.SmoothStep(halfLength * 0.8f, halfLength, across);
        }
        else
        {
            signedDistance = delta.Length();
        }

        float width = Mathf.Max(_rippleWidth[index], 0.5f);
        float along = (signedDistance - travel) / width;
        float bell = Mathf.Exp(-along * along) * endFade;
        float k = Mathf.Tau / Mathf.Max(_rippleWavelength[index], 0.5f);
        float phase = (signedDistance - travel) * k;
        return _rippleHeight[index] * life * bell * Mathf.Cos(phase);
    }

    private readonly struct WavePoint
    {
        public WavePoint(float height, Vector2 horizontal)
        {
            Height = height;
            Horizontal = horizontal;
        }

        public float Height { get; }
        public Vector2 Horizontal { get; }
    }

    // Stokes harmonic stays within this fraction of the local height, matching STOKES_HEIGHT_CAP.
    private const float StokesHeightCap = 0.35f;
    // Gerstner steepness stays under this multiple of 1/(kA), matching GERSTNER_LOOP_LIMIT.
    private const float GerstnerLoopLimit = 0.85f;

    private WavePoint SampleWave(int index, float worldX, float worldZ)
    {
        if (_amplitude[index] <= 0.0001f)
            return new WavePoint(0f, Vector2.Zero);

        bool swell = index == 0 || index >= 4;
        float heightVar = swell ? SwellHeightVariation : ChopHeightVariation;
        float phaseWobble = swell ? SwellSpacingVariation : ChopSpacingVariation;
        float crestDistance = Mathf.Max(CrestVariationDistance, 0.01f);
        float broadDistance = Mathf.Max(BroadVariationDistance, 0.01f);

        Vector2 direction = _direction[index];
        Vector2 side = new(-direction.Y, direction.X);
        Vector2 broadDirection = new(0.6f, 0.8f);
        float k = Mathf.Tau / Mathf.Max(_length[index], 0.01f);
        float along = worldX * direction.X + worldZ * direction.Y;
        if (swell)
            along += SwellOffset(worldX, worldZ);
        WalkCrest(along, _length[index], out float spatialPhase, out float heightScale);
        int walkedIndex = Mathf.FloorToInt(spatialPhase / Mathf.Tau);
        float walkedFraction = spatialPhase / Mathf.Tau - walkedIndex;
        float walkedBlend = walkedFraction * walkedFraction * (3f - 2f * walkedFraction);
        float spacingOffset = Mathf.Lerp(
            Mathf.Lerp(SpacingMin, SpacingMax, Hash01(walkedIndex + 8191)),
            Mathf.Lerp(SpacingMin, SpacingMax, Hash01(walkedIndex + 8192)),
            walkedBlend);
        float carrier = spatialPhase - WaveTime * _speed[index] * k;
        float wobblePhase = spatialPhase * SpacingFrequency - WaveTime * SpacingDrift;
        float phase = carrier + phaseWobble * Mathf.Sin(wobblePhase) + spacingOffset;

        float crestPhase = (worldX * side.X + worldZ * side.Y) * Mathf.Tau / crestDistance
            + StaggerShift(along, _length[index]) * Mathf.Tau / crestDistance
            - WaveTime * CrestVariationSpeed;
        float broadPhase = (worldX * broadDirection.X + worldZ * broadDirection.Y) * Mathf.Tau / broadDistance
            - WaveTime * BroadVariationSpeed;
        float envelope = 1f + heightVar * Mathf.Sin(crestPhase) + heightVar * 0.5f * Mathf.Sin(broadPhase);
        float stretch = Mathf.Max(0.25f, 1f + (heightScale - 1f) * HeightSpacing);
        float localA = _amplitude[index] * envelope * heightScale;
        float localK = k / stretch;
        float harmonic = 0.5f * Mathf.Max(StokesScale, 0f) * localK * localA * localA;
        harmonic = Mathf.Min(harmonic, Mathf.Abs(localA) * StokesHeightCap);
        float sine = Mathf.Sin(phase);
        float cosine = Mathf.Cos(phase);
        float height = localA * sine - harmonic * Mathf.Cos(2f * phase);

        float loop = localK * Mathf.Abs(localA);
        float steepness = Mathf.Max(GerstnerSteepness, 0f);
        if (loop > 0.0001f)
            steepness = Mathf.Min(steepness, GerstnerLoopLimit / loop);

        return new WavePoint(height, direction * (steepness * localA * cosine));
    }

    // Lattice hash. Keep the mix matched with hash_cell in Water.gdshader.
    private static float HashCell(int ix, int iy)
    {
        unchecked
        {
            uint x = (uint)ix * 374761393u ^ (uint)iy * 668265263u;
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return (x & 0x00ffffff) / 16777216f;
        }
    }

    // Signed value noise in -1..1. Keep the interpolation matched with value_noise in Water.gdshader.
    private static float ValueNoise(float x, float y)
    {
        int ix = Mathf.FloorToInt(x);
        int iy = Mathf.FloorToInt(y);
        float fx = x - ix;
        float fy = y - iy;
        float ux = fx * fx * (3f - 2f * fx);
        float uy = fy * fy * (3f - 2f * fy);
        float a = HashCell(ix, iy);
        float b = HashCell(ix + 1, iy);
        float c = HashCell(ix, iy + 1);
        float d = HashCell(ix + 1, iy + 1);
        float n0 = Mathf.Lerp(a, b, ux);
        float n1 = Mathf.Lerp(c, d, ux);
        return Mathf.Lerp(n0, n1, uy) * 2f - 1f;
    }

    private float DisplacementLayer(float x, float z, float size, float strength, float seedX, float seedZ, float driftX, float driftZ)
    {
        float scale = Mathf.Max(size, 0.01f);
        return ValueNoise(x / scale + seedX + driftX, z / scale + seedZ + driftZ) * strength;
    }

    // Meters added to the swell's along-track distance. Seeds match swell_displacement in Water.gdshader.
    private float SwellOffset(float worldX, float worldZ)
    {
        float t = WaveTime * DisplacementDriftSpeed;
        float warpSize = Mathf.Max(DomainWarpSize, 0.01f);
        float n1 = ValueNoise(worldX / warpSize + t * 0.15f, worldZ / warpSize - t * 0.11f);
        float n2 = ValueNoise(worldX / warpSize + t * 0.15f + 42.7f, worldZ / warpSize - t * 0.11f + 89.3f);
        float warpedX = worldX + n1 * DomainWarpStrength;
        float warpedZ = worldZ + n2 * DomainWarpStrength;
        return DisplacementLayer(warpedX, warpedZ, MacroRegionSize, MacroOffsetStrength, 0f, 0f, t, t * 0.37f)
            + DisplacementLayer(warpedX, warpedZ, RegionalRegionSize, RegionalOffsetStrength, 37.2f, 81.6f, -t * 0.6f, t * 0.8f)
            + DisplacementLayer(warpedX, warpedZ, LocalRegionSize, LocalOffsetStrength, 91.4f, 23.7f, t * 0.2f, -t * 1.1f);
    }

    // Stable 0-1 value for a crest. The shader hash01 function must stay identical.
    private static float Hash01(int n)
    {
        unchecked
        {
            uint x = (uint)n;
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return (x & 0x00ffffff) / 16777216f;
        }
    }

    // Meters along the crest. Smoothly blends this crest's pick into the next so the surface does not seam.
    private float CrestHeightScale(int crestIndex)
    {
        return Mathf.Lerp(HeightMin, HeightMax, Hash01(crestIndex + 4099));
    }

    // 1 keeps the swell length. A taller crest gets longer, a shorter crest gets shorter.
    private float CrestStretch(int crestIndex)
    {
        float heightScale = CrestHeightScale(crestIndex);
        return Mathf.Max(0.25f, 1f + (heightScale - 1f) * HeightSpacing);
    }

    // One crest per wavelength, widened or narrowed by that crest's height. Phase stays continuous.
    private void WalkCrest(float along, float length, out float spatialPhase, out float heightScale)
    {
        float waveLength = Mathf.Max(length, 0.01f);

        if (along >= 0f)
        {
            float accum = 0f;
            for (int i = 0; i < 256; i++)
            {
                float segment = waveLength * CrestStretch(i);
                if (along <= accum + segment)
                {
                    spatialPhase = Mathf.Tau * i + Mathf.Tau * (along - accum) / segment;
                    heightScale = CrestHeightScale(i);
                    return;
                }

                accum += segment;
            }
        }
        else
        {
            float accum = 0f;
            for (int step = 0; step < 256; step++)
            {
                int crestIndex = -step - 1;
                float segment = waveLength * CrestStretch(crestIndex);
                if (along >= accum - segment)
                {
                    float local = along - (accum - segment);
                    spatialPhase = -Mathf.Tau * (step + 1) + Mathf.Tau * local / segment;
                    heightScale = CrestHeightScale(crestIndex);
                    return;
                }

                accum -= segment;
            }
        }

        spatialPhase = along / waveLength * Mathf.Tau;
        heightScale = 1f;
    }

    // Meters along the crest. Smoothly blends this crest's pick into the next so the surface does not seam.
    private float StaggerShift(float along, float crestLength)
    {
        return Mathf.Lerp(StaggerMin, StaggerMax, CrestPick(along, crestLength, 0));
    }

    // 0-1 pick that eases from this crest into the next. Salt keeps height, spacing, and stagger independent.
    private float CrestPick(float along, float crestLength, int salt)
    {
        float crestPos = along / Mathf.Max(crestLength, 0.01f);
        int crestIndex = Mathf.FloorToInt(crestPos);
        float crestFraction = crestPos - crestIndex;
        float blend = crestFraction * crestFraction * (3f - 2f * crestFraction);
        return Mathf.Lerp(Hash01(crestIndex + salt), Hash01(crestIndex + 1 + salt), blend);
    }

    private void RebuildWaveSet()
    {
        float swell = Mathf.Max(SwellAmplitude, 0f);
        float chopCap = swell * 0.5f;

        WriteWave(0, SwellDirection, SwellLength, SwellSpeed, swell);
        WriteWave(1, ChopDirectionA, ChopLengthA, ChopSpeedA, Mathf.Min(Mathf.Max(ChopAmplitudeA, 0f), chopCap));
        WriteWave(2, ChopDirectionB, ChopLengthB, ChopSpeedB, Mathf.Min(Mathf.Max(ChopAmplitudeB, 0f), chopCap));
        WriteWave(3, ChopDirectionC, ChopLengthC, ChopSpeedC, Mathf.Min(Mathf.Max(ChopAmplitudeC, 0f), chopCap));
        WriteWave(4, SwellDirectionB, SwellLengthB, SwellSpeedB, SwellBEnabled ? Mathf.Max(SwellAmplitudeB, 0f) : 0f);
        WriteWave(5, SwellDirectionC, SwellLengthC, SwellSpeedC, SwellCEnabled ? Mathf.Max(SwellAmplitudeC, 0f) : 0f);

        float heightScale = Mathf.Max(Mathf.Abs(HeightMin), Mathf.Abs(HeightMax));
        _peak = ((_amplitude[0] + _amplitude[4] + _amplitude[5]) * (1f + SwellHeightVariation * 1.5f)
            + (_amplitude[1] + _amplitude[2] + _amplitude[3]) * (1f + ChopHeightVariation * 1.5f))
            * heightScale;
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
        _shader.SetShaderParameter("extra_dir_x", new Vector2(_direction[4].X, _direction[5].X));
        _shader.SetShaderParameter("extra_dir_z", new Vector2(_direction[4].Y, _direction[5].Y));
        _shader.SetShaderParameter("extra_length", new Vector2(_length[4], _length[5]));
        _shader.SetShaderParameter("extra_speed", new Vector2(_speed[4], _speed[5]));
        _shader.SetShaderParameter("extra_amplitude", new Vector2(_amplitude[4], _amplitude[5]));
        _shader.SetShaderParameter("swell_height_var", SwellHeightVariation);
        _shader.SetShaderParameter("chop_height_var", ChopHeightVariation);
        _shader.SetShaderParameter("swell_spacing_var", SwellSpacingVariation);
        _shader.SetShaderParameter("chop_spacing_var", ChopSpacingVariation);
        _shader.SetShaderParameter("crest_variation_distance", Mathf.Max(CrestVariationDistance, 0.01f));
        _shader.SetShaderParameter("broad_variation_distance", Mathf.Max(BroadVariationDistance, 0.01f));
        _shader.SetShaderParameter("spacing_frequency", SpacingFrequency);
        _shader.SetShaderParameter("crest_variation_speed", CrestVariationSpeed);
        _shader.SetShaderParameter("broad_variation_speed", BroadVariationSpeed);
        _shader.SetShaderParameter("spacing_drift", SpacingDrift);
        _shader.SetShaderParameter("stagger_min", StaggerMin);
        _shader.SetShaderParameter("stagger_max", StaggerMax);
        _shader.SetShaderParameter("height_min", HeightMin);
        _shader.SetShaderParameter("height_max", HeightMax);
        _shader.SetShaderParameter("height_spacing", HeightSpacing);
        _shader.SetShaderParameter("spacing_min", SpacingMin);
        _shader.SetShaderParameter("spacing_max", SpacingMax);
        _shader.SetShaderParameter("gerstner_steepness", Mathf.Max(GerstnerSteepness, 0f));
        _shader.SetShaderParameter("stokes_scale", Mathf.Max(StokesScale, 0f));
        _shader.SetShaderParameter("macro_offset_strength", MacroOffsetStrength);
        _shader.SetShaderParameter("macro_region_size", Mathf.Max(MacroRegionSize, 0.01f));
        _shader.SetShaderParameter("regional_offset_strength", RegionalOffsetStrength);
        _shader.SetShaderParameter("regional_region_size", Mathf.Max(RegionalRegionSize, 0.01f));
        _shader.SetShaderParameter("local_offset_strength", LocalOffsetStrength);
        _shader.SetShaderParameter("local_region_size", Mathf.Max(LocalRegionSize, 0.01f));
        _shader.SetShaderParameter("domain_warp_strength", DomainWarpStrength);
        _shader.SetShaderParameter("domain_warp_size", Mathf.Max(DomainWarpSize, 0.01f));
        _shader.SetShaderParameter("displacement_drift_speed", DisplacementDriftSpeed);
        _shader.SetShaderParameter("ripple_count", _rippleCount);
        _shader.SetShaderParameter("ripple_state", _rippleState);
        _shader.SetShaderParameter("ripple_line", _rippleLine);
        _shader.SetShaderParameter("ripple_shape", _rippleShape);
    }

    private void AdvanceRipples(float delta)
    {
        int write = 0;
        for (int i = 0; i < _rippleCount; i++)
        {
            float age = _rippleAge[i] + delta;
            if (age >= _rippleDuration[i])
                continue;

            float life = 1f - age / _rippleDuration[i];
            _rippleCenter[write] = _rippleCenter[i];
            _rippleTravel[write] = _rippleTravel[i];
            _rippleSpan[write] = _rippleSpan[i];
            _rippleWavelength[write] = _rippleWavelength[i];
            _rippleSpeed[write] = _rippleSpeed[i];
            _rippleWidth[write] = _rippleWidth[i];
            _rippleHeight[write] = _rippleHeight[i];
            _rippleAge[write] = age;
            _rippleDuration[write] = _rippleDuration[i];
            _rippleState[write] = new Vector4(
                _rippleCenter[i].X,
                _rippleCenter[i].Y,
                _rippleHeight[i] * life,
                age
            );
            float straight = _rippleSpan[i] > 0f ? 1f : 0f;
            _rippleLine[write] = new Vector4(
                _rippleTravel[i].X,
                _rippleTravel[i].Y,
                _rippleSpan[i],
                straight
            );
            _rippleShape[write] = new Vector4(
                _rippleWavelength[i],
                _rippleSpeed[i],
                _rippleWidth[i],
                0f
            );
            write++;
        }

        _rippleCount = write;
        for (int i = write; i < MaxRipples; i++)
        {
            _rippleState[i] = Vector4.Zero;
            _rippleLine[i] = Vector4.Zero;
            _rippleShape[i] = Vector4.Zero;
        }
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
