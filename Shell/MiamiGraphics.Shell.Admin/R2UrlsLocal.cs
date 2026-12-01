using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class R2UrlsLocal
{
	public string? Patch { get; set; }

	public Dictionary<string, string> Components { get; set; } = new Dictionary<string, string>();

	public string? Manifest { get; set; }

	public string? ComponentMap { get; set; }

	public string? ContentInfo { get; set; }
}
