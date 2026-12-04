using Godot;
using Game.Entity;

namespace Game.Components
{
    public partial class MoveComponent : Node, IMovable, IKnockable
    {
        private float _moveSpeed;
        private float _acceleration;
        private float _friction;
        private float _gravity;

        private CharacterBody3D _body;
        private Vector3 _horizontalVelocity;
        private Vector3 _knockbackVelocity;
        private float _verticalVelocity;

        public WaterPhysicsComponent WaterPhysics { get; private set; }
        private bool _wasUsingWater;
        private CharacterBody3D.MotionModeEnum _originalMotionMode;
        private float _pendingWaterImpulseY;
        private float _unappliedLandImpulseY;
        private bool UsesWater => WaterPhysics != null && IsInstanceValid(WaterPhysics) && WaterPhysics.IsActive;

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
                return;
            }

            _originalMotionMode = _body.MotionMode;
            foreach (Node child in _body.GetChildren())
            {
                if (child is WaterPhysicsComponent water)
                {
                    WaterPhysics = water;
                    // Let the default-priority enemy controller submit its commands first.
                    ProcessPhysicsPriority = 10;
                    break;
                }
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_body == null) return;
            float dt = (float)delta;
            if (dt <= 0f) return;

            if (UsesWater)
            {
                _body.MotionMode = CharacterBody3D.MotionModeEnum.Floating;
                // Preserve the body's actual vertical velocity, including collision response.
                // Legacy land knockback is already included in that velocity; don't add it twice.
                _knockbackVelocity.Y = 0f;
                _knockbackVelocity = _knockbackVelocity.Lerp(Vector3.Zero, Mathf.Clamp(_friction * dt, 0f, 1f));
                float v = _body.Velocity.Y + _pendingWaterImpulseY + _unappliedLandImpulseY;
                _pendingWaterImpulseY = 0f;
                _unappliedLandImpulseY = 0f;
                v = WaterPhysics.StepVertical(v, _gravity, dt);
                _body.Velocity = new Vector3(
                    _horizontalVelocity.X + _knockbackVelocity.X,
                    v,
                    _horizontalVelocity.Z + _knockbackVelocity.Z);
                _body.MoveAndSlide();
                _verticalVelocity = _body.Velocity.Y;
                _wasUsingWater = true;
                WaterPhysics.UpdateVisualAlignment(dt);
                return;
            }

            if (_wasUsingWater)
            {
                _body.MotionMode = _originalMotionMode;
                _verticalVelocity = _body.Velocity.Y;
                _wasUsingWater = false;
            }
            // If a mode changed after an impulse was queued, preserve that impulse.
            _knockbackVelocity.Y += _pendingWaterImpulseY;
            _pendingWaterImpulseY = 0f;

            // Original land movement path, unchanged for enemies without a water component.
            if (!_body.IsOnFloor())
                _verticalVelocity -= _gravity * dt;
            else if (_verticalVelocity < 0f)
                _verticalVelocity = -0.1f;

            _knockbackVelocity = _knockbackVelocity.Lerp(Vector3.Zero, _friction * dt);
            _body.Velocity = new Vector3(
                _horizontalVelocity.X + _knockbackVelocity.X,
                _verticalVelocity + _knockbackVelocity.Y,
                _horizontalVelocity.Z + _knockbackVelocity.Z);
            _body.MoveAndSlide();
            _unappliedLandImpulseY = 0f;
            if (WaterPhysics != null && IsInstanceValid(WaterPhysics))
                WaterPhysics.UpdateVisualAlignment(dt);
        }

        public void Move(Vector3 direction)
        {
            if (_body == null) return;
            direction.Y = 0f;
            direction = direction.Normalized();
            float dt = (float)GetPhysicsProcessDeltaTime();
            _horizontalVelocity = _horizontalVelocity.Lerp(direction * _moveSpeed, _acceleration * dt);
        }

        public void Stop()
        {
            float dt = (float)GetPhysicsProcessDeltaTime();
            _horizontalVelocity = _horizontalVelocity.Lerp(Vector3.Zero, _friction * dt);
        }

        public void ApplyKnockback(Vector3 force)
        {
            if (UsesWater)
            {
                // Water damping handles vertical knockback as a one-time velocity change.
                _pendingWaterImpulseY += force.Y;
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
