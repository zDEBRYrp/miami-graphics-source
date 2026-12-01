using System;

namespace MiamiGraphics.Core.System;

public sealed class ReturnArea
{
	public string Id { get; init; } = "";

	public string SourceRoot { get; init; } = "";

	public string StorageRoot { get; init; } = "";

	public bool Recursive { get; init; } = true;

	public Func<string, bool>? Exclude { get; init; }

	public Func<string, bool>? FingerprintOnly { get; init; }

	public long CopyBelowBytes { get; init; }

	public Func<string, bool>? ForceCopy { get; init; }

	public bool FallbackCopy { get; init; }
}
