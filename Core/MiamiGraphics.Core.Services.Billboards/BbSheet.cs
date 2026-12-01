namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbSheet(string Id, string Name, string File, string At, string Format, int Width, int Height, BbHd? Hd, string Colour, bool Big, bool Far);
