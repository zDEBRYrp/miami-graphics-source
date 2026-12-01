using System;

namespace MiamiGraphics.Core.Services.Flags;

public sealed class FlagException : Exception
{
	public string Code { get; }

	public FlagException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public FlagException(string code, string message, Exception inner)
		: base(message, inner)
	{
		Code = code;
	}
}
