namespace MiamiGraphics.Core.Services.Climbs;

public sealed class ClimbSlotLook
{
	public byte[]? Png { get; set; }

	public bool Hidden { get; set; }

	public int Scale { get; set; } = 100;

	public ClimbGlow Glow { get; set; }

	public double Emissive { get; set; } = 5.0;

	public ClimbBack Back { get; set; } = ClimbBack.Readable;
}
