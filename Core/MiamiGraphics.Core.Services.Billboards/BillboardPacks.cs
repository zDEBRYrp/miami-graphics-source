using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardPacks
{
	public byte[]? Overlay { get; set; }

	public byte[]? Txds { get; set; }

	public List<BbDlcPatchPack> DlcPatches { get; set; } = new List<BbDlcPatchPack>();

	public List<string> OverlayFiles { get; set; } = new List<string>();

	public List<string> TxdFiles { get; set; } = new List<string>();

	public bool Sealed { get; set; }
}
