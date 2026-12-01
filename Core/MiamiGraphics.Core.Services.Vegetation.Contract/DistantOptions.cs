namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record DistantOptions
{
	public bool Greens { get; init; }

	public bool Sand { get; init; } = true;

	public double Albedo { get; init; } = 0.2;

	public double? Gain { get; init; }
}
