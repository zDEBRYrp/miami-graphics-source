using System;

namespace MiamiGraphics.Core.Services.GasSigns;

public sealed class GasSignException : Exception
{
	public string Code { get; }

	public GasSignException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public GasSignException(string code, string message, Exception inner)
		: base(message, inner)
	{
		Code = code;
	}
}
