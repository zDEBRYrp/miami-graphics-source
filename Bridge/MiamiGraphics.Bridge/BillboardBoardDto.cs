using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BillboardBoardDto(string Id, string Zone, string District, int Index, int DistrictCount, double[] Position, double Facing, double[] Size, string Model, bool Glow, List<BillboardEntryDto> Faces, List<BillboardEntryDto> Far, int Group, string Linked, List<string> SplitMates, bool BigHd, int[] Recommended, BillboardSceneDto? Scene)
{
	public bool Rewrap { get; init; }

	public bool RewrapFront { get; init; }

	public string Kind { get; init; } = "board";
}
