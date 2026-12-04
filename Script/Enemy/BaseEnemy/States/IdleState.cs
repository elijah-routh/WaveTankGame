namespace Game.Enemy
{
    public class IdleState : EnemyStateBase
    {
        public IdleState(
            EnemyControllerBase controller,
            EnemyBase enemy)
            : base(controller, enemy)
        {
        }

        public override void Enter()
        {
            Enemy.Movement.Stop();
            Controller.PlayIdleAnimation();
        }

        public override void PhysicsUpdate(double delta)
        {
            Enemy.Movement.Stop();
        }
    }
}
