using System;

namespace MiamiGraphics.Core.Native;

public sealed class MgCoreException : Exception
{
	public int Code { get; }

	public string Key { get; }

	public MgCoreError? Error { get; }

	public MgCoreException(MgCoreResult r)
		: base(r.Error?.ToString() ?? $"код {r.Code}")
	{
		Code = r.Code;
		Key = r.Error?.Key ?? "core.unknown";
		Error = r.Error;
	}
}
