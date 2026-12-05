using Godot;
using Game.Components;

namespace Game.Enemy
{
    public class PufferFloatState : EnemyStateBase<PufferfishController>
    {
        private float _elapsed;
        private Vector3 _direction;
        private float _duration;
        private float _turnAt;
        public PufferFloatState(PufferfishController fish, EnemyBase enemy) : base(fish, enemy) { }
        public override void Enter()
        {
            _elapsed = 0f;
            // Keep the altitude target and velocity established by Inflate.
            _direction = Brain.TravelDirection;
            _duration = Mathf.Max(0.1f, Brain.RandomRange(Brain.FloatTimeMin, Brain.FloatTimeMax));
            _turnAt = 1.5f;
            Brain.PlayClip(Brain.FloatAnimation);
        }
        public override void PhysicsUpdate(double delta)
        {
            _elapsed += (float)delta;
            if (_elapsed >= _turnAt)
            {
                _direction = Brain.RandomHeading();
                _turnAt = _elapsed + Brain.RandomRange(1.5f, 3f);
            }
            Vector3 home = Brain.HorizontalDirection(Brain.Home);
            if (home.Length() > Mathf.Max(1f, Brain.RoamRadius))
                _direction = home.Normalized();
            Brain.Drive(_direction, Brain.BalloonSpeedMultiplier, (float)delta);
            if (_elapsed >= _duration || !Brain.WaterSampleReady ||
                Brain.Body.Movement.Mode != MoveMode.Hovering)
                Brain.ChangeState(Brain.Dive);
        }
    }
}
