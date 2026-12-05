using Godot;
using Game.Components;

namespace Game.Enemy 
{
    public partial class PufferfishController : EnemyControllerBase
    {
        [ExportGroup("References")]
        [Export] public PufferAnimationController AnimationController { get; set; }
        // Optional: use the actual AnimationPlayer for additional clips until the
        // PufferAnimationController has dedicated methods for them.
        [Export] public AnimationPlayer SpecialAnimations { get; set; }
        // Optional dedicated visual-only pivot. Leave null if animations handle inflation.
        [Export] public Node3D InflationVisual { get; set; }

        [ExportGroup("Swimming")]
        [Export] public float RoamRadius { get; set; } = 30f;
        [Export] public float SwimDepthMin { get; set; } = 3f;
        [Export] public float SwimDepthMax { get; set; } = 6f;
        [Export] public float SwimMinimumClearance { get; set; } = 1f;
        [Export] public float SwimSpeedMultiplier { get; set; } = 1f;
        [Export] public float SwimTimeMin { get; set; } = 3f;
        [Export] public float SwimTimeMax { get; set; } = 7f;
        [Export] public float WaypointArrivalRadius { get; set; } = 2f;
        [Export] public bool FaceTravelDirection { get; set; } = true;
        [Export] public float TurnSharpness { get; set; } = 8f;

        [ExportGroup("Leap")]
        [Export] public float LeapVerticalSpeed { get; set; } = 15f;
        [Export] public float LeapAcceleration { get; set; } = 35f;
        [Export] public float LeapSpeedMultiplier { get; set; } = 0.85f;
        [Export] public float BreachClearance { get; set; } = 0.6f;
        [Export] public float LeapTimeout { get; set; } = 5f;
        [Export(PropertyHint.Range, "0,1,0.01")]
        public float InflateChance { get; set; } = 1f;

        [ExportGroup("Inflated Float")]
        [Export] public float InflateDuration { get; set; } = 0.6f;
        [Export] public float InflationScale { get; set; } = 1.65f;
        [Export] public float BalloonRiseHeight { get; set; } = 1.5f;
        [Export] public float BalloonMinimumClearance { get; set; } = 1.2f;
        [Export] public float BalloonSpeedMultiplier { get; set; } = 0.15f;
        [Export] public float FloatTimeMin { get; set; } = 4f;
        [Export] public float FloatTimeMax { get; set; } = 8f;

        [ExportGroup("Return To Water")]
        [Export] public float DeflateDuration { get; set; } = 0.6f;
        [Export] public float DiveVerticalSpeed { get; set; } = 7f;
        [Export] public float DiveAcceleration { get; set; } = 20f;
        [Export] public float DiveSpeedMultiplier { get; set; } = 0.6f;
        [Export] public float DiveTimeout { get; set; } = 8f;

        [ExportGroup("Optional Animation Clips")]
        [Export] public string LeapAnimation { get; set; } = "";
        [Export] public string InflateAnimation { get; set; } = "";
        [Export] public string FloatAnimation { get; set; } = "";
        [Export] public string DeflateAnimation { get; set; } = "";

        public PufferSwimState Swim { get; private set; }
        public PufferLeapState Leap { get; private set; }
        public PufferInflateState Inflate { get; private set; }
        public PufferFloatState Float { get; private set; }
        public PufferDiveState Dive { get; private set; }

        internal EnemyBase Body => Enemy;
        internal WaterPhysicsComponent Water => Enemy.Movement.WaterPhysics;
        internal FlightComponent Flight => Enemy.Movement.Flight;
        internal bool WaterSampleReady => Water != null && Water.HasWater;
        // Cached by WaterPhysicsComponent during the previous movement tick.
        internal float Clearance => Body.GlobalPosition.Y - Water.SurfaceHeight;
        internal Vector3 TravelDirection { get; private set; } = Vector3.Forward;
        internal Vector3 Home { get; private set; }
        private readonly RandomNumberGenerator _random = new();
        private Vector3 _restScale = Vector3.One;
        private float _visualScale = 1f;
        private float _scaleTarget = 1f;
        private float _scaleRate = 1f;
        private bool _hasInflationVisual;

