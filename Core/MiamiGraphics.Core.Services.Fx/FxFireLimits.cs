namespace MiamiGraphics.Core.Services.Fx;

public static class FxFireLimits
{
	public static readonly (double Min, double Max) Scale = (Min: 0.5, Max: 2.5);

	public static readonly (double Min, double Max) Size = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) Count = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) Life = (Min: 0.5, Max: 3.0);

	public static readonly (double Min, double Max) Brightness = (Min: 0.25, Max: 4.0);

	public static readonly (double Min, double Max) SmokeSize = (Min: 1.0, Max: 3.0);

	public static readonly (double Min, double Max) SmokeCount = (Min: 1.0, Max: 3.0);

	public static readonly (double Min, double Max) SmokeLife = (Min: 1.0, Max: 3.0);

	public const int Targets = 16;

	public static (double Min, double Max) SizeOf(string layer)
	{
		if (!(layer == "smoke"))
		{
			return Size;
		}
		return SmokeSize;
	}

	public static (double Min, double Max) CountOf(string layer)
	{
		if (!(layer == "smoke"))
		{
			return Count;
		}
		return SmokeCount;
	}

	public static (double Min, double Max) LifeOf(string layer)
	{
		if (!(layer == "smoke"))
		{
			return Life;
		}
		return SmokeLife;
	}
}
