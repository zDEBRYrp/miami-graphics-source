using System;

namespace MiamiGraphics.Core.System;

public sealed class ReturnArea
{
	public string Id { get; set; } = "";

	public string SourceRoot { get; set; } = "";

	public string StorageRoot { get; set; } = "";

	public bool Recursive { get; set; } = true;

	public Func<string, bool>? Exclude { get; set; }

	public Func<string, bool>? FingerprintOnly { get; set; }

	public long CopyBelowBytes { get; set; }

	public Func<string, bool>? ForceCopy { get; set; }

	public bool FallbackCopy { get; set; }
}
