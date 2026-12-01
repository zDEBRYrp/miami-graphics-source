using System.Collections.Generic;

namespace MiamiGraphics.Core.InstallEngine;

public sealed record LayerConflict(string ModId, IReadOnlyList<string> Shared, IReadOnlyList<string> Keeps)
{
	public bool ReplacedWhole => Keeps.Count == 0;
}
