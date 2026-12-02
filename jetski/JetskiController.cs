using Godot;

/// <summary>
/// Arcade jet ski with spring-based water suspension,
/// wave alignment, planing lift and airborne physics.
/// </summary>
public partial class JetskiController : CharacterBody3D
{
    [Export] public WaterSurface Water;

    [ExportGroup("Hull")]
    [Export] public float BowOffset = 1.15f;
    [Export] public float SternOffset = 0.95f;
    [Export] public float BeamOffset = 0.4f;

    [ExportGroup("Water Physics")]
    [Export] public float RideHeight = 0.15f;
    [Export] public float SuspensionStrength = 65f;
    [Export] public float SuspensionDamping = 9f;
    [Export] public float WaterContactRange = 0.25f;
    [Export] public float MaxWaterAcceleration = 100f;
    [Export] public float GravityScale = 1.8f;
    [Export] public float LandingDamping = 0.65f;
    [Export] public float PlaningLift = 0.25f;

    [ExportGroup("Drive")]
    [Export] public float MaxSpeed = 24f;
    [Export] public float ReverseSpeed = 7f;
    [Export] public float Acceleration = 16f;
    [Export] public float Brake = 26f;
    [Export] public float CoastDrag = 5f;
    [Export] public float TurnSpeed = 1.7f;
    [Export] public float Grip = 14f;
    [Export] public float RedirectAcceleration = 28f;
    [Export] public float RedirectDrag = 14f;

    [ExportGroup("Air Control")]
    [Export] public float AirTurnSpeed = 3f;

    [ExportGroup("Hull Orientation")]
    [Export] public float AlignSharpness = 8f;
    [Export] public float AirAlignSharpness = 1.5f;
    [Export] public float TurnBankDegrees = 22f;
    [Export] public float PlaningPitchDegrees = 5f;

    [ExportGroup("Debug")]
    [Export] public bool ShowWaterProbes = true;

    private readonly MeshInstance3D[] _waterProbes =
        new MeshInstance3D[4];

    public float Heading
    {
        get => _yaw;
        protected set => _yaw = value;
    }
    public bool IsAirborne
    {
        get => _airborne;
        protected set => _airborne = value;
    }
    public float Speed => new Vector2(Velocity.X, Velocity.Z).Length();

    private float _yaw;
    private bool _airborne;
    private float _pitch;
    private float _roll;

