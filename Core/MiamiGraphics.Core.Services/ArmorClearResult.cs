using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorClearResult
{
	public bool Success { get; init; }

	public string Message { get; init; } = "";

	public IReadOnlyList<string> ClearedFiles { get; init; } = Array.Empty<string>();
}
