using Godot;

/// <summary>
/// Orbit camera for the shark. Only the right stick turns it. The shark's heading does not.
/// </summary>
public partial class SharkCamera : Node3D
{
    public float Yaw => _yaw;
    [Export] public Node3D Target;
    [Export] public SpringArm3D SpringArm;

    [Export] public float Distance = 7f;
    [Export] public float LookAtHeight = 1.15f;
    [Export] public float LookAhead = 0f;
    [Export] public float ArmPitchDegrees = 16f;
    [Export] public float PositionSharpness = 10f;

    [ExportGroup("Stick Look")]
    [Export] public float LookYawSpeed = 1.8f;
    [Export] public float LookPitchSpeed = 45f;
    [Export] public float MinArmPitchDegrees = -20f;
    [Export] public float MaxArmPitchDegrees = 50f;

    [ExportGroup("Aim")]
    [Export] public float AimZoom = 4f;
    [Export] public float AimHeightOffset = 1.8f;
    [Export] public float AimSharpness = 8f;

    private float _yaw;
    private float _armPitch;
    private float _aimBlend;
    private float _lookHeight;
    private bool _aiming;
    private bool _placed;

    public override void _Ready()
    {
        TopLevel = true;

        if (Target == null)
            Target = GetParent() as Node3D;

        _armPitch = ArmPitchDegrees;
        _lookHeight = LookAtHeight;

        if (SpringArm != null)
        {
            SpringArm.SpringLength = Distance;
            SpringArm.CollisionMask = 0;
            SpringArm.RotationDegrees = new Vector3(-_armPitch, 0f, 0f);
        }

        if (Target == null)
            return;

        _yaw = Target is JetskiController ski
            ? ski.Heading
            : Target.GlobalRotation.Y;
        GlobalPosition = LookPoint();
        GlobalRotation = new Vector3(0f, _yaw, 0f);
        _placed = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Target == null)
            return;

        float dt = (float)delta;

        UpdateStickLook(dt);
        UpdateAim(dt);

        if (SpringArm != null)
        {
            SpringArm.SpringLength = Mathf.Lerp(Distance, AimZoom, _aimBlend);
            SpringArm.RotationDegrees = new Vector3(-_armPitch, 0f, 0f);
        }

        Vector3 lookPoint = LookPoint();

        if (!_placed)
        {
            GlobalPosition = lookPoint;
            _placed = true;
        }
        else
        {
            float follow = 1f - Mathf.Exp(-PositionSharpness * dt);
            GlobalPosition = GlobalPosition.Lerp(lookPoint, follow);
        }

        GlobalRotation = new Vector3(0f, _yaw, 0f);
    }

    private void UpdateStickLook(float dt)
    {
        float lookX = Input.GetAxis("camera_left", "camera_right");
        float lookY = Input.GetAxis("camera_down", "camera_up");

        _yaw -= lookX * LookYawSpeed * dt;
        _armPitch = Mathf.Clamp(
            _armPitch + lookY * LookPitchSpeed * dt,
            MinArmPitchDegrees,
            MaxArmPitchDegrees
        );
    }

    public void SetAiming(bool aiming)
    {
        _aiming = aiming;
    }

    private void UpdateAim(float dt)
    {
        float target = _aiming ? 1f : 0f;
        _aimBlend = Mathf.Lerp(_aimBlend, target, 1f - Mathf.Exp(-AimSharpness * dt));
        _lookHeight = LookAtHeight + AimHeightOffset * _aimBlend;
    }

    private Vector3 LookPoint()
    {
        Vector3 forward = new Vector3(-Mathf.Sin(_yaw), 0f, -Mathf.Cos(_yaw));
        return Target.GlobalPosition + Vector3.Up * _lookHeight + forward * LookAhead;
    }
}
