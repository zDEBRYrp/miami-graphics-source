namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzleLimits
{
	public const int Looks = 6;

	public const int LookName = 32;

	public const int Clones = 48;

	public const int NameMax = 60;

	public static readonly (double Min, double Max) Count = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) Speed = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) Size = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) Intensity = (Min: 0.25, Max: 4.0);

	public static readonly (double Min, double Max) Range = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) Inc = (Min: 0.25, Max: 3.0);
}
