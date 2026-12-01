namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedIdleAnimResult
{
	public char Gender { get; init; }

	public string Dir { get; init; } = "";

	public string RelPath { get; init; } = "";

	public bool CacheHit { get; init; }

	public string Dict { get; init; } = "";

	public string Clip { get; init; } = "";

	public string Source { get; init; } = "";

	public float Duration { get; init; }

	public int Keys { get; init; }

	public int RotationChannels { get; init; }

	public int TranslationChannels { get; init; }
}
