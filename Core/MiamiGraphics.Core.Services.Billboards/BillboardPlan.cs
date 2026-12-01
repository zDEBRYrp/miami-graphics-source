using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardPlan
{
	public List<BbPlannedFile> Files { get; } = new List<BbPlannedFile>();

	public Dictionary<uint, BbCopy> Copies { get; } = new Dictionary<uint, BbCopy>();

	public Dictionary<string, List<(uint Arch, uint OldTxd, uint NewTxd)>> Types { get; } = new Dictionary<string, List<(uint, uint, uint)>>(StringComparer.OrdinalIgnoreCase);

	public int Boards { get; set; }

	public int GlowShaders { get; set; }
}
