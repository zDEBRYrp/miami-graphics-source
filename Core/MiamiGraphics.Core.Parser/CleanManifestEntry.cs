namespace MiamiGraphics.Core.Parser;

public class CleanManifestEntry
{
	public string Path { get; set; }

	public string Name { get; set; }

	public string Sha256 { get; set; }

	public long RealSize { get; set; }

	public long StoredSize { get; set; }

	public long BlobSize { get; set; }

	public string BlobEncoding { get; set; }

	public bool IsResource { get; set; }

	public bool IsNestedRpf { get; set; }
}
