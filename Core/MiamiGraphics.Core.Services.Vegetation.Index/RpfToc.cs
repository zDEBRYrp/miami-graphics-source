using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Index;

public sealed class RpfToc
{
	private Dictionary<string, RpfItem>? _byPath;

	public required string Name { get; set; }

	public required long Start { get; set; }

	public required long Length { get; set; }

	public required bool Aes { get; set; }

	public required IReadOnlyList<RpfItem> Items { get; set; }

	public RpfItem? Find(string path)
	{
		if (_byPath == null)
		{
			_byPath = Items.GroupBy((RpfItem i) => i.Path, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, RpfItem> g) => g.Key, (IGrouping<string, RpfItem> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		}
		if (!_byPath.TryGetValue(path.Replace('\\', '/').Trim('/'), out RpfItem value))
		{
			return null;
		}
		return value;
	}
}
