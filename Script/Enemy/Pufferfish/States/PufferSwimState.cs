using Godot;
using Game.Components;

namespace Game.Enemy
{
    public class PufferSwimState : EnemyStateBase<PufferfishController>
    {
        private Vector3 _waypoint;
        private float _duration;
        private float _swimTime;

        public PufferSwimState(PufferfishController fish, EnemyBase enemy) : base(fish, enemy) { }
        public override void Enter()
        {
            Brain.Body.Movement.Mode = MoveMode.Submerged;
            Brain.Water.DepthMode = DepthReference.MeanWaterLevel;
            Brain.Water.TargetDepth = Mathf.Max(0f, Brain.RandomRange(Brain.SwimDepthMin, Brain.SwimDepthMax));
            Brain.Water.MinimumDepth = Mathf.Max(0f, Brain.SwimMinimumClearance);
            Brain.Water.VerticalInput = 0f;
            Brain.SetInflated(false);
            Brain.PlayIdleAnimation();
            _waypoint = Brain.RandomWaypoint();
            _duration = Mathf.Max(0.1f, Brain.RandomRange(Brain.SwimTimeMin, Brain.SwimTimeMax));
            _swimTime = 0f;
        }
        public override void PhysicsUpdate(double delta)
        {
            if (!Brain.WaterSampleReady) { Brain.Body.Movement.Stop(); return; }
            float dt = (float)delta;
            Vector3 direction = Brain.HorizontalDirection(_waypoint);
            if (direction.LengthSquared() < Mathf.Pow(Mathf.Max(0.1f, Brain.WaypointArrivalRadius), 2f))
            {
                _waypoint = Brain.RandomWaypoint();
                direction = Brain.HorizontalDirection(_waypoint);
            }
            Brain.Drive(direction, Brain.SwimSpeedMultiplier, dt);
            // Do not start a leap until the fish is actually submerged.
            if (Brain.Clearance <= -Mathf.Max(0.1f, Brain.Water.MinimumDepth))
                _swimTime += dt;
            if (_swimTime >= _duration)
                Brain.ChangeState(Brain.Leap);
        }
    }
}
