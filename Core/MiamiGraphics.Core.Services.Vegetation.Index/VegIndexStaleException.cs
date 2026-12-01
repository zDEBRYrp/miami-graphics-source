using System;

namespace MiamiGraphics.Core.Services.Vegetation.Index;

public sealed class VegIndexStaleException : Exception
{
	public VegIndexStaleException(string message)
		: base(message)
	{
	}
}
