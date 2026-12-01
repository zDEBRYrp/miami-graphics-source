namespace MiamiGraphics.Bridge;

public sealed record VectorMapHostDto(string Path, string Loaded, int YddCount, long YddBytes, bool Readable, int VanillaYddCount = 0);
