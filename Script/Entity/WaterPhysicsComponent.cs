using Godot;

namespace Game.Components
{
    public enum DepthReference { MeanWaterLevel, LocalSurface, AbsoluteWorldHeight }

    /// <summary> 
    /// Arcade water response for a CharacterBody3D. Does not implement AI or propulsion.
    /// Put directly under the body. MoveComponent drives it when present; otherwise
    /// it can drive a passive floating object itself.
    /// </summary>
    public partial class WaterPhysicsComponent : Node
    {
        [ExportGroup("Water")]
        [Export] public global::WaterSurface Water { get; set; }
        // Used only when there is no sibling MoveComponent.
        [Export] public MoveMode StandaloneMode { get; set; } = MoveMode.Floating;
        [Export] public bool StandaloneWhenNoMoveComponent { get; set; } = true;
        [Export] public float StandaloneGravity { get; set; } = 18f;

        [ExportGroup("Floating")]
        [Export] public float RideHeight { get; set; } = 0.15f;
        [Export] public float SuspensionStrength { get; set; } = 65f;
        [Export] public float SuspensionDamping { get; set; } = 9f;
        [Export] public float WaterContactRange { get; set; } = 0.25f;
        [Export] public float MaxWaterAcceleration { get; set; } = 100f;
        [Export] public float LandingDamping { get; set; } = 0.65f;

        [ExportGroup("Hull Sampling")]
        [Export] public bool UseHullProbes { get; set; } = false;
        [Export] public float BowOffset { get; set; } = 1.15f;
        [Export] public float SternOffset { get; set; } = 0.95f;
        [Export] public float BeamOffset { get; set; } = 0.4f;

        [ExportGroup("Depth Hold")]
        [Export] public DepthReference DepthMode { get; set; } = DepthReference.MeanWaterLevel;
        [Export] public float TargetDepth { get; set; } = 3f;
        [Export] public float MinimumDepth { get; set; } = 1f;
        [Export] public float TargetWorldHeight { get; set; } = -3f;
        [Export] public float DepthStrength { get; set; } = 12f;
        [Export] public float DepthDamping { get; set; } = 5f;
        [Export] public float MaxDepthAcceleration { get; set; } = 25f;

        [ExportGroup("Free Swimming")]
        [Export] public float SwimVerticalSpeed { get; set; } = 5f;
        [Export] public float SwimVerticalAcceleration { get; set; } = 10f;

        [ExportGroup("Sinking")]
        [Export] public float SinkingGravityScale { get; set; } = 0.35f;
        [Export] public float SinkingDrag { get; set; } = 2f;

        [ExportGroup("Optional Visual Alignment")]
        // Assign a dedicated, body-aligned visual pivot (not the collision body).
        [Export] public Node3D VisualPivot { get; set; }
        [Export] public float AlignSharpness { get; set; } = 8f;
        [Export] public float AirAlignSharpness { get; set; } = 1.5f;

        public bool HasWater { get; private set; }
        public bool IsAirborne { get; private set; } = true;
        public float SurfaceHeight { get; private set; } = float.NaN;
        public float TargetHeight { get; private set; } = float.NaN;
        public float SurfacePitch { get; private set; }
        public float SurfaceRoll { get; private set; }
        // +1 ascends, -1 descends, 0 brakes vertical motion in FreeSwimming.
        public float VerticalInput { get; set; }
        // Optional dynamic lift (e.g. future jetski planing); in meters.
        public float RideHeightOffset { get; set; }

        private CharacterBody3D _body;
        private bool _hasMoveComponent;
        private bool _standaloneActive;
        private CharacterBody3D.MotionModeEnum _originalMotionMode;
        private Vector3 _visualRestRotation;
        private bool _hasVisualRest;
        private float _visualPitch;
        private float _visualRoll;
        private MoveMode _lastMode = MoveMode.Disabled;

