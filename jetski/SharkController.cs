using Godot;

/// <summary>
/// Water hull that drives like a Warthog. The left stick steers and throttles the shark.
/// The camera can look anywhere without changing that direction.
/// </summary>
public partial class SharkController : JetskiController
{
    protected override void UpdateDrive(float steer, float throttle, float dt)
    {
        float speedBlend = Mathf.Clamp(Speed / MaxSpeed, 0f, 1f);
        float turn = Mathf.Lerp(1f, 0.55f, speedBlend) * TurnSpeed;
        float yawDelta = -steer * turn * dt;

        Heading += yawDelta;

        if (IsAirborne)
            return;

        Vector3 forward = new Vector3(-Mathf.Sin(Heading), 0f, -Mathf.Cos(Heading));
        Vector3 right = forward.Cross(Vector3.Up);
        Vector3 horizontal = new Vector3(Velocity.X, 0f, Velocity.Z);

        // The hull takes the momentum with it, the way tires do.
        if (horizontal.LengthSquared() > 0f)
            horizontal = horizontal.Rotated(Vector3.Up, yawDelta);

        float forwardSpeed = horizontal.Dot(forward);
        float sideSpeed = horizontal.Dot(right);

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

        forwardSpeed = Mathf.MoveToward(forwardSpeed, targetForward, rate * dt);
        sideSpeed = Mathf.MoveToward(sideSpeed, 0f, Grip * dt);

        horizontal = forward * forwardSpeed + right * sideSpeed;
        Velocity = new Vector3(horizontal.X, Velocity.Y, horizontal.Z);
    }
}
