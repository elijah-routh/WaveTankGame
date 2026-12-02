using Godot;

public partial class HarpoonController : Node3D
{
    [Export] public Node3D CameraPivot;
    [Export] public Node3D BarrelPivot;
    [Export] public Reticle Reticle;

    public override void _Ready()
    {
        Reticle ??= GetNodeOrNull<Reticle>("../HUD/Reticle");

        if (Reticle != null)
            Reticle.Visible = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        bool aiming = Input.IsActionPressed("aim");

        if (CameraPivot is SharkCamera camera)
            camera.SetAiming(aiming);

        if (Reticle != null)
            Reticle.Visible = aiming;

        AimBarrel();
    }

    private void AimBarrel()
    {
        if (BarrelPivot == null || CameraPivot == null)
            return;

        Node3D parent = BarrelPivot.GetParent<Node3D>();
        if (parent == null)
            return;

        Node3D aim = GetNodeOrNull<Camera3D>("../CameraRig/SpringArm3D/Camera3D") ?? CameraPivot;
        Vector3 cameraForward = -aim.GlobalBasis.Z;
        Vector3 localForward = parent.GlobalBasis.Inverse() * cameraForward;
        float flat = new Vector2(localForward.X, localForward.Z).Length();

        Vector3 rotation = BarrelPivot.Rotation;
        rotation.Y = Mathf.Atan2(localForward.X, localForward.Z);
        rotation.X = Mathf.Atan2(-localForward.Y, flat);
        BarrelPivot.Rotation = rotation;
    }
}
