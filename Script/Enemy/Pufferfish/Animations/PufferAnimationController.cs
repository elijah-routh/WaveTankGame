using Godot;

namespace Game.Enemy
{
    public partial class PufferAnimationController : Node
    {
        [Export] public AnimationPlayer AnimationPlayer;

        [ExportGroup("Animation Names")]
        [Export] public string DeathAnimation = "CharacterArmature|Death";
        [Export] public string DanceAnimation = "CharacterArmature|Dance";
        [Export] public string IdleAnimation = "CharacterArmature|Idle";
        [Export] public string JumpAnimation = "CharacterArmature|Jump";
        [Export] public string NoAnimation = "CharacterArmature|No";
        [Export] public string WalkAnimation = "CharacterArmature|Walk";
        [Export] public string YesAnimation = "CharacterArmature|Yes";

        private string _currentAnimation = "";

        public override void _Ready()
        {
            // #region agent log
            try
            {
                string line = "{\"sessionId\":\"ed3af8\",\"runId\":\"post-fix\",\"hypothesisId\":\"A\",\"location\":\"PufferAnimationController.cs:_Ready\",\"message\":\"class instantiated\",\"data\":{\"className\":\"PufferAnimationController\",\"script\":\"PufferAnimationController.cs\"},\"timestamp\":" + System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + "}\n";
                System.IO.File.AppendAllText(ProjectSettings.GlobalizePath("res://debug-ed3af8.log"), line);
            }
            catch
            {
            }
            // #endregion
        }

        public void PlayIdle()
        {
            PlayAnimation(IdleAnimation, true);
        }
        public void PlayWalk() => PlayAnimation(WalkAnimation, true);
        public void PlayJump() => PlayAnimation(JumpAnimation, false);
        public void PlayDance() => PlayAnimation(DanceAnimation, true);
        public void PlayHit() => PlayAnimation(YesAnimation, false);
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