using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.System;

public static class MajesticCrosshairPack
{
	public static string? Detect()
	{
		return Pick(MajesticPacks.Detect());
	}

	internal static string? Detect(string logsDir)
	{
		return Pick(MajesticPacks.Detect(logsDir));
	}

	private static string? Pick(IReadOnlyList<MajesticPack> packs)
	{
		return packs.FirstOrDefault((MajesticPack p) => p.Kind == "crosshair" && !p.Catalog)?.Name;
	}
}
