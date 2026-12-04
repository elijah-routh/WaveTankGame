using Godot;

namespace Game.Enemy
{
    public partial class PufferfishController : EnemyControllerBase
    {
        [ExportGroup("References")]
        [Export] public PufferfishAnimationController AnimationController { get; set; }

        public override void PlayIdleAnimation()
        {
            AnimationController?.PlayIdle();
        }

        public override void PlayDeathAnimation()
        {
            AnimationController?.PlayDeath();
        }
    }
}
