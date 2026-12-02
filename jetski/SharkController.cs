using Godot;

/// <summary>
/// The left stick picks a direction relative to the camera. The shark turns to face it, then runs that way.
/// </summary>
public partial class SharkController : JetskiController
{
    [ExportGroup("Shark")]
    [Export] public float TurnRate = 4.5f;
    [Export] public float DiveDepth = 2.4f;
    [Export] public float DivePitchDegrees = -28f;
    [Export] public float BoostMultiplier = 1.5f;
    [Export] public float BoostAcceleration = 42f;
    [Export] public float BoostDuration = 1.2f;
    [Export] public float BoostCooldown = 4f;

    private SharkCamera _camera;
    private BoostBar _boostBar;
    private float _boostTime;
    private float _cooldown;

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

        float previousHeading = Heading;

        if (wish.LengthSquared() > 0.0001f)
        {
            float desiredYaw = Mathf.Atan2(-wish.X, -wish.Z);
            Heading = Mathf.RotateToward(Heading, desiredYaw, TurnRate * dt);
        }

        TickBoost(dt);

        if (IsAirborne)
            return;

        float yawDelta = Mathf.AngleDifference(previousHeading, Heading);
        Vector3 forward = new Vector3(-Mathf.Sin(Heading), 0f, -Mathf.Cos(Heading));
        Vector3 right = forward.Cross(Vector3.Up);
        Vector3 horizontal = new Vector3(Velocity.X, 0f, Velocity.Z);

        if (horizontal.LengthSquared() > 0f)
            horizontal = horizontal.Rotated(Vector3.Up, yawDelta);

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

        if (Input.IsActionJustPressed("boost") && _boostTime <= 0f && _cooldown <= 0f)
            _boostTime = BoostDuration;

        float charge = _boostTime > 0f
            ? 0f
            : _cooldown <= 0f
                ? 1f
                : 1f - _cooldown / BoostCooldown;

        _boostBar?.SetCharge(charge);
    }

    protected override float AdditionalPitchDegrees =>
        Input.IsActionPressed("dive") ? DivePitchDegrees : 0f;

    protected override bool AllowSurfaceLock => !Input.IsActionPressed("dive");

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

        float targetHeight = SampleHullHeight() - DiveDepth;
        float displacement = targetHeight - GlobalPosition.Y;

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
