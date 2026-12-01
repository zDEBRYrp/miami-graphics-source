namespace MiamiGraphics.Core.Services.WorldLook;

public sealed record WorldPart(string Name, float[] Positions, float[]? Normals, float[] Uvs, uint[] Indices, string? Sheet, string Alpha, bool Emissive);
