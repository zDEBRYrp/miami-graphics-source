namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record LeafOptions
{
	public CompiledEffect? Compiled { get; init; }

	public double Species { get; init; } = 0.5;

	public double Foliage { get; init; } = 100.0;

	public bool Card { get; init; }

	public bool LeafOnly { get; init; }

	public int Level { get; init; }

	public int Salt { get; init; }

	public bool Opaque { get; init; }
}
