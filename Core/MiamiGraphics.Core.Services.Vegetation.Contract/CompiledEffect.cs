namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed class CompiledEffect
{
	public VegLook Look { get; }

	public byte[] Strip { get; }

	public HslTarget[] Targets { get; }

	public CompiledEffect(VegLook look, byte[] strip, HslTarget[] targets)
	{
		Look = look;
		Strip = strip;
		Targets = targets;
	}
}
