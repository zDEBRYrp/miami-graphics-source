using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record R2UrlsDto
{
	public string? Patch { get; set; }

	public Dictionary<string, string> Components { get; set; } = new Dictionary<string, string>();

	public string? Manifest { get; set; }

	public string? ComponentMap { get; set; }

	public string? ContentInfo { get; set; }
}
