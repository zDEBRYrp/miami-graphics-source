using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxPlanClones
{
	public int Used { get; init; }

	public int Limit { get; init; }

	public Dictionary<string, int> ByOwner { get; init; } = new Dictionary<string, int>();
}
