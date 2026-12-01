namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbImage(string Asset, string Name, int Width, int Height)
{
	public static readonly BbImage Empty = new BbImage("", "", 0, 0);
}
