using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed class VegetationDlcException : Exception
{
	public string Code { get; }

	public IReadOnlyList<string> Parts { get; }

	public VegetationDlcException(string code, string message, IReadOnlyList<string>? parts = null, Exception? inner = null)
		: base(message, inner)
	{
		Code = code;
		Parts = parts ?? Array.Empty<string>();
	}
}
