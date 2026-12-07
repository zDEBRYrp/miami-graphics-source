using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class PackagePolicy
{
	public required string Kind { get; set; }

	public required IReadOnlySet<string> AllowedExtensions { get; set; }

	public Func<string, bool>? PathAllowed { get; set; }

	public bool RootOnly { get; set; }

	public int MaxFiles { get; set; } = 10000;

	public long MaxFileBytes { get; set; } = 536870912L;

	public long MaxTotalBytes { get; set; } = 4294967296L;
}
