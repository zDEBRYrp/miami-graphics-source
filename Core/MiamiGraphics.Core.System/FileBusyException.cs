using System;
using System.IO;

namespace MiamiGraphics.Core.System;

public sealed class FileBusyException : IOException
{
	public string BusyFile { get; }

	public string Holders { get; }

	public FileBusyException(Exception inner, string busyFile, string holders)
		: base(inner.Message, inner)
	{
		HResult = inner.HResult;
		BusyFile = busyFile;
		Holders = holders;
	}
}
