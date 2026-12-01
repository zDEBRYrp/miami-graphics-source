namespace MiamiGraphics.Bridge;

public sealed record ImprovementDto(string Id, string Name, string Author, string Description, string Source, string ExclusiveGroup, string Category, string PreviewUrl, string VideoUrl, string[] GalleryUrls, long SizeBytes, bool Installed, string[] Slots, long Popularity = 0L);
