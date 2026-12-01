using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxSlot
{
	public string Name { get; init; } = "";

	public FxLook Look { get; init; } = new FxLook();

	public string Donor => FxControls.DonorEffect(Look.Base);

	public List<string> Overrides { get; init; } = new List<string>();
}