        public override void _Ready()
        {
            _body = GetParent() as CharacterBody3D;
            if (_body == null)
            {
                GD.PushError($"{Name}: parent must be CharacterBody3D.");
                SetPhysicsProcess(false);
                return;
            }

            _originalMotionMode = _body.MotionMode;
            foreach (Node child in _body.GetChildren())
                if (child is MoveComponent)
                    _hasMoveComponent = true;

            if (VisualPivot != null && VisualPivot != _body && IsInstanceValid(VisualPivot))
            {
                _visualRestRotation = VisualPivot.Rotation;
                _hasVisualRest = true;
            }

            // A sibling MoveComponent is the sole movement driver, regardless of node order.
            SetPhysicsProcess(!_hasMoveComponent);
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_body == null || _hasMoveComponent) return;
            if (!StandaloneWhenNoMoveComponent || !SupportsMode(StandaloneMode))
            {
                if (_standaloneActive)
                {
                    _body.MotionMode = _originalMotionMode;
                    _standaloneActive = false;
                }
                MarkInactive();
                UpdateVisualAlignment(MoveMode.Disabled, (float)delta);
                return;
            }

            float dt = (float)delta;
            if (dt <= 0f) return;
            _standaloneActive = true;
            _body.MotionMode = CharacterBody3D.MotionModeEnum.Floating;
            Vector3 velocity = _body.Velocity;
            RefreshSurface();
            velocity.Y = StepVertical(StandaloneMode, velocity.Y, StandaloneGravity, dt);
            _body.Velocity = velocity;
            _body.MoveAndSlide();
            UpdateVisualAlignment(StandaloneMode, dt);
        }

        public bool SupportsMode(MoveMode mode) => mode is MoveMode.Floating
            or MoveMode.Submerged or MoveMode.Sinking or MoveMode.FreeSwimming;

        // Sample once per movement tick, even during flight/ballistic modes when
        // the owning enemy needs wave clearance or water-entry detection.
        public void RefreshSurface()
        {
            ResolveWater();
            HasWater = _body != null && Water != null && IsInstanceValid(Water);
            if (!HasWater)
            {
                SurfaceHeight = float.NaN;
                SurfacePitch = SurfaceRoll = 0f;
                return;
            }
            SampleSurface();
        }

        // Call when another mode handler owns movement. Do not retain landing
        // state from a previous floating episode.
        public void MarkInactive()
        {
            _lastMode = MoveMode.Disabled;
            TargetHeight = float.NaN;
            IsAirborne = !HasWater || _body == null ||
                _body.GlobalPosition.Y > SurfaceHeight + Mathf.Max(0f, WaterContactRange);
        }

        /// <summary>
        /// Returns vertical velocity, without moving the body. RefreshSurface must
        /// be called first. Gravity is a positive acceleration.
        /// </summary>
        public float StepVertical(MoveMode mode, float verticalVelocity, float gravity, float dt)
        {
            if (_body == null || dt <= 0f || !SupportsMode(mode)) return verticalVelocity;
            gravity = Mathf.Max(0f, gravity);
            bool wasAirborne = IsAirborne;
            MoveMode previousMode = _lastMode;
            _lastMode = mode;
            TargetHeight = float.NaN;
            if (!HasWater)
            {
                IsAirborne = true;
                return verticalVelocity - gravity * dt;
            }
            float y = _body.GlobalPosition.Y;
            float contact = Mathf.Max(0f, WaterContactRange);
            IsAirborne = y > SurfaceHeight + contact;

            switch (mode)
            {
                case MoveMode.Floating:
                {
                    TargetHeight = SurfaceHeight + RideHeight + RideHeightOffset;
                    float error = TargetHeight - y;
                    IsAirborne = error < -contact;
                    float v = verticalVelocity - gravity * dt;
                    if (IsAirborne) return v;

                    if (wasAirborne && previousMode == MoveMode.Floating && v < 0f)
                        v *= Mathf.Clamp(LandingDamping, 0f, 1f);

                    float acceleration = error * SuspensionStrength - v * SuspensionDamping + gravity;
                    return v + Mathf.Clamp(acceleration, 0f, Mathf.Max(0f, MaxWaterAcceleration)) * dt;
                }
                case MoveMode.Submerged:
                {
                    float referenceTarget = DepthMode switch
                    {
                        DepthReference.LocalSurface => SurfaceHeight - Mathf.Max(0f, TargetDepth),
                        DepthReference.AbsoluteWorldHeight => TargetWorldHeight,
                        _ => Water.GlobalPosition.Y - Mathf.Max(0f, TargetDepth)
                    };
                    TargetHeight = Mathf.Min(referenceTarget, SurfaceHeight - Mathf.Max(0f, MinimumDepth));
                    if (IsAirborne) return verticalVelocity - gravity * dt;
                    // Net acceleration: neutral buoyancy plus active depth control.
                    // No snapping or resetting velocity during a mode transition.
                    float limit = Mathf.Max(0f, MaxDepthAcceleration);
                    float acceleration = (TargetHeight - y) * DepthStrength - verticalVelocity * DepthDamping;
                    return verticalVelocity + Mathf.Clamp(acceleration, -limit, limit) * dt;
                }
                case MoveMode.FreeSwimming:
                {
                    if (IsAirborne) return verticalVelocity - gravity * dt;
                    float target = Mathf.Clamp(VerticalInput, -1f, 1f) * Mathf.Max(0f, SwimVerticalSpeed);
                    return Mathf.MoveToward(verticalVelocity, target, Mathf.Max(0f, SwimVerticalAcceleration) * dt);
                }
                case MoveMode.Sinking:
                {
                    if (IsAirborne) return verticalVelocity - gravity * dt;
                    float g = gravity * Mathf.Max(0f, SinkingGravityScale);
                    float drag = Mathf.Max(0f, SinkingDrag);
                    // Exact integration of dv/dt = -g - drag*v.
                    if (drag < 0.0001f) return verticalVelocity - g * dt;
                    float terminal = -g / drag;
                    return terminal + (verticalVelocity - terminal) * Mathf.Exp(-drag * dt);
                }
                default:
                    return verticalVelocity;
            }
        }

