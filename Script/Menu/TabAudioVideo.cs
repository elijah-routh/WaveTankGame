using Godot;

public partial class TabAudioVideo : VBoxContainer
{
    [ExportGroup("Audio")]
    [Export] private HSlider masterVolumeSlider;
    [Export] private HSlider musicVolumeSlider;
    [Export] private HSlider sfxVolumeSlider;

    [ExportGroup("Video")]
    [Export] private CheckButton fullscreenButton;

    public override void _Ready()
    {
        ReloadFromSettings();

        masterVolumeSlider.ValueChanged +=
            value => SetVolume(SoundManager.MasterBus, value);

        musicVolumeSlider.ValueChanged +=
            value => SetVolume(SoundManager.MusicBus, value);

        sfxVolumeSlider.ValueChanged +=
            value => SetVolume(SoundManager.SfxBus, value);

        fullscreenButton.Toggled += SetFullscreen;
    }

    public void ReloadFromSettings()
    {
        masterVolumeSlider.Value =
            SettingsManager.MasterVolume;

        musicVolumeSlider.Value =
            SettingsManager.MusicVolume;

        sfxVolumeSlider.Value =
            SettingsManager.SfxVolume;

        fullscreenButton.ButtonPressed =
            SettingsManager.Read("video", "fullscreen", false).AsBool();
    }

    private void SetVolume(string busName, double value)
    {
        SettingsManager.Write("audio", busName, value);
        SettingsManager.ApplyVolume(busName);
    }

    private void SetFullscreen(bool enabled)
    {
        SettingsManager.Write("video", "fullscreen", enabled);
        SettingsManager.ApplyFullscreen();
    }
}