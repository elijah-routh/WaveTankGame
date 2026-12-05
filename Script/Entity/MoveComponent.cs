using Godot;
using Game.Entity;

namespace Game.Components
{
    public partial class MoveComponent : Node, IMovable, IKnockable
    {
        // For composed objects, this is the only initial mode setting that matters.
        [Export] public MoveMode InitialMode { get; set; } = MoveMode.Grounded;

        public WaterPhysicsComponent WaterPhysics { get; private set; }
        public FlightComponent Flight { get; private set; }
        public MoveMode Mode
        {
            get => _mode;
            set => TrySetMode(value); 
        }

        private MoveMode _mode = MoveMode.Grounded;
        private float _moveSpeed;
        private float _acceleration;
        private float _friction;
        private float _gravity;
        private CharacterBody3D _body;
        private Vector3 _horizontalVelocity;
        private Vector3 _knockbackVelocity;
        private float _verticalVelocity;
        private bool _wasUsingSpecial;
        private CharacterBody3D.MotionModeEnum _originalMotionMode;
        private float _pendingVerticalImpulse;
        private float _unappliedLandImpulseY;

        private bool HasWaterHandler => WaterPhysics != null && IsInstanceValid(WaterPhysics);
        private bool HasFlightHandler => Flight != null && IsInstanceValid(Flight);
        private bool UsesSpecial => _mode == MoveMode.Ballistic ||
            (HasWaterHandler && WaterPhysics.SupportsMode(_mode)) ||
            (HasFlightHandler && Flight.SupportsMode(_mode));

        public void Initialize(float moveSpeed, float acceleration, float friction, float gravity)
        {
            _moveSpeed = moveSpeed;
            _acceleration = acceleration;
            _friction = friction;
            _gravity = gravity;
        }

        public override void _Ready()
        {
            _body = GetParent() as CharacterBody3D ?? Owner as CharacterBody3D;
            if (_body == null)
            {
                GD.PushError($"{Name}: Owner or parent must be CharacterBody3D.");
                SetPhysicsProcess(false);
                return;
            }

            _originalMotionMode = _body.MotionMode;
            foreach (Node child in _body.GetChildren())
            {
                if (child is WaterPhysicsComponent water)
                    WaterPhysics ??= water;
                else if (child is FlightComponent flight)
                    Flight ??= flight;
            }

            // Allow default-priority enemy controllers to issue movement commands first.
            if (HasWaterHandler || HasFlightHandler || InitialMode == MoveMode.Ballistic)
                ProcessPhysicsPriority = 10;

            TrySetMode(InitialMode);
        }

        public bool SupportsMode(MoveMode mode)
        {
            if (mode is MoveMode.Grounded or MoveMode.Ballistic or MoveMode.Disabled)
                return true;
            bool water = HasWaterHandler && WaterPhysics.SupportsMode(mode);
            bool flight = HasFlightHandler && Flight.SupportsMode(mode);
            return water ^ flight; // Exactly one handler must claim a specialized mode.
        }

        public bool TrySetMode(MoveMode mode)
        {
            if (!SupportsMode(mode))
            {
                GD.PushError($"{Name}: no unique implemented handler for {mode}. Keeping {_mode}.");
                return false;
            }
            // Do not reset velocity or issue movement here. The next physics tick
            // delegates to the new mode using the existing body velocity.
            _mode = mode;
            return true;
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_body == null) return;
            float dt = (float)delta;
            if (dt <= 0f) return;

            // An independently removed handler must not leave an invalid mode active.
            if (!SupportsMode(_mode))
            {
                GD.PushWarning($"{Name}: handler for {_mode} disappeared; falling ballistically.");
                _mode = MoveMode.Ballistic;
            }

            // Also needed during flight and ballistic motion for water-entry tests.
            if (HasWaterHandler)
                WaterPhysics.RefreshSurface();

            bool waterActive = HasWaterHandler && WaterPhysics.SupportsMode(_mode);
            bool flightActive = HasFlightHandler && Flight.SupportsMode(_mode);
            if (HasWaterHandler && !waterActive) WaterPhysics.MarkInactive();
            if (HasFlightHandler && !flightActive) Flight.MarkInactive();