        public void UpdateVisualAlignment(MoveMode mode, float dt)
        {
            if (!_hasVisualRest || VisualPivot == null || !IsInstanceValid(VisualPivot)) return;
            bool align = HasWater && !IsAirborne && mode == MoveMode.Floating && UseHullProbes;
            float sharpness = align ? AlignSharpness : AirAlignSharpness;
            float blend = 1f - Mathf.Exp(-Mathf.Max(0f, sharpness) * Mathf.Max(0f, dt));
            _visualPitch = Mathf.LerpAngle(_visualPitch, align ? SurfacePitch : 0f, blend);
            _visualRoll = Mathf.LerpAngle(_visualRoll, align ? SurfaceRoll : 0f, blend);
            VisualPivot.Rotation = _visualRestRotation + new Vector3(_visualPitch, 0f, _visualRoll);
        }

        private void ResolveWater()
        {
            if (Water != null && !IsInstanceValid(Water)) Water = null;
            if (Water == null)
                Water = GetTree().GetFirstNodeInGroup("water_surface") as global::WaterSurface;
        }

        private float SampleHeight(Vector3 p) => Water.HeightAt(p.X, p.Z);

        private void SampleSurface()
        {
            Vector3 p = _body.GlobalPosition;
            if (!UseHullProbes)
            {
                SurfaceHeight = SampleHeight(p);
                SurfacePitch = SurfaceRoll = 0f;
                return;
            }

            // Use heading only, as the jetski does; visual tilt cannot move the probes.
            float yaw = _body.GlobalRotation.Y;
            Vector3 forward = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            Vector3 right = forward.Cross(Vector3.Up);
            float bowOffset = Mathf.Max(0.01f, BowOffset);
            float sternOffset = Mathf.Max(0.01f, SternOffset);
            float beamOffset = Mathf.Max(0.01f, BeamOffset);
            float bow = SampleHeight(p + forward * bowOffset);
            float stern = SampleHeight(p - forward * sternOffset);
            float port = SampleHeight(p - right * beamOffset);
            float starboard = SampleHeight(p + right * beamOffset);

            // Cache these four samples for the suspension and visual orientation.
            SurfaceHeight = (bow + stern + port + starboard) * 0.25f;
            SurfacePitch = Mathf.Atan2(bow - stern, bowOffset + sternOffset);
            SurfaceRoll = Mathf.Atan2(starboard - port, beamOffset * 2f);
        }
    }
}
