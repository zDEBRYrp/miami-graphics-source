using System.Collections.Generic;

namespace MiamiGraphics.Core.GameCrash;

public sealed class CrashEvidence
{
	public string Source { get; set; } = "";

	public string File { get; set; } = "";

	public List<string> Lines { get; set; } = new List<string>();
}
