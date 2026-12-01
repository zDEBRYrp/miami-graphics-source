using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed class ReturnApplyResult
{
	public bool Ok { get; init; }

	public bool NeedConfirm { get; init; }

	public List<ReturnConflict> Conflicts { get; init; } = new List<ReturnConflict>();

	public int Restored { get; init; }

	public int Removed { get; init; }
}
