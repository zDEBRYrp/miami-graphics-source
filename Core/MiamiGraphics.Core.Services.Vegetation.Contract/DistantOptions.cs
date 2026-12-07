namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record DistantOptions
{
	public bool Greens { get; set; }

	public bool Sand { get; set; } = true;

	public double Albedo { get; set; } = 0.2;

	public double? Gain { get; set; }
}
