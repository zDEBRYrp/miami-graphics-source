using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ImprovementSlot
{
	public string Container { get; set; } = "";

	public string Entry { get; set; } = "";

	public string Mode { get; set; } = "replace";

	public string? File { get; set; }

	public string? Dir { get; set; }

	public List<ImprovementSlotFile> Files { get; set; } = new List<ImprovementSlotFile>();
}
