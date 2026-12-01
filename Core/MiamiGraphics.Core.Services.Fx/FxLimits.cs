namespace MiamiGraphics.Core.Services.Fx;

public static class FxLimits
{
	public const int Looks = 16;

	public const int Name = 60;

	public const int LookName = 32;

	public static readonly (double Min, double Max) Thickness = (Min: 0.25, Max: 4.0);

	public static readonly (double Min, double Max) Brightness = (Min: 0.25, Max: 10.0);

	public static readonly (double Min, double Max) Chance = (Min: 0.05, Max: 1.0);

	public static readonly (double Min, double Max) OwnFrom = (Min: 1.5, Max: 15.0);

	public static readonly (double Min, double Max) Length = (Min: 0.25, Max: 4.0);

	public static readonly (double Min, double Max) Alpha = (Min: 0.1, Max: 1.0);

	public static readonly (double Min, double Max) Flicker = (Min: 0.05, Max: 0.9);

	public static readonly (double Min, double Max) HitsOpacity = (Min: 0.0, Max: 1.0);

	public static readonly (double Min, double Max) HitsSize = (Min: 0.5, Max: 2.0);

	public static readonly (double Min, double Max) RampUp = (Min: 0.0, Max: 1000.0);

	public static readonly (double Min, double Max) Hold = (Min: 50.0, Max: 3000.0);

	public static readonly (double Min, double Max) RampDown = (Min: 50.0, Max: 3000.0);

	public static readonly (double Min, double Max) KillDuration = (Min: 150.0, Max: 3000.0);

	public static readonly (double Min, double Max) KillDurationOpen = (Min: 60.0, Max: 5000.0);

	public static readonly (double Min, double Max) SignSize = (Min: 48.0, Max: 400.0);

	public static readonly (double Min, double Max) SignDuration = (Min: 300.0, Max: 3000.0);

	public static readonly (double Min, double Max) SignOpacity = (Min: 0.1, Max: 1.0);

	public static readonly (double Min, double Max) SignGifSpeed = (Min: 25.0, Max: 400.0);

	public static readonly (double Min, double Max) SignStreakWindow = (Min: 1000.0, Max: 10000.0);

	public static readonly (double Min, double Max) SignStreakBoost = (Min: 0.1, Max: 1.0);

	public static readonly (double Min, double Max) SignSpin = (Min: -720.0, Max: 720.0);

	public static readonly (double Min, double Max) SignAmp = (Min: 0.0, Max: 1.0);

	public static readonly (double Min, double Max) SignTempo = (Min: 0.25, Max: 4.0);

	public static readonly (double Min, double Max) SignX = (Min: -960.0, Max: 960.0);

	public static readonly (double Min, double Max) SignY = (Min: -540.0, Max: 540.0);

	public static readonly (double Min, double Max) HitSize = (Min: 0.25, Max: 4.0);

	public static readonly (double Min, double Max) HitCount = (Min: 0.25, Max: 4.0);

	public static readonly (double Min, double Max) HitLife = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) HitSpread = (Min: 0.0, Max: 3.0);

	public static readonly (double Min, double Max) HitLift = (Min: -0.3, Max: 0.3);

	public static readonly (double Min, double Max) HitOpacity = (Min: 0.1, Max: 1.0);

	public static readonly (double Min, double Max) HitReach = (Min: 50.0, Max: 600.0);

	public static readonly (double Min, double Max) HitsSpread = (Min: 0.5, Max: 2.0);

	public static readonly (double Min, double Max) HitsMarks = (Min: 1.0, Max: 8.0);

	public const int KillBlock = 65536;
}