    public override void _Ready()
    {
        MotionMode = MotionModeEnum.Floating;

        _yaw = GlobalRotation.Y;

        ResolveWater();

        if (Water != null)
        {
            Vector3 position = GlobalPosition;

            position.Y = Water.HeightAt(
                position.X,
                position.Z
            ) + RideHeight;

            GlobalPosition = position;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (dt <= 0f)
            return;

        ResolveWater();

        float steer = Input.GetAxis(
            "move_left",
            "move_right"
        );

        float throttle = Input.GetAxis(
            "move_back",
            "move_forward"
        );

        UpdateDrive(steer, throttle, dt);
        UpdateWaterPhysics(dt);

        MoveAndSlide();

        // DEBUG: Follow the exact water height.
        if (Water != null && Water.IsInitialized && AllowSurfaceLock)
        {
            Vector3 position = GlobalPosition;

            position.Y = Water.HeightAt(
                position.X,
                position.Z
            ) + RideHeight;

            GlobalPosition = position;

            _airborne = false;
        }


        UpdateHullOrientation(steer, dt);

        UpdateWaterProbes();
    }

    protected virtual void UpdateDrive(
        float steer,
        float throttle,
        float dt
    )
    {
        // In the air the nose can be aimed, but velocity stays on the jump arc.
        if (_airborne)
        {
            _yaw -= steer * AirTurnSpeed * dt;
            return;
        }

        Vector3 horizontal = new Vector3(
            Velocity.X,
            0f,
            Velocity.Z
        );

        Vector3 forward = FlatForward(_yaw);

        float forwardSpeed = horizontal.Dot(forward);

        float speedBlend = Mathf.Clamp(
            Mathf.Abs(forwardSpeed) / MaxSpeed,
            0f,
            1f
        );

        float turn = Mathf.Lerp(
            0.35f,
            1f,
            speedBlend
        ) * TurnSpeed;

        _yaw -= steer * turn * dt;

        forward = FlatForward(_yaw);
        Vector3 right = forward.Cross(Vector3.Up);

        forwardSpeed = horizontal.Dot(forward);
        float sideSpeed = horizontal.Dot(right);

        float speed = horizontal.Length();
        float alignment = speed > 0.01f
            ? Mathf.Clamp(forwardSpeed / speed, -1f, 1f)
            : 1f;

        // Speed that is not pointing along the nose is decelerated.
        float misalignment = 1f - alignment;

        if (misalignment > 0f && speed > 0.01f)
        {
            float dragged = Mathf.MoveToward(
                speed,
                0f,
                RedirectDrag * misalignment * dt
            );

            float scale = dragged / speed;
            forwardSpeed *= scale;
            sideSpeed *= scale;
        }

        float targetForward;
        float rate;

        if (throttle > 0f)
        {
            targetForward = MaxSpeed * throttle;
            rate = Acceleration;
        }
        else if (throttle < 0f)
        {
            targetForward = ReverseSpeed * throttle;
            rate = Brake;
        }
        else
        {
            targetForward = 0f;
            rate = CoastDrag;
        }

        // A landing facing away from the jump has to slow down before it can accelerate away.
        bool opposing =
            (targetForward > 0f && forwardSpeed < 0f) ||
            (targetForward < 0f && forwardSpeed > 0f) ||
            (targetForward == 0f && forwardSpeed < 0f);

        if (opposing)
            rate = Mathf.Max(rate, RedirectAcceleration);

        forwardSpeed = Mathf.MoveToward(
            forwardSpeed,
            targetForward,
            rate * dt
        );

        float sideRate = alignment < 0.5f
            ? Mathf.Max(Grip, RedirectAcceleration)
            : Grip;

        sideSpeed = Mathf.MoveToward(
            sideSpeed,
            0f,
            sideRate * dt
        );

        horizontal =
            forward * forwardSpeed +
            right * sideSpeed;

        Velocity = new Vector3(
            horizontal.X,
            Velocity.Y,
            horizontal.Z
        );
    }

    protected virtual bool AllowSurfaceLock => true;

    protected virtual void UpdateWaterPhysics(float dt)
    {
        Vector3 velocity = Velocity;

        float gravity = GetGravity().Y * GravityScale;

        // Gravity always acts on the hull.
        velocity.Y += gravity * dt;

        if (Water == null)
        {
            _airborne = true;
            Velocity = velocity;
            return;
        }

        float waterHeight = SampleHullHeight();

        float speedBlend = Mathf.Clamp(
            Speed / MaxSpeed,
            0f,
            1f
        );

        // The hull rides higher as it gains speed.
        float lift = PlaningLift * speedBlend * speedBlend;

        float targetHeight =
            waterHeight + RideHeight + lift;

        float displacement =
            targetHeight - GlobalPosition.Y;

        bool wasAirborne = _airborne;

        _airborne = displacement < -WaterContactRange;

        if (!_airborne)
        {
            if (wasAirborne && velocity.Y < 0f)
                velocity.Y *= LandingDamping;

            // Spring pushes against vertical displacement.
            float spring =
                displacement * SuspensionStrength;

            // Damping resists vertical oscillation.
            float damping =
                -velocity.Y * SuspensionDamping;

            // Counteract gravity near the resting height.
            float buoyancy = -gravity;

            float waterAcceleration =
                spring + damping + buoyancy;

            // Water pushes upward, but cannot pull the ski down.
            waterAcceleration = Mathf.Clamp(
                waterAcceleration,
                0f,
                MaxWaterAcceleration
            );

            velocity.Y += waterAcceleration * dt;
        }

        Velocity = velocity;
    }

    protected virtual float AdditionalPitchDegrees => 0f;

    protected float SampleHullHeight()
    {
        Vector3 position = GlobalPosition;
        Vector3 forward = FlatForward(_yaw);
        Vector3 right = forward.Cross(Vector3.Up);

        float bow = SampleHeight(
            position + forward * BowOffset
        );

        float stern = SampleHeight(
            position - forward * SternOffset
        );

        float port = SampleHeight(
            position - right * BeamOffset
        );

        float starboard = SampleHeight(
            position + right * BeamOffset
        );

        return (bow + stern + port + starboard) * 0.25f;
    }

    private void UpdateHullOrientation(
        float steer,
        float dt
    )
    {
        float targetPitch = 0f;
        float targetRoll = 0f;

        float speedBlend = Mathf.Clamp(
            Speed / MaxSpeed,
            0f,
            1f
        );

        if (!_airborne && Water != null)
        {
            Vector3 position = GlobalPosition;
            Vector3 forward = FlatForward(_yaw);
            Vector3 right = forward.Cross(Vector3.Up);

            float bow = SampleHeight(
                position + forward * BowOffset
            );

            float stern = SampleHeight(
                position - forward * SternOffset
            );

            float port = SampleHeight(
                position - right * BeamOffset
            );

            float starboard = SampleHeight(
                position + right * BeamOffset
            );

            // Follow the longitudinal wave slope.
            targetPitch = Mathf.Atan2(
                bow - stern,
                BowOffset + SternOffset
            );

            // Follow the lateral wave slope.
            targetRoll = Mathf.Atan2(
                starboard - port,
                BeamOffset * 2f
            );

            targetPitch += Mathf.DegToRad(AdditionalPitchDegrees);

            // Raise the nose when planing.
            targetPitch += Mathf.DegToRad(
                PlaningPitchDegrees
            ) * speedBlend;

            // Lean into corners.
            targetRoll -= steer *
                Mathf.DegToRad(TurnBankDegrees) *
                speedBlend;
        }

        float sharpness = _airborne
            ? AirAlignSharpness
            : AlignSharpness;

        float blend =
            1f - Mathf.Exp(-sharpness * dt);

        _pitch = Mathf.LerpAngle(
            _pitch,
            targetPitch,
            blend
        );

        _roll = Mathf.LerpAngle(
            _roll,
            targetRoll,
            blend
        );

        Basis yawBasis = new Basis(
            Vector3.Up,
            _yaw
        );

        Basis pitchBasis = new Basis(
            Vector3.Right,
            _pitch
        );

        Basis rollBasis = new Basis(
            Vector3.Back,
            _roll
        );

        GlobalBasis = yawBasis * pitchBasis * rollBasis;
    }

    private float SampleHeight(Vector3 position)
    {
        return Water.HeightAt(position.X, position.Z);
    }

    private void ResolveWater()
    {
        if (Water != null && !IsInstanceValid(Water))
            Water = null;

        if (Water == null)
        {
            Water = GetTree()
                .GetFirstNodeInGroup("water_surface")
                as WaterSurface;
        }
    }

    private static Vector3 FlatForward(float yaw)
    {
        return new Vector3(
            -Mathf.Sin(yaw),
            0f,
            -Mathf.Cos(yaw)
        );
    }

    private void CreateWaterProbes()
    {
        Color[] colors =
        {
        Colors.Red,     // Bow
        Colors.Green,   // Stern
        Colors.Yellow,  // Port
        Colors.Cyan     // Starboard
    };

        string[] names =
        {
        "BowProbe",
        "SternProbe",
        "PortProbe",
        "StarboardProbe"
    };

        for (int i = 0; i < 4; i++)
        {
            MeshInstance3D probe = new MeshInstance3D();

            probe.Name = names[i];

            probe.Mesh = new SphereMesh
            {
                Radius = 0.12f,
                Height = 0.24f
            };

            probe.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = colors[i],
                ShadingMode =
                    BaseMaterial3D.ShadingModeEnum.Unshaded
            };

            AddChild(probe);

            // Prevent the probes from inheriting hull rotation.
            probe.TopLevel = true;

            _waterProbes[i] = probe;
        }
    }

    private void UpdateWaterProbes()
    {
        if (!ShowWaterProbes || Water == null)
            return;

        if (_waterProbes[0] == null)
            CreateWaterProbes();

        Vector3 position = GlobalPosition;

        Vector3 forward = FlatForward(_yaw);
        Vector3 right = forward.Cross(Vector3.Up);

        Vector3[] points =
        {
        position + forward * BowOffset,
        position - forward * SternOffset,
        position - right * BeamOffset,
        position + right * BeamOffset
    };

        for (int i = 0; i < points.Length; i++)
        {
            Vector3 point = points[i];

            point.Y = Water.HeightAt(point.X, point.Z);

            _waterProbes[i].GlobalPosition = point;
        }
    }
}