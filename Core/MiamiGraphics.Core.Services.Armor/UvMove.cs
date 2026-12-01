using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

internal sealed class UvMove
{
	public required PedUvSplit.Island Island { get; init; }

	public required Vector2 SrcMin { get; init; }

	public required Vector2 DstMin { get; init; }

	public required float Scale { get; init; }

	public Vector2 Apply(Vector2 rel)
	{
		return (rel - SrcMin) * Scale + DstMin;
	}

	public Vector2 Inverse(Vector2 dst)
	{
		return (dst - DstMin) / Scale + SrcMin;
	}
}
