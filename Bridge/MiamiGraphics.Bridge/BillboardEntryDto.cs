namespace MiamiGraphics.Bridge;

public sealed record BillboardEntryDto(string Sheet, double[] Clip, double[][] Map, long? Arch, bool Split, int? Level);
