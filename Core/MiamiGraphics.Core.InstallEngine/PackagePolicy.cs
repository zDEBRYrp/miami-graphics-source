using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class PackagePolicy
{
	public required string Kind { get; init; }

	public required IReadOnlySet<string> AllowedExtensions { get; init; }

	public Func<string, bool>? PathAllowed { get; init; }

	public bool RootOnly { get; init; }

	public int MaxFiles { get; init; } = 10000;

	public long MaxFileBytes { get; init; } = 536870912L;

	public long MaxTotalBytes { get; init; } = 4294967296L;
}
