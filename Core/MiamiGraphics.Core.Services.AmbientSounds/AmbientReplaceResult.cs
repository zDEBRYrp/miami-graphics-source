using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientReplaceResult(int Written, int Restored, IReadOnlyList<string> Warnings)
{
	public IReadOnlySet<string> Committed { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public int Failed { get; set; }

	public int Skipped { get; set; }

	public int Retry { get; set; }

	public int Unrecorded { get; set; }

	public IReadOnlyList<string> UnknownBanks { get; set; } = Array.Empty<string>();

	public int Unknown => UnknownBanks.Count;

	public IReadOnlyList<string> UnknownOwn { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> UnknownNow { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> RetryBanks { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> NoBackup { get; set; } = Array.Empty<string>();

	public string JournalError { get; set; } = "";

	public Exception? JournalFault { get; set; }
}
