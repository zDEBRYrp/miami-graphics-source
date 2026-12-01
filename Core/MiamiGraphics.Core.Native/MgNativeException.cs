using System;

namespace MiamiGraphics.Core.Native;

public sealed class MgNativeException : InvalidOperationException
{
	public int Code { get; }

	public MgNativeException(int code, string message)
		: base(message)
	{
		Code = code;
	}
}
