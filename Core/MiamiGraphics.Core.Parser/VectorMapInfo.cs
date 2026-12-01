using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public class VectorMapInfo
{
	public bool IsFound { get; set; }

	public List<VectorMapHost> Hosts { get; set; } = new List<VectorMapHost>();

	public int YddCount { get; set; }

	public int CustomYddCount { get; set; }

	public string Fingerprint { get; set; } = "";

	public List<string> Companions { get; set; } = new List<string>();
}
