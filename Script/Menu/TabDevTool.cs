using Godot;

public partial class TabDevTool : VBoxContainer
{
    [ExportGroup("Performance")]
    [Export] private CheckButton showFpsButton;
    [Export] private CheckButton showFrameTimeButton;
    [Export] private Button printDebugButton;

    [ExportGroup("Water")]
    [Export] private OptionButton wavePresetOption;
    [Export] private WavePreset[] wavePresets = new WavePreset[0];

    public override void _Ready()
    {
        showFpsButton.ButtonPressed =
            SettingsManager.ShowFps;

        showFrameTimeButton.ButtonPressed =
            SettingsManager.ShowFrameTime;

        showFpsButton.Toggled += SetShowFps;
        showFrameTimeButton.Toggled += SetShowFrameTime;
        printDebugButton.Pressed += PrintDebugInfo;

        SetupWavePresets();

        wavePresetOption.ItemSelected += SetWavePreset;

        VisibilityChanged += RefreshWavePreset;
        RefreshWavePreset();
    }

    // Performance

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
        GD.Print($"Node Count: {GetTree().GetNodeCount()}");
        GD.Print($"Time Scale: {Engine.TimeScale}");
        GD.Print($"Window Size: {DisplayServer.WindowGetSize()}");
        GD.Print($"Game Paused: {GetTree().Paused}");
        GD.Print("================================");
    }

    // Water

    private WaterSurface GetWaterSurface()
    {
        return GetTree()
            .GetFirstNodeInGroup("water_surface") as WaterSurface;
    }

    private void SetupWavePresets()
    {
        wavePresetOption.Clear();

        wavePresetOption.AddItem("Scene Default", 0);
        wavePresetOption.SetItemDisabled(0, true);

        for (int i = 0; i < wavePresets.Length; i++)
        {
            WavePreset preset = wavePresets[i];

            if (preset == null)
                continue;

            wavePresetOption.AddItem(preset.Title, i + 1);
        }

        wavePresetOption.Select(0);
        wavePresetOption.AllowReselect = true;
    }

    private void RefreshWavePreset()
    {
        if (!IsVisibleInTree())
            return;

        WaterSurface water = GetWaterSurface();

        wavePresetOption.Disabled =
            water == null || wavePresetOption.ItemCount <= 1;

        wavePresetOption.Select(0);

        if (water == null)
            return;

        for (int i = 1; i < wavePresetOption.ItemCount; i++)
        {
            int presetIndex = wavePresetOption.GetItemId(i) - 1;

            if (wavePresets[presetIndex] == water.CurrentPreset)
            {
                wavePresetOption.Select(i);
                break;
            }
        }
    }

    private void SetWavePreset(long index)
    {
        int presetIndex =
            wavePresetOption.GetItemId((int)index) - 1;

        if (presetIndex < 0 || presetIndex >= wavePresets.Length)
            return;

        WavePreset preset = wavePresets[presetIndex];

        if (preset == null)
            return;

        WaterSurface water = GetWaterSurface();

        if (water == null)
        {
            GD.PushWarning("No WaterSurface found.");
            RefreshWavePreset();
            return;
        }

        water.ApplyPreset(preset);

        GD.Print($"Applied wave preset: {preset.Title}");
    }
}