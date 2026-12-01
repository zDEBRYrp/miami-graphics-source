namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxSignMotion
{
	public static readonly string[] Ins = new string[7] { "none", "fade", "pop", "zoom", "slide", "drop", "spin" };

	public static readonly string[] Outs = new string[6] { "none", "fade", "shrink", "zoom", "rise", "drop" };

	public static readonly string[] Loops = new string[8] { "none", "pulse", "spin", "swing", "bob", "shake", "coin", "wobble" };

	public string In { get; set; } = "pop";

	public string Out { get; set; } = "fade";

	public string Loop { get; set; } = "none";

	public double Spin { get; set; } = 360.0;

	public double Amp { get; set; } = 0.5;

	public double Tempo { get; set; } = 1.5;
}
