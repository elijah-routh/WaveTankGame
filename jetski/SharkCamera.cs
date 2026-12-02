using Godot;

/// <summary>
/// Warthog chase camera. The right stick orbits around the shark and stays there while it drives.
/// </summary>
public partial class SharkCamera : Node3D
{
    [Export] public Node3D Target;
    [Export] public SpringArm3D SpringArm;

    [Export] public float Distance = 7f;
    [Export] public float LookAtHeight = 1.15f;
    [Export] public float LookAhead = 0f;
    [Export] public float ArmPitchDegrees = 16f;
    [Export] public float YawSharpness = 12f;
    [Export] public float PositionSharpness = 10f;

    [ExportGroup("Stick Look")]
    [Export] public float LookYawSpeed = 1.8f;
    [Export] public float LookPitchSpeed = 45f;
    [Export] public float MinArmPitchDegrees = 4f;
    [Export] public float MaxArmPitchDegrees = 50f;

    private float _yaw;
    private float _lookYaw;
    private float _armPitch;
    private bool _placed;

    public override void _Ready()
    {
        TopLevel = true;

        if (Target == null)
            Target = GetParent() as Node3D;

        _armPitch = ArmPitchDegrees;

        if (SpringArm != null)
        {
            SpringArm.SpringLength = Distance;
            SpringArm.CollisionMask = 0;
            SpringArm.RotationDegrees = new Vector3(-_armPitch, 0f, 0f);
        }

        if (Target == null)
            return;

        _yaw = ReadHeading();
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

        float targetYaw = ReadHeading() + _lookYaw;
        _yaw = Mathf.LerpAngle(_yaw, targetYaw, 1f - Mathf.Exp(-YawSharpness * dt));

        if (SpringArm != null)
            SpringArm.RotationDegrees = new Vector3(-_armPitch, 0f, 0f);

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

        _lookYaw -= lookX * LookYawSpeed * dt;
        _armPitch = Mathf.Clamp(
            _armPitch - lookY * LookPitchSpeed * dt,
            MinArmPitchDegrees,
            MaxArmPitchDegrees
        );
    }

    private Vector3 LookPoint()
    {
        Vector3 forward = new Vector3(-Mathf.Sin(_yaw), 0f, -Mathf.Cos(_yaw));
        return Target.GlobalPosition + Vector3.Up * LookAtHeight + forward * LookAhead;
    }

    private float ReadHeading()
    {
        if (Target is JetskiController ski)
            return ski.Heading;

        return Target.GlobalRotation.Y;
    }
}
