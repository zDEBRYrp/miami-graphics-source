namespace MiamiGraphics.Core.Services;

public sealed record BlipIconEdit(string Export, bool Hidden = false, string? FromExport = null, string? PngPath = null, double Scale = 1.0, double OffsetX = 0.0, double OffsetY = 0.0);
