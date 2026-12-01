namespace MiamiGraphics.Core.Services.Armor;

public sealed record AtlasPlan(AtlasKind Kind, int SourceWidth, int SourceHeight, int TexWidth, int TexHeight, int X, int Y, int Size)
{
	public float U0 => (float)X / (float)TexWidth;

	public float V0 => (float)Y / (float)TexHeight;

	public float U1 => (float)(X + Size) / (float)TexWidth;

	public float V1 => (float)(Y + Size) / (float)TexHeight;
}
