namespace MiamiGraphics.Core.Parser;

public class VectorMapHost
{
	public string Path { get; set; } = "";

	public string Loaded { get; set; } = "";

	public int YddCount { get; set; }

	public long YddBytes { get; set; }

	public int VanillaYddCount { get; set; }

	public bool Readable { get; set; } = true;
}
