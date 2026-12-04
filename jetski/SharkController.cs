using Godot;

/// <summary>
/// The left stick picks a direction relative to the camera. The shark turns to face it, then runs that way.
/// </summary>
public partial class SharkController : JetskiController
{
    [ExportGroup("Shark")]
    [Export] public float TurnRate = 4.5f;
    [Export] public float BackwardDrag = 18f;
    [Export] public float DiveDepth = 2.4f;
    [Export] public float DiveMin = 2.4f;
    [Export] public float DivePitchDegrees = -28f;
    [Export] public float DiveSway = 0.25f;
    [Export] public float DiveSwayPeriod = 3f;
    [Export] public float BoostMultiplier = 1.5f;
    [Export] public float BoostAcceleration = 42f;
    [Export] public float BoostDuration = 1.2f;
    [Export] public float BoostCooldown = 4f;
    [Export] public float AirBoostUp = 8f;

    private SharkCamera _camera;
    private BoostBar _boostBar;
    private float _boostTime;
    private float _cooldown;
    private bool _boostStarted;

    public override void _Ready()
    {
        base._Ready();
        _camera = GetNodeOrNull<SharkCamera>("CameraRig");
        _boostBar = GetNodeOrNull<BoostBar>("HUD/BoostPanel/BoostBar");
        _boostBar?.SetCharge(1f);
    }

    protected override void UpdateDrive(float steer, float throttle, float dt)
    {
        float cameraYaw = _camera != null ? _camera.Yaw : Heading;
        Vector3 cameraForward = new Vector3(-Mathf.Sin(cameraYaw), 0f, -Mathf.Cos(cameraYaw));
        Vector3 cameraRight = cameraForward.Cross(Vector3.Up);
        Vector3 wish = cameraForward * throttle + cameraRight * steer;

        if (wish.LengthSquared() > 0.0001f)
        {
            float desiredYaw = Mathf.Atan2(-wish.X, -wish.Z);
            Heading = Mathf.RotateToward(Heading, desiredYaw, TurnRate * dt);
        }

        TickBoost(dt);

        if (IsAirborne)
        {
            if (_boostStarted)
                AirDash(wish);
            return;
        }

        Vector3 forward = new Vector3(-Mathf.Sin(Heading), 0f, -Mathf.Cos(Heading));
        Vector3 right = forward.Cross(Vector3.Up);
        Vector3 horizontal = new Vector3(Velocity.X, 0f, Velocity.Z);

        float forwardSpeed = horizontal.Dot(forward);
        float sideSpeed = horizontal.Dot(right);
        float stick = Mathf.Clamp(wish.Length(), 0f, 1f);

        float targetForward = MaxSpeed * stick;
        float rate = stick > 0f ? Acceleration : CoastDrag;

        if (_boostTime > 0f)
        {
            targetForward = Mathf.Max(targetForward, MaxSpeed * BoostMultiplier);
            rate = BoostAcceleration;
        }

        if (forwardSpeed < 0f)
            forwardSpeed = Mathf.MoveToward(forwardSpeed, 0f, BackwardDrag * dt);

        forwardSpeed = Mathf.MoveToward(forwardSpeed, targetForward, rate * dt);
        sideSpeed = Mathf.MoveToward(sideSpeed, 0f, Grip * dt);

        horizontal = forward * forwardSpeed + right * sideSpeed;
        Velocity = new Vector3(horizontal.X, Velocity.Y, horizontal.Z);
    }

    private void TickBoost(float dt)
    {
        bool boostJustEnded = false;

        if (_boostTime > 0f)
        {
            _boostTime = Mathf.Max(_boostTime - dt, 0f);
            boostJustEnded = _boostTime <= 0f;
        }

        if (_cooldown > 0f && !boostJustEnded)
            _cooldown = Mathf.Max(_cooldown - dt, 0f);

        if (boostJustEnded)
            _cooldown = BoostCooldown;

        _boostStarted = false;
        if (Input.IsActionJustPressed("boost") && _boostTime <= 0f && _cooldown <= 0f)
        {
            _boostTime = BoostDuration;
            _boostStarted = true;
        }

        float charge = _boostTime > 0f
            ? 0f
            : _cooldown <= 0f
                ? 1f
                : 1f - _cooldown / BoostCooldown;

        _boostBar?.SetCharge(charge);
    }

    private void AirDash(Vector3 wish)
    {
        Vector3 dash;
        if (wish.LengthSquared() > 0.0001f)
        {
            dash = wish.Normalized();
            Heading = Mathf.Atan2(-dash.X, -dash.Z);
        }
        else
        {
            dash = new Vector3(-Mathf.Sin(Heading), 0f, -Mathf.Cos(Heading));
        }

        float dashSpeed = MaxSpeed * BoostMultiplier;
        Velocity = new Vector3(
            dash.X * dashSpeed,
            Mathf.Max(Velocity.Y + AirBoostUp, AirBoostUp),
            dash.Z * dashSpeed
        );
    }

    protected override bool FollowSurfacePitch =>
        !Input.IsActionPressed("dive") || Water == null;

    protected override float AdditionalPitchDegrees
    {
        get
        {
            if (!Input.IsActionPressed("dive") || Water == null)
                return 0f;

            float displacement = DiveTargetHeight() - GlobalPosition.Y;
            float command = displacement * SuspensionStrength - Velocity.Y * SuspensionDamping;
            float amount = Mathf.Clamp(command / Mathf.Max(MaxWaterAcceleration, 0.01f), -1f, 1f);
            if (Mathf.Abs(amount) < 0.08f)
                amount = 0f;

            return amount * Mathf.Abs(DivePitchDegrees);
        }
    }

    private float DiveTargetHeight()
    {
        float baseHeight = Water.GlobalPosition.Y - DiveDepth;
        float waterHeight = SampleHullHeight();
        float target = waterHeight - baseHeight < DiveMin
            ? waterHeight - DiveMin
            : baseHeight;

        float period = Mathf.Max(DiveSwayPeriod, 0.01f);
        float sway = Mathf.Sin(Time.GetTicksMsec() / 1000f * Mathf.Tau / period) * DiveSway;
        return target + sway;
    }

    protected override void UpdateWaterPhysics(float dt)
    {
        if (!Input.IsActionPressed("dive") || Water == null)
        {
            base.UpdateWaterPhysics(dt);
            return;
        }

        Vector3 velocity = Velocity;
        float gravity = GetGravity().Y * GravityScale;
        velocity.Y += gravity * dt;

        float displacement = DiveTargetHeight() - GlobalPosition.Y;

        IsAirborne = false;

        float spring = displacement * SuspensionStrength;
        float damping = -velocity.Y * SuspensionDamping;
        float waterAcceleration = Mathf.Clamp(
            spring + damping,
            -MaxWaterAcceleration,
            MaxWaterAcceleration
        );

        velocity.Y += (waterAcceleration - gravity) * dt;
        Velocity = velocity;
    }
}
