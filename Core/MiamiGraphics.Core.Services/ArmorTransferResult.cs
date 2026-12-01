using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorTransferResult
{
	public bool Success { get; init; }

	public string Message { get; init; } = "";

	public IReadOnlyList<string> TransferredFiles { get; init; } = Array.Empty<string>();
}
