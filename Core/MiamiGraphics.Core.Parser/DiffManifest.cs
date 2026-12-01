using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public class DiffManifest
{
	public string ReduxName { get; set; }

	public DateTime ParsedAt { get; set; }

	public long TotalPatchSize { get; set; }

	public List<PatchAction> Actions { get; set; } = new List<PatchAction>();
}
