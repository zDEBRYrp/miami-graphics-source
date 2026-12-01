namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxHitsCustom
{
	public string Bottom { get; set; } = "#cc2626";

	public string Top { get; set; } = "#991414";

	public double Opacity { get; set; } = 0.4;

	public double Size { get; set; } = 1.0;

	public int RampUpMs { get; set; } = 75;

	public int HoldMs { get; set; } = 400;

	public int RampDownMs { get; set; } = 200;

	public string FirstPerson { get; set; } = "same";

	public string Shape { get; set; } = "game";

	public int Count { get; set; } = 4;

	public double Spread { get; set; } = 1.0;

	public string? Texture { get; set; }
}
