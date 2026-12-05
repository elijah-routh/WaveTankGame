using Godot;

namespace Game.Components
{
    /// <summary> 
    /// Air locomotion. MoveComponent owns velocity, gravity delegation and movement.
    /// No independent physics processing and no dependency on WaterPhysicsComponent.
    /// </summary>
    public partial class FlightComponent : Node
    {
        [ExportGroup("Hovering")]
        [Export] public float HoverWorldHeight { get; set; } = 4f;
        [Export] public float HoverStrength { get; set; } = 6f;
        [Export] public float HoverDamping { get; set; } = 5f;
        [Export] public float MaxHoverAcceleration { get; set; } = 30f;

        [ExportGroup("Optional Surface Clearance")]
        [Export] public bool UseSurfaceClearance { get; set; } = false;
        [Export] public float HoverMinimumClearance { get; set; } = 1f;

        public float TargetHeight { get; private set; } = float.NaN;
        private CharacterBody3D _body;

        public override void _Ready()
        {
            _body = GetParent() as CharacterBody3D;
            if (_body == null)
                GD.PushError($"{Name}: parent must be CharacterBody3D.");
        }

        // Do not claim modes that have no implementation yet.
        public bool SupportsMode(MoveMode mode) => mode == MoveMode.Hovering;

        public void MarkInactive() => TargetHeight = float.NaN;

        // Optional floor height is supplied by the movement coordinator. It may
        // be water today, or another surface in a future caller.
        public float StepVertical(MoveMode mode, float velocity, float gravity, float dt,
            float? surfaceHeight = null)
        {
            if (_body == null || dt <= 0f || !SupportsMode(mode)) return velocity;

            TargetHeight = HoverWorldHeight;
            if (UseSurfaceClearance && surfaceHeight.HasValue)
                TargetHeight = Mathf.Max(TargetHeight,
                    surfaceHeight.Value + Mathf.Max(0f, HoverMinimumClearance));

            // Net acceleration: lift balances gravity at equilibrium, so do not
            // apply gravity again. Keep incoming momentum and damp it gradually.
            float acceleration = (TargetHeight - _body.GlobalPosition.Y) * HoverStrength
                - velocity * HoverDamping;
            float limit = Mathf.Max(0f, MaxHoverAcceleration);
            return velocity + Mathf.Clamp(acceleration, -limit, limit) * dt;
        }
    }
}
