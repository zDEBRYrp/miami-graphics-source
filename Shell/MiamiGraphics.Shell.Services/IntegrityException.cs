using System;

namespace MiamiGraphics.Shell.Services;

public sealed class IntegrityException : Exception
{
	public IntegrityException(string message)
		: base(message)
	{
	}
}
