using Godot;

public partial class SettingsManager : Node
{
    private const string SavePath = "user://settings.cfg";
    private static ConfigFile config = new();

    // Gameplay
    public static float MouseSensitivity =>
        Read("gameplay", "mouse_sensitivity", 1.0f).AsSingle();

    public static float ControllerSensitivity =>
        Read("gameplay", "controller_sensitivity", 1.0f).AsSingle();

    public static bool InvertY =>
        Read("gameplay", "invert_y", false).AsBool();

    // Audio Settings

    public static float MasterVolume =>
        Read("audio", SoundManager.MasterBus, 0.5f).AsSingle();

    public static float MusicVolume =>
        Read("audio", SoundManager.MusicBus, 0.5f).AsSingle();

    public static float SfxVolume =>
        Read("audio", SoundManager.SfxBus, 0.5f).AsSingle();

    // Developer tools
    public static bool ShowFps { get; set; }
    public static bool ShowFrameTime { get; set; }

    private Label debugLabel;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        Error result = config.Load(SavePath);

        if (result == Error.FileNotFound)
            SeedDefaults();
        else if (result != Error.Ok)
            GD.PushWarning($"Failed to load settings: {result}");

        ApplySettings();
        CreateDebugOverlay();
    }

    public static Variant Read(
        string section, string key, Variant defaultValue)
    {
        return config.GetValue(section, key, defaultValue);
    }

    public static void Write(
        string section, string key, Variant value)
    {
        config.SetValue(section, key, value);

        Error result = config.Save(SavePath);

        if (result != Error.Ok)
            GD.PushWarning($"Failed to save settings: {result}");
    }

    public static void ApplySettings()
    {
        ApplyVolume(SoundManager.MasterBus);
        ApplyVolume(SoundManager.MusicBus);
        ApplyVolume(SoundManager.SfxBus);

        ApplyFullscreen();
    }

    public static void ApplyVolume(string busName)
    {
        if (SoundManager.Instance == null)
        {
            GD.PushWarning("SoundManager has not initialized.");
            return;
        }

        float volume = Mathf.Clamp(
            Read("audio", busName, 0.5f).AsSingle(),
            0.0f, 1.0f
        );

        SoundManager.Instance.SetVolume(busName, volume);
    }

    private static void SeedDefaults()
    {
        Write("gameplay", "mouse_sensitivity", 1.0f);
        Write("gameplay", "controller_sensitivity", 1.0f);
        Write("gameplay", "invert_y", false);
        Write("audio", SoundManager.MasterBus, 0.5f);
        Write("audio", SoundManager.MusicBus, 0.5f);
        Write("audio", SoundManager.SfxBus, 0.5f);
        Write("video", "fullscreen", false);
    }

    public static void ApplyFullscreen()
    {
        bool fullscreen =
            Read("video", "fullscreen", false).AsBool();

        DisplayServer.WindowSetMode(fullscreen
            ? DisplayServer.WindowMode.Fullscreen
            : DisplayServer.WindowMode.Windowed);
    }

    private void CreateDebugOverlay()
    {
        CanvasLayer debugLayer = new()
        {
            Layer = 100
        };

        AddChild(debugLayer);

        debugLabel = new Label
        {
            Position = new Vector2(12, 12),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };

        debugLayer.AddChild(debugLabel);
    }

    public override void _Process(double delta)
    {
        debugLabel.Visible = OS.IsDebugBuild()
            && (ShowFps || ShowFrameTime);

        if (!debugLabel.Visible)
            return;

        double fps = Engine.GetFramesPerSecond();
        double frameTime = fps > 0 ? 1000.0 / fps : 0;

        string text = "";

        if (ShowFps)
            text += $"FPS: {fps:F0}\n";

        if (ShowFrameTime)
            text += $"Frame Time: {frameTime:F2} ms";

        debugLabel.Text = text;
    }
}