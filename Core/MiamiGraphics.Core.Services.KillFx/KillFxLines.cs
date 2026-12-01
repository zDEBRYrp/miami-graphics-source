using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.KillFx;

public sealed class KillFxLines
{
	public List<KillFxLine> Flash { get; set; } = new List<KillFxLine>();

	public List<KillFxLine> Lens { get; set; } = new List<KillFxLine>();

	public double Intensity { get; set; } = 1.0;
}
