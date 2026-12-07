using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxSlot
{
	public string Name { get; set; } = "";

	public FxLook Look { get; set; } = new FxLook();

	public string Donor => FxControls.DonorEffect(Look.Base);

	public List<string> Overrides { get; set; } = new List<string>();
}
