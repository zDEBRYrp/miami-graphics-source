using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxSlotReport
{
	public bool Unchanged { get; set; }

	public bool FromCache { get; set; }

	public int Stripped { get; set; }

	public int Slots { get; set; }

	public bool DonorFromBase { get; set; }

	public bool BaseTracerStubbed { get; set; }

	public int ForeignEntries { get; set; }

	public List<string> Notes { get; } = new List<string>();

	public string ResultSha { get; set; } = "";
}
