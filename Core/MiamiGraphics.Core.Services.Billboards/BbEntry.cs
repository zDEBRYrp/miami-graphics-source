namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbEntry(string Sheet, double[] Clip, double[][] Map, uint? Arch, string? Split, int? Level)
{
	public bool Shared { get; init; }
}
