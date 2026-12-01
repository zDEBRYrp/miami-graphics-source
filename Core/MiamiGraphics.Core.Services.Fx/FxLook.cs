namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxLook
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Base { get; set; } = "thin";

	public string? Colour { get; set; }

	public double Thickness { get; set; } = 1.0;

	public double Brightness { get; set; } = 1.0;

	public FxSmoke Smoke { get; set; } = new FxSmoke();

	public double? Chance { get; set; }

	public FxOwnHidden? OwnHidden { get; set; }

	public double? Length { get; set; }

	public string[]? Gradient { get; set; }

	public double? Alpha { get; set; }

	public double? Flicker { get; set; }
}
