using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Climbs;

public sealed record PlaceSet(string Tag, string Templates, string CacheDir, int ExportVersion, int TextureSize)
{
	public string CacheRoot => AppDataRoot.Dir(CacheDir, "places");
}
