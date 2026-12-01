namespace MiamiGraphics.Core.Services.Vegetation.Index;

public sealed record VegetationIndexInfo(int Files, int Missing, int Patched, string Fingerprint, double Seconds);
