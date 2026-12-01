namespace MiamiGraphics.Core.Services.Armor;

public sealed record UvLodReport(string Lod, int Geometries, int Vertices, float MinU, float MaxU, float MinV, float MaxV, int OutOfRange);
