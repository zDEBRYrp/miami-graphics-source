using System;

namespace MiamiGraphics.Core.Services.WorldLook;

public sealed class WorldLookException : Exception
{
	public string Code { get; }

	public WorldLookException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public WorldLookException(string code, string message, Exception inner)
		: base(message, inner)
	{
		Code = code;
	}
}
