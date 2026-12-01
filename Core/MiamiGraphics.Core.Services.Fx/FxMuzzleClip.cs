using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzleClip
{
	public static string Build(string baseText, string? vanillaText, IReadOnlyDictionary<string, string> copies)
	{
		return FxClipRegions.BuildCopies(baseText, vanillaText, FxMuzzleBuilder.IsMuzzleEntry, copies);
	}
}
