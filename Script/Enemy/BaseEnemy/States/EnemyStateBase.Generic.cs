namespace Game.Enemy
{
    // Add alongside the existing non-generic EnemyStateBase, not in its place.
    // These are ordinary C# state objects, not Godot nodes.
    public abstract class EnemyStateBase<TController> : EnemyStateBase
        where TController : EnemyControllerBase
    {
        protected TController Brain { get; }

        protected EnemyStateBase(TController controller, EnemyBase enemy)
            : base(controller, enemy)
        {
            Brain = controller;
        }

        // Default no-ops allow states to implement only the lifecycle hooks they need.
        // Timers and all other per-entry data are owned and reset by concrete states.
        public override void Enter() { }
        public override void Exit() { }
        public override void Update(double delta) { }
        public override void PhysicsUpdate(double delta) { }
    }
}
