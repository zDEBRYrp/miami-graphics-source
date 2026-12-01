using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ArenaTransferResult
{
	public bool Success { get; init; }

	public string Message { get; init; } = "";

	public bool HasWarnings { get; init; }

	public IReadOnlyList<string> TransferredFiles { get; init; } = Array.Empty<string>();
}
