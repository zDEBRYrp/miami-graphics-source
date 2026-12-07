using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorClearResult
{
	public bool Success { get; set; }

	public string Message { get; set; } = "";

	public IReadOnlyList<string> ClearedFiles { get; set; } = Array.Empty<string>();
}
