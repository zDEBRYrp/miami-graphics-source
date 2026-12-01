using System;

namespace MiamiGraphics.Core.Services.Roads;

public sealed class RoadsBuildException : Exception
{
	public string Code { get; }

	public long NeedBytes { get; }

	public RoadsBuildException(string code, string message, long needBytes = 0L, Exception? inner = null)
		: base(message, inner)
	{
		Code = code;
		NeedBytes = needBytes;
	}
}
