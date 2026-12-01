namespace MiamiGraphics.Bridge;

public sealed record SchedulePlaceDto(string Id, float X, float Y, float Z, float[] Rot, float Scale, uint Flags, string? Name = null);
