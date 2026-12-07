using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorTransferResult
{
	public bool Success { get; set; }

	public string Message { get; set; } = "";

	public IReadOnlyList<string> TransferredFiles { get; set; } = Array.Empty<string>();
}
