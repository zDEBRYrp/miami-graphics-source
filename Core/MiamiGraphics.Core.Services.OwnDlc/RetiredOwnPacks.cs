using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.Services.Vegetation.Dlc;

namespace MiamiGraphics.Core.Services.OwnDlc;

public static class RetiredOwnPacks
{
	public static IReadOnlyList<OwnDlcPack> All { get; } = new OwnDlcPack[4]
	{
		OwnDlcWriter.Mapping,
		OwnDlcWriter.Billboards,
		OwnDlcWriter.Majestic,
		OwnDlcWriter.MajesticLate
	};

	public static List<OwnDlcPack> Present(string gtaRoot, string? dlcListText)
	{
		return All.Where((OwnDlcPack p) => File.Exists(p.DlcRpfPath(gtaRoot)) || (dlcListText != null && DlcListEditor.Has(dlcListText, p.DlcListItem))).ToList();
	}
}
