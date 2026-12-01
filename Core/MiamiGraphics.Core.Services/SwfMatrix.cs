namespace MiamiGraphics.Core.Services;

public readonly record struct SwfMatrix(double A, double B, double C, double D, double Tx, double Ty)
{
	public static readonly SwfMatrix Identity = new SwfMatrix(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);
}
