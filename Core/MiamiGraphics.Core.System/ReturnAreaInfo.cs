using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed class ReturnAreaInfo
{
	public string Id { get; set; } = "";

	public string SourceRoot { get; set; } = "";

	public string StorageDir { get; set; } = "";

	public bool FingerprintOnlyAll { get; set; }

	public List<string> PreDirs { get; set; } = new List<string>();

	public List<string> RecreateDirs { get; set; } = new List<string>();
}
