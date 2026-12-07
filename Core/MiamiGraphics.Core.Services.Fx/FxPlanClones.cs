using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxPlanClones
{
	public int Used { get; set; }

	public int Limit { get; set; }

	public Dictionary<string, int> ByOwner { get; set; } = new Dictionary<string, int>();
}
