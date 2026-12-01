using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Update;

public sealed class ManifestDiff
{
	public IReadOnlyList<AppManifestFile> ToDownload { get; }

	public IReadOnlyList<string> ToDelete { get; }

	public bool IsEmpty
	{
		get
		{
			if (ToDownload.Count == 0)
			{
				return ToDelete.Count == 0;
			}
			return false;
		}
	}

	public long DownloadBytes => ToDownload.Sum((AppManifestFile f) => f.Size);

	public ManifestDiff(IReadOnlyList<AppManifestFile> toDownload, IReadOnlyList<string> toDelete)
	{
		ToDownload = toDownload;
		ToDelete = toDelete;
	}
}
