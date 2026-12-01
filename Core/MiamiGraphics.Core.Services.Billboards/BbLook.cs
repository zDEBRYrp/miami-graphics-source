using System.Text.Json;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbLook(string Mode, BbImage Image, string Fit, string Background, string Colour, string Colour2, string Direction, int Brightness, int Glow, JsonElement? Studio);
