using System;

namespace MiamiGraphics.Core.Parser;

public class CleanManifestBuildResult
{
	public CleanUpdateManifest Manifest { get; set; }

	public DateTime GeneratedAt { get; set; }

	public string ManifestPath { get; set; }

	public string ManifestSha256 { get; set; }

	public int UniqueBlobs { get; set; }

	public long BlobBytes { get; set; }

	public int DuplicateLeaves { get; set; }

	public TimeSpan Elapsed { get; set; }
}
