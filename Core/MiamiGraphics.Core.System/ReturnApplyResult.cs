using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed class ReturnApplyResult
{
	public bool Ok { get; set; }

	public bool NeedConfirm { get; set; }

	public List<ReturnConflict> Conflicts { get; set; } = new List<ReturnConflict>();

	public int Restored { get; set; }

	public int Removed { get; set; }
}
