using Godot;

public partial class TabGameplay : VBoxContainer
{
    [Export] private HSlider mouseSensitivitySlider;
    [Export] private HSlider controllerSensitivitySlider;
    [Export] private CheckButton invertYButton;

    public override void _Ready()
    {
        ReloadFromSettings();

        mouseSensitivitySlider.ValueChanged += SetMouseSensitivity;
        controllerSensitivitySlider.ValueChanged += SetControllerSensitivity;
        invertYButton.Toggled += SetInvertY;
    }

    public void ReloadFromSettings()
    {
        mouseSensitivitySlider.Value =
            SettingsManager.MouseSensitivity;

        controllerSensitivitySlider.Value =
            SettingsManager.ControllerSensitivity;

        invertYButton.ButtonPressed =
            SettingsManager.InvertY;
    }

    private void SetMouseSensitivity(double value)
    {
        SettingsManager.Write(
            "gameplay", "mouse_sensitivity", value);
    }

    private void SetControllerSensitivity(double value)
    {
        SettingsManager.Write(
            "gameplay", "controller_sensitivity", value);
    }

    private void SetInvertY(bool enabled)
    {
        SettingsManager.Write(
            "gameplay", "invert_y", enabled);
    }
}