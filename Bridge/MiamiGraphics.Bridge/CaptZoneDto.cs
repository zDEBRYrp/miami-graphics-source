namespace MiamiGraphics.Bridge;

public sealed record CaptZoneDto(string Id, string Kind, float[] Position, float[] BoundsMin, float[] BoundsMax, string ModColour, int ModAlpha, float ModGlow, bool InVariant, float[] Vertices, int[] Indices);
