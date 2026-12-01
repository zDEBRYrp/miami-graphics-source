using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundGroups
{
	public const string Streaming = "streaming";

	public const string Startup = "startup";

	public static readonly IReadOnlyList<string> All = new string[2] { "streaming", "startup" };

	public static bool IsValid(string? g)
	{
		if (!(g == "streaming"))
		{
			return g == "startup";
		}
		return true;
	}

	public static string Normalize(string? g)
	{
		if (!(g == "startup"))
		{
			return "streaming";
		}
		return "startup";
	}
}
