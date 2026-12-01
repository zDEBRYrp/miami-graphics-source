using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class SetArchiveIndex : IArchiveIndex
{
	private readonly HashSet<string> _paths;

	private readonly bool _knowsNested;

	public SetArchiveIndex(IEnumerable<string> paths, bool knowsNested = false)
	{
		_paths = new HashSet<string>(paths.Select(PackageTrust.Normalize), StringComparer.Ordinal);
		_knowsNested = knowsNested;
	}

	public bool? Contains(string normalizedPath)
	{
		if (_paths.Contains(normalizedPath))
		{
			return true;
		}
		if (!_knowsNested && ArchivePreflight.NestedArchiveOf(normalizedPath) != null)
		{
			return null;
		}
		return false;
	}
}
