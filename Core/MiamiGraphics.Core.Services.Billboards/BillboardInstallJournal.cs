using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardInstallJournal
{
	public List<string> OverlayFiles { get; set; } = new List<string>();

	public bool OverlayInDlc { get; set; }

	public List<string> TxdFiles { get; set; } = new List<string>();

	public List<BbDlcPatchRecord> DlcPatches { get; set; } = new List<BbDlcPatchRecord>();
}
