using Godot;

namespace Game.Enemy
{
    public partial class PufferAnimationController : Node
    {
        [Export] public AnimationPlayer AnimationPlayer;

        [ExportGroup("Animation Names")]
        [Export] public string DeathAnimation = "Fish_Armature|Death";
        [Export] public string AttackAnimation = "Fish_Armature|Attack";
        [Export] public string FlopAnimation = "Fish_Armature|Out_Of_Water";
        [Export] public string SwimFastAnimation = "Fish_Armature|Swimming_Fast";
        [Export] public string SwimShakeAnimation = "Fish_Armature|Swimming_Impulse";
        [Export] public string SwimAnimation = "Fish_Armature|Swimming_Normal";

        private string _currentAnimation = "";

        public override void _Ready()
        {
        }

        public void PlaySwim()
        {
            PlayAnimation(SwimAnimation, true);
        }
        public void PlayAttack() => PlayAnimation(AttackAnimation, true);
        public void PlaySwimFast() => PlayAnimation(SwimFastAnimation, false);
        public void PlayDeath() => PlayAnimation(DeathAnimation, false);

        private void PlayAnimation(string animationName, bool loop)
        {
            GD.Print($"PufferAnimationController: Trying to play '{animationName}'");

            if (AnimationPlayer == null)
            {
                GD.PrintErr("PufferAnimationController: AnimationPlayer is null.");
                return;
            }

            GD.Print($"PufferAnimationController: AnimationPlayer found: {AnimationPlayer.Name}");

            if (string.IsNullOrEmpty(animationName))
            {
                GD.PrintErr("PufferAnimationController: animationName is empty.");
                return;
            }

            if (!AnimationPlayer.HasAnimation(animationName))
            {
                GD.PrintErr($"PufferAnimationController: Missing animation: '{animationName}'");

                GD.Print("Available animations:");
                foreach (StringName name in AnimationPlayer.GetAnimationList())
                {
                    GD.Print($"- {name}");
                }

                return;
            }

            Animation animation = AnimationPlayer.GetAnimation(animationName);

            if (animation != null)
                animation.LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;

            if (_currentAnimation == animationName && AnimationPlayer.IsPlaying())
            {
                GD.Print($"PufferAnimationController: Already playing '{animationName}'");
                return;
            }

            _currentAnimation = animationName;
            AnimationPlayer.Play(animationName);

            GD.Print($"PufferAnimationController: Now playing '{animationName}'");
        }
    }
}