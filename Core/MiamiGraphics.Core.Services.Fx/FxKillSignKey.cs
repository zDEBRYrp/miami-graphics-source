namespace MiamiGraphics.Core.Services.Fx;

public readonly record struct FxKillSignKey(double Sx, double Sy, double Rot, double Dx, double Dy, double Alpha)
{
	public double Scale => Sx;
}
