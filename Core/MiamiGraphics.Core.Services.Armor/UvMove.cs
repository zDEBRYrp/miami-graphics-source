using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

internal sealed class UvMove
{
	public required PedUvSplit.Island Island { get; set; }

	public required Vector2 SrcMin { get; set; }

	public required Vector2 DstMin { get; set; }

	public required float Scale { get; set; }

	public Vector2 Apply(Vector2 rel)
	{
		return (rel - SrcMin) * Scale + DstMin;
	}

	public Vector2 Inverse(Vector2 dst)
	{
		return (dst - DstMin) / Scale + SrcMin;
	}
}
