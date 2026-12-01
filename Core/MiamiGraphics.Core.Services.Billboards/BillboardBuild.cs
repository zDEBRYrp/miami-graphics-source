using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardBuild
{
	public List<BbBuiltFile> Files { get; } = new List<BbBuiltFile>();

	public BillboardReport Report { get; } = new BillboardReport();
}
