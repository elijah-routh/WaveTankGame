using Godot;

public partial class BoostBar : ProgressBar
{
    public override void _Ready()
    {
        MinValue = 0;
        MaxValue = 1;
        Step = 0;
        Value = 1;
        ShowPercentage = false;
    }

    public void SetCharge(float readyAmount)
    {
        Value = Mathf.Clamp(readyAmount, 0f, 1f);
    }
}
