using Godot;
using Game.Components;

namespace Game.Enemy
{
    public class PufferDiveState : EnemyStateBase<PufferfishController>
    {
        private float _elapsed;
        public PufferDiveState(PufferfishController fish, EnemyBase enemy) : base(fish, enemy) { }
        public override void Enter()
        {
            _elapsed = 0f;
            UpdateMedium();
            Brain.Water.SwimVerticalSpeed = Mathf.Max(0f, Brain.DiveVerticalSpeed);
            Brain.Water.SwimVerticalAcceleration = Mathf.Max(0f, Brain.DiveAcceleration);
            Brain.Water.VerticalInput = -1f;
            Brain.SetInflated(false);
            Brain.PlayClip(Brain.DeflateAnimation);
        }
        public override void PhysicsUpdate(double delta)
        {
            _elapsed += (float)delta;
            UpdateMedium();
            Brain.Drive(Brain.TravelDirection, Brain.DiveSpeedMultiplier, (float)delta);
            bool submerged = Brain.WaterSampleReady &&
                Brain.Clearance <= -Mathf.Max(0.1f, Brain.SwimMinimumClearance);
            if ((submerged && _elapsed >= Mathf.Max(0f, Brain.DeflateDuration)) ||
                _elapsed >= Mathf.Max(0.1f, Brain.DiveTimeout))
                Brain.ChangeState(Brain.Swim);
        }
        private void UpdateMedium()
        {
            // Falling and swimming share velocity, but not their acceleration law.
            bool inWater = Brain.WaterSampleReady &&
                Brain.Clearance <= Mathf.Max(0f, Brain.Water.WaterContactRange);
            Brain.Body.Movement.Mode = inWater ? MoveMode.FreeSwimming : MoveMode.Ballistic;
        }
    }
}
