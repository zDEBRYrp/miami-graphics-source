using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public class CleanUpdateManifest
{
	public int FormatVersion { get; set; } = 1;

	public string ExeVersion { get; set; }

	public bool StatsOnly { get; set; }

	public string SourceFileSha256 { get; set; }

	public long SourceFileSize { get; set; }

	public int LeafCount { get; set; }

	public int NestedRpfCount { get; set; }

	public long TotalRealBytes { get; set; }

	public long TotalStoredBytes { get; set; }

	public string BlobBaseUrl { get; set; }

	public List<CleanManifestEntry> Entries { get; set; } = new List<CleanManifestEntry>();
}
