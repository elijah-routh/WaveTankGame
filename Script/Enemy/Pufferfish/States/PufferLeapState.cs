using Godot;
using Game.Components;

namespace Game.Enemy
{
    public class PufferLeapState : EnemyStateBase<PufferfishController>
    {
        private float _elapsed;
        private Vector3 _heading;
        private bool _breached;
        private bool _inflate;
        public PufferLeapState(PufferfishController fish, EnemyBase enemy) : base(fish, enemy) { }
        public override void Enter()
        {
            _elapsed = 0f;
            _heading = Brain.TravelDirection;
            _breached = false;
            _inflate = Brain.ShouldInflate();
            Brain.Body.Movement.Mode = MoveMode.FreeSwimming;
            Brain.Water.SwimVerticalSpeed = Mathf.Max(0f, Brain.LeapVerticalSpeed);
            Brain.Water.SwimVerticalAcceleration = Mathf.Max(0f, Brain.LeapAcceleration);
            Brain.Water.VerticalInput = 1f;
            Brain.PlayClip(Brain.LeapAnimation);
        }
        public override void PhysicsUpdate(double delta)
        {
            _elapsed += (float)delta;
            // Hold heading through the jump instead of choosing a new waypoint.
            Brain.Drive(_heading, Brain.LeapSpeedMultiplier, (float)delta);
            if (Brain.WaterSampleReady)
            {
                float clearance = Brain.Clearance;
                // Stop powered swimming as soon as the body clears the water.
                // Ballistic mode preserves its upward speed and applies gravity.
                float contact = Mathf.Max(0f, Brain.Water.WaterContactRange);
                if (clearance > contact && Brain.Body.Movement.Mode == MoveMode.FreeSwimming)
                {
                    Brain.Water.VerticalInput = 0f;
                    Brain.Body.Movement.Mode = MoveMode.Ballistic;
                }
                float breach = Mathf.Max(Brain.BreachClearance, Brain.Water.WaterContactRange + 0.05f);
                if (!_breached && clearance >= breach && Brain.Body.Velocity.Y > 0f)
                {
                    _breached = true;
                    Brain.Water.VerticalInput = 0f;
                    if (_inflate) { Brain.ChangeState(Brain.Inflate); return; }
                }
                if ((_breached || Brain.Body.Movement.Mode == MoveMode.Ballistic) &&
                    clearance <= contact && Brain.Body.Velocity.Y <= 0f)
                {
                    Brain.ChangeState(Brain.Dive);
                    return;
                }
            }
            // Fail gracefully if terrain blocks the breach or water is missing.
            if (_elapsed >= Mathf.Max(0.1f, Brain.LeapTimeout))
                Brain.ChangeState(Brain.Dive);
        }
    }
}
