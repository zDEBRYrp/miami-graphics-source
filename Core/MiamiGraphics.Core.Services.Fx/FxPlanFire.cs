using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxPlanFire
{
	public int Targets { get; init; }

	public int Effects { get; init; }

	public List<string> Missing { get; init; } = new List<string>();
}