            // Disabled deliberately freezes locomotion, including gravity/knockback.
            // It is not the mode for a natural fall (use Ballistic instead).
            if (_mode == MoveMode.Disabled)
            {
                _body.MotionMode = _originalMotionMode;
                _body.Velocity = Vector3.Zero;
                _horizontalVelocity = _knockbackVelocity = Vector3.Zero;
                _verticalVelocity = _pendingVerticalImpulse = _unappliedLandImpulseY = 0f;
                _wasUsingSpecial = false;
                if (HasWaterHandler) WaterPhysics.UpdateVisualAlignment(_mode, dt);
                return;
            }

            if (waterActive || flightActive || _mode == MoveMode.Ballistic)
            {
                _body.MotionMode = CharacterBody3D.MotionModeEnum.Floating;
                // All non-ground modes integrate the same actual vertical velocity.
                // Knockback Y is a one-time impulse; do not add it twice on a transition.
                _knockbackVelocity.Y = 0f;
                _knockbackVelocity = _knockbackVelocity.Lerp(Vector3.Zero,
                    Mathf.Clamp(_friction * dt, 0f, 1f));
                float v = _body.Velocity.Y + _pendingVerticalImpulse + _unappliedLandImpulseY;
                _pendingVerticalImpulse = _unappliedLandImpulseY = 0f;

                if (waterActive)
                    v = WaterPhysics.StepVertical(_mode, v, _gravity, dt);
                else if (flightActive)
                {
                    float? surface = HasWaterHandler && WaterPhysics.HasWater
                        ? WaterPhysics.SurfaceHeight : (float?)null;
                    v = Flight.StepVertical(_mode, v, _gravity, dt, surface);
                }
                else // Ballistic: gravity only, preserving incoming velocity.
                    v -= Mathf.Max(0f, _gravity) * dt;

                _body.Velocity = new Vector3(
                    _horizontalVelocity.X + _knockbackVelocity.X, v,
                    _horizontalVelocity.Z + _knockbackVelocity.Z);
                _wasUsingSpecial = true;
            }
            else // Grounded: retain the previous land-enemy movement path.
            {
                if (_wasUsingSpecial)
                {
                    _body.MotionMode = _originalMotionMode;
                    _verticalVelocity = _body.Velocity.Y;
                    _wasUsingSpecial = false;
                }
                _knockbackVelocity.Y += _pendingVerticalImpulse;
                _pendingVerticalImpulse = 0f;
                if (!_body.IsOnFloor())
                    _verticalVelocity -= _gravity * dt;
                else if (_verticalVelocity < 0f)
                    _verticalVelocity = -0.1f;
                _knockbackVelocity = _knockbackVelocity.Lerp(Vector3.Zero, _friction * dt);
                _body.Velocity = new Vector3(
                    _horizontalVelocity.X + _knockbackVelocity.X,
                    _verticalVelocity + _knockbackVelocity.Y,
                    _horizontalVelocity.Z + _knockbackVelocity.Z);
            }

            // The only movement call for composed bodies.
            _body.MoveAndSlide();
            _unappliedLandImpulseY = 0f;
            if (_wasUsingSpecial) _verticalVelocity = _body.Velocity.Y;
            if (HasWaterHandler) WaterPhysics.UpdateVisualAlignment(_mode, dt);
        }

        public void Move(Vector3 direction)
        {
            if (_body == null || _mode == MoveMode.Disabled) return;
            direction.Y = 0f;
            direction = direction.Normalized();
            float dt = (float)GetPhysicsProcessDeltaTime();
            _horizontalVelocity = _horizontalVelocity.Lerp(direction * _moveSpeed, _acceleration * dt);
        }

        public void Move(Vector3 direction, float speedMultiplier)
        {
            if (_body == null || _mode == MoveMode.Disabled) return;
            direction.Y = 0f;
            direction = direction.Normalized();
            float dt = (float)GetPhysicsProcessDeltaTime();
            float blend = Mathf.Clamp(_acceleration * dt, 0f, 1f);
            _horizontalVelocity = _horizontalVelocity.Lerp(
                direction * (_moveSpeed * Mathf.Max(0f, speedMultiplier)), blend);
        }

        public void Stop()
        {
            float dt = (float)GetPhysicsProcessDeltaTime();
            _horizontalVelocity = _horizontalVelocity.Lerp(Vector3.Zero, _friction * dt);
        }

        public void ApplyKnockback(Vector3 force)
        {
            if (_mode == MoveMode.Disabled) return;
            if (UsesSpecial)
            {
                _pendingVerticalImpulse += force.Y;
                _knockbackVelocity += new Vector3(force.X, 0f, force.Z);
            }
            else
            {
                _knockbackVelocity += force;
                _unappliedLandImpulseY += force.Y;
            }
        }
    }
}
