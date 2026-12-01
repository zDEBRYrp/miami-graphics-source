namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxKillSignPart
{
	public string Image { get; set; } = "";

	public string Place { get; set; } = "bottom";

	public int Size { get; set; } = 160;

	public int DurationMs { get; set; } = 1500;

	public string Anim { get; set; } = "pop";

	public FxSignMotion? Motion { get; set; }

	public bool GameCross { get; set; }

	public int GifSpeed { get; set; } = 100;

	public bool Loop { get; set; } = true;

	public FxSignStreak? Streak { get; set; }

	public double Opacity { get; set; } = 1.0;

	public int? X { get; set; }

	public int? Y { get; set; }
}
