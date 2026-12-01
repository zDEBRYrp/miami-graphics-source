namespace MiamiGraphics.Bridge;

public sealed record GasSignAreaDto(string Id, string Sheet, string Texture, string Label, double[] Uv, double Aspect, string Bg, string Fg, bool Far, int Stations);
