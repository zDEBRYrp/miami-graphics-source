namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedIdleAnimResult
{
	public char Gender { get; set; }

	public string Dir { get; set; } = "";

	public string RelPath { get; set; } = "";

	public bool CacheHit { get; set; }

	public string Dict { get; set; } = "";

	public string Clip { get; set; } = "";

	public string Source { get; set; } = "";

	public float Duration { get; set; }

	public int Keys { get; set; }

	public int RotationChannels { get; set; }

	public int TranslationChannels { get; set; }
}