        protected override void EnterInitialState()
        {
            if (Water == null)
            {
                GD.PushWarning($"{Name}: Pufferfish requires a sibling WaterPhysicsComponent.");
                base.EnterInitialState();
                return;
            }

            if (Flight == null)
                GD.PushWarning($"{Name}: FlightComponent is missing; inflation will be skipped.");

            _random.Randomize();
            Home = Body.GlobalPosition;
            TravelDirection = RandomHeading();
            if (InflationVisual != null && IsInstanceValid(InflationVisual) && InflationVisual != Body)
            {
                _restScale = InflationVisual.Scale;
                _hasInflationVisual = true;
            }

            Swim = new PufferSwimState(this, Enemy);
            Leap = new PufferLeapState(this, Enemy);
            Inflate = new PufferInflateState(this, Enemy);
            Float = new PufferFloatState(this, Enemy);
            Dive = new PufferDiveState(this, Enemy);
            ChangeState(Swim);
        }

        public override void _PhysicsProcess(double delta)
        {
            base._PhysicsProcess(delta);
            if (_hasInflationVisual && IsInstanceValid(InflationVisual))
            {
                _visualScale = Mathf.MoveToward(_visualScale, _scaleTarget, _scaleRate * (float)delta);
                InflationVisual.Scale = _restScale * _visualScale;
            }
        }

        public override void PlayIdleAnimation() => AnimationController?.PlaySwim();
        public override void PlayDeathAnimation() => AnimationController?.PlayDeath();

        protected override void OnDied()
        {
            if (Water != null)
            {
                Water.VerticalInput = 0f;
                Enemy.Movement.Mode = MoveMode.Sinking;
                Enemy.Movement.Stop();
            }
            SetInflated(false);
            base.OnDied();
        }

        internal float RandomRange(float a, float b) => _random.RandfRange(Mathf.Min(a, b), Mathf.Max(a, b));
        internal bool ShouldInflate() => Flight != null && IsInstanceValid(Flight) &&
            Enemy.Movement.SupportsMode(MoveMode.Hovering) &&
            _random.Randf() < Mathf.Clamp(InflateChance, 0f, 1f);
        internal Vector3 RandomHeading()
        {
            float angle = RandomRange(0f, Mathf.Tau);
            return new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        }

        internal Vector3 RandomWaypoint()
        {
            float radius = Mathf.Sqrt(_random.Randf()) * Mathf.Max(1f, RoamRadius);
            return Home + RandomHeading() * radius;
        }

        internal Vector3 HorizontalDirection(Vector3 target)
        {
            Vector3 d = target - Body.GlobalPosition;
            d.Y = 0f;
            return d;
        }

        internal void Drive(Vector3 direction, float speedMultiplier, float dt)
        {
            direction.Y = 0f;
            if (direction.LengthSquared() > 0.0001f)
                TravelDirection = direction.Normalized();
            Body.Movement.Move(TravelDirection, speedMultiplier);
            if (!FaceTravelDirection) return;
            float yaw = Mathf.Atan2(-TravelDirection.X, -TravelDirection.Z);
            Vector3 rotation = Body.GlobalRotation;
            rotation.Y = Mathf.LerpAngle(rotation.Y, yaw,
                1f - Mathf.Exp(-Mathf.Max(0f, TurnSharpness) * dt));
            Body.GlobalRotation = rotation;
        }

        internal void PlayClip(string name)
        {
            if (SpecialAnimations != null && !string.IsNullOrWhiteSpace(name)
                && SpecialAnimations.HasAnimation(name))
                SpecialAnimations.Play(name);
        }

        internal void SetInflated(bool inflated)
        {
            _scaleTarget = inflated ? Mathf.Max(1f, InflationScale) : 1f;
            float duration = inflated ? InflateDuration : DeflateDuration;
            _scaleRate = Mathf.Abs(_scaleTarget - _visualScale) / Mathf.Max(0.01f, duration);
        }
    }
}
