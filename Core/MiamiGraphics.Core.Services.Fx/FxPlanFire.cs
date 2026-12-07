using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxPlanFire
{
	public int Targets { get; set; }

	public int Effects { get; set; }

	public List<string> Missing { get; set; } = new List<string>();
}
