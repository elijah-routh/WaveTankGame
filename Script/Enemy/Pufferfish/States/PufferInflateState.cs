using Godot;
using Game.Components;

namespace Game.Enemy
{
    public class PufferInflateState : EnemyStateBase<PufferfishController>
    {
        private float _elapsed;
        public PufferInflateState(PufferfishController fish, EnemyBase enemy) : base(fish, enemy) { }
        public override void Enter()
        {
            _elapsed = 0f;
            if (Brain.Flight == null || !GodotObject.IsInstanceValid(Brain.Flight)) return;
            // Capture an absolute hover elevation once, rather than tracking every wave.
            // Hover clearance still raises the target when a large crest passes underneath.
            Brain.Flight.HoverWorldHeight = Brain.Body.GlobalPosition.Y + Mathf.Max(0f, Brain.BalloonRiseHeight);
            Brain.Flight.HoverMinimumClearance = Mathf.Max(0f, Brain.BalloonMinimumClearance);
            Brain.Flight.UseSurfaceClearance = true;
            Brain.Water.VerticalInput = 0f;
            Brain.Body.Movement.Mode = MoveMode.Hovering;
            Brain.SetInflated(true);
            Brain.PlayClip(Brain.InflateAnimation);
        }
        public override void PhysicsUpdate(double delta)
        {
            _elapsed += (float)delta;
            if (Brain.Body.Movement.Mode != MoveMode.Hovering)
            {
                Brain.ChangeState(Brain.Dive);
                return;
            }
            Brain.Drive(Brain.TravelDirection, Brain.BalloonSpeedMultiplier, (float)delta);
            if (_elapsed >= Mathf.Max(0f, Brain.InflateDuration))
                Brain.ChangeState(Brain.Float);
        }
    }
}
