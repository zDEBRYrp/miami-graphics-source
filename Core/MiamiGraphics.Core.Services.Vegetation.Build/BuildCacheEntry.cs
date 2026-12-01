namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record BuildCacheEntry(string Name, string Sha256, long Size, int Generation, string Header = "")
{
	public bool Unchanged => string.IsNullOrEmpty(Sha256);
}
