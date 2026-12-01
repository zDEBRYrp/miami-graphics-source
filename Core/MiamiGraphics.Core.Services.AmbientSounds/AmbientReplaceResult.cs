using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientReplaceResult(int Written, int Restored, IReadOnlyList<string> Warnings)
{
	public IReadOnlySet<string> Committed { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public int Failed { get; init; }

	public int Skipped { get; init; }

	public int Retry { get; init; }

	public int Unrecorded { get; init; }

	public IReadOnlyList<string> UnknownBanks { get; init; } = Array.Empty<string>();

	public int Unknown => UnknownBanks.Count;

	public IReadOnlyList<string> UnknownOwn { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> UnknownNow { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> RetryBanks { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> NoBackup { get; init; } = Array.Empty<string>();

	public string JournalError { get; init; } = "";

	public Exception? JournalFault { get; init; }
}
