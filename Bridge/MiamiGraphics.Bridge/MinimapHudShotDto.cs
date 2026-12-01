namespace MiamiGraphics.Bridge;

public sealed record MinimapHudShotDto(string Url, double X, double Y, double W, double H, int Hp, int Ar, string? Notes = null)
{
    public string Url { get; set; } = Url;
}
