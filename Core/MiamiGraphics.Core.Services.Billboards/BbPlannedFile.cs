using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BbPlannedFile
{
	public string Name { get; init; } = "";

	public string SourceFile { get; init; } = "";

	public string At { get; init; } = "";

	public uint? CopyArch { get; init; }

	public List<BbPlannedSheet> Sheets { get; } = new List<BbPlannedSheet>();

	public List<BbPlanQuad> Quads { get; } = new List<BbPlanQuad>();

	public Dictionary<int, float> Glow { get; } = new Dictionary<int, float>();

	public List<BbFrameTexture> Derust { get; } = new List<BbFrameTexture>();

	public List<string> Boards { get; } = new List<string>();

	public BillboardRoute Route { get; set; }

	public string? Dlc { get; set; }

	public string? ContainerRel { get; set; }

	public string? InnerPath { get; set; }

	public override string ToString()
	{
		return $"{Name} ({Route}) листов {Sheets.Count}, свечение {Glow.Count}, рам {Derust.Count}";
	}
}
