using Godot;

public partial class MenuSettings : Control
{
    [Signal]
    public delegate void BackRequestedEventHandler();

    [Export] private Button backButton;

    public override void _Ready()
    {
        backButton.Pressed += () =>
        {
            EmitSignal(SignalName.BackRequested);
        };
    }

    public void Open()
    {
        ReloadTabs();
        Show();
        backButton.GrabFocus();
    }

    private void ReloadTabs()
    {
        TabContainer tabs = GetNode<TabContainer>(
            "PanelContainer/VBoxContainer/TabContainer");

        foreach (Node child in tabs.GetChildren())
        {
            if (child is TabAudioVideo audioVideo)
                audioVideo.ReloadFromSettings();
            else if (child is TabGameplay gameplay)
                gameplay.ReloadFromSettings();
        }
    }
}