using Game.Components;
using Game.Entity;
using Godot;

public partial class TwinTankController : CharacterBody3D, IDamageable
{
    [Export] public Node3D CameraPivot;
    [Export] public BoostComponent Boost;
    [Export] public HealthComponent Health;
    [Export] public HealthBar HealthBar;

    [ExportGroup("Movement")]
    [Export] public float MoveSpeed = 12f;
    [Export] public float ReverseSpeed = 6f;
    [Export] public float Acceleration = 20f;
    [Export] public float Brake = 28f;
    [Export] public float TurnSpeed = 2.5f;
    [Export] public float ReverseAngleDegrees = 120f;

    private float _forwardSpeed;

    public override void _Ready()
    {
        if (Health == null)
            return;

        Health.HealthChanged += OnHealthChanged;

        if (HealthBar == null)
            return;

        HealthBar.InitHealth(Health.MaxHealth);
        HealthBar.Health = Health.CurrentHealth;
    }

    public void TakeDamage(float damage)
    {
        Health?.TakeDamage(damage);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector3 wish = GetCameraRelativeDirection(PlayerInput.Movement, CameraPivot);

        float throttle = 0f;
        bool reverse = false;

        if (wish != Vector3.Zero)
        {
            throttle = 1f;
            reverse = ShouldReverse(wish);
            Vector3 faceDirection = reverse ? -wish : wish;
            TurnToward(Mathf.Atan2(faceDirection.X, faceDirection.Z), dt);
        }

        Boost?.Tick(dt, throttle, IsOnFloor());

        float topSpeed = 0f;

        if (throttle > 0f)
        {
            topSpeed = reverse ? ReverseSpeed : MoveSpeed;

            if (Boost != null)
                topSpeed = Boost.GetMaxSpeed(topSpeed);

            if (reverse)
                topSpeed = -topSpeed;
        }

        float rate = throttle == 0f
            ? Brake
            : Boost != null
                ? Boost.GetAcceleration(Acceleration)
                : Acceleration;

        _forwardSpeed = Mathf.MoveToward(_forwardSpeed, topSpeed, rate * dt);

        Vector3 drive = GlobalBasis.Z;
        drive.Y = 0f;

        if (drive.LengthSquared() > 0.001f)
            drive = drive.Normalized();
        else
            drive = Vector3.Zero;

        Vector3 velocity = drive * _forwardSpeed;
        velocity.Y = Velocity.Y;

        if (!IsOnFloor())
            velocity += GetGravity() * dt;

        Velocity = velocity;
        MoveAndSlide();
    }

    private bool ShouldReverse(Vector3 wish)
    {
        Vector3 nose = GlobalBasis.Z;
        nose.Y = 0f;

        if (nose.LengthSquared() < 0.001f)
            return false;

        float angle = nose.Normalized().SignedAngleTo(wish, Vector3.Up);
        return Mathf.Abs(angle) > Mathf.DegToRad(ReverseAngleDegrees);
    }

    private void TurnToward(float targetYaw, float delta)
    {
        float difference = Mathf.AngleDifference(Rotation.Y, targetYaw);
        float step = Mathf.Clamp(difference, -TurnSpeed * delta, TurnSpeed * delta);

        Vector3 rotation = Rotation;
        rotation.Y += step;
        Rotation = rotation;
    }

    private void OnHealthChanged(float currentHealth, float maxHealth)
    {
        if (HealthBar == null)
            return;

        HealthBar.Health = currentHealth;
    }

    private static Vector3 GetCameraRelativeDirection(Vector2 input, Node3D cameraPivot)
    {
        if (input == Vector2.Zero || cameraPivot == null)
            return Vector3.Zero;

        float yaw = cameraPivot.GlobalRotation.Y;

        Vector3 forward = new Vector3(
            -Mathf.Sin(yaw),
            0,
            -Mathf.Cos(yaw)
        );

        Vector3 right = new Vector3(
            Mathf.Cos(yaw),
            0,
            -Mathf.Sin(yaw)
        );

        return (right * -input.X + forward * input.Y).Normalized();
    }
}
