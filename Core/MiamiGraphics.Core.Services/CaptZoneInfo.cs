namespace MiamiGraphics.Core.Services;

public sealed record CaptZoneInfo(string Id, string Model, string Kind, string Texture, string ModTxd, float[] Position, float LodDist, float[] BoundsMin, float[] BoundsMax, string ModColour, int ModAlpha, float ModGlow, float[] Vertices, int[] Indices);
