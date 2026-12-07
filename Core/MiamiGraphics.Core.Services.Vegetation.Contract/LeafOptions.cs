namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record LeafOptions
{
	public CompiledEffect? Compiled { get; set; }

	public double Species { get; set; } = 0.5;

	public double Foliage { get; set; } = 100.0;

	public bool Card { get; set; }

	public bool LeafOnly { get; set; }

	public int Level { get; set; }

	public int Salt { get; set; }

	public bool Opaque { get; set; }
}
