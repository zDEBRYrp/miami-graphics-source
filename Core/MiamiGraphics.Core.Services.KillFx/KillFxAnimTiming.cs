namespace MiamiGraphics.Core.Services.KillFx;

public sealed record KillFxAnimTiming(uint InMs, uint HoldMs, uint OutMs, uint LensOutMs)
{
	public static readonly KillFxAnimTiming Vanilla = new KillFxAnimTiming(0u, 150u, 450u, 300u);

	public const uint MaxMs = 10000u;
}
