using Godot;

public partial class AmmoBar : HBoxContainer
{
    [Export] public Texture2D AmmoIcon;
    [Export] public Vector2 IconSize = new(20, 20);

    [Export] public Color FilledColor = Colors.White;
    [Export] public Color EmptyColor = new(1, 1, 1, 0.2f);

    public void UpdateAmmo(int ammo, int maxAmmo)
    {
        while (GetChildCount() < maxAmmo)
        {
            var icon = new TextureRect
            {
                Texture = AmmoIcon,
                CustomMinimumSize = IconSize,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore
            };

            AddChild(icon);
        }

        while (GetChildCount() > maxAmmo)
        {
            Node child = GetChild(GetChildCount() - 1);
            RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < GetChildCount(); i++)
        {
            GetChild<TextureRect>(i).Modulate =
                i < ammo ? FilledColor : EmptyColor;
        }
    }
}