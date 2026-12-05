using Godot;

public partial class TabDevTool : VBoxContainer
{
    [Export] private CheckButton showFpsButton;
    [Export] private CheckButton showFrameTimeButton;
    [Export] private Button printDebugButton;

    public override void _Ready()
    {
        showFpsButton.ButtonPressed =
            SettingsManager.ShowFps;

        showFrameTimeButton.ButtonPressed =
            SettingsManager.ShowFrameTime;

        showFpsButton.Toggled += SetShowFps;
        showFrameTimeButton.Toggled += SetShowFrameTime;
        printDebugButton.Pressed += PrintDebugInfo;
    }

    private void SetShowFps(bool enabled)
    {
        SettingsManager.ShowFps = enabled;
    }

    private void SetShowFrameTime(bool enabled)
    {
        SettingsManager.ShowFrameTime = enabled;
    }

    private void PrintDebugInfo()
    {
        GD.Print("========== DEBUG INFO ==========");
        GD.Print($"FPS: {Engine.GetFramesPerSecond()}");
        GD.Print($"FPS Limit: {Engine.MaxFps}");
        GD.Print($"Node Count: {GetTree().GetNodeCount()}");
        GD.Print($"Time Scale: {Engine.TimeScale}");
        GD.Print($"Window Size: {DisplayServer.WindowGetSize()}");
        GD.Print($"Game Paused: {GetTree().Paused}");
        GD.Print("================================");
    }
}