namespace Game.Enemy
{
    public class DeadState : EnemyStateBase
    {
        private float _deathTimer;
        private const float DeathDuration = 2f;

        public DeadState(
            EnemyControllerBase controller,
            EnemyBase enemy)
            : base(controller, enemy)
        {
        }

        public override void Enter()
        {
            Enemy.Movement.Stop();
            Controller.PlayDeathAnimation();
        }

        public override void Update(double delta)
        {
            _deathTimer += (float)delta;

            if (_deathTimer >= DeathDuration)
                Enemy.QueueFree();
        }

        public override void PhysicsUpdate(double delta)
        {
            Enemy.Movement.Stop();
        }
    }
}
