using System.IO;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class RestorePointSpaceException : IOException
{
	public long FreeBytes { get; }

	public RestorePointSpaceException(long free)
		: base("не хватает места на диске для точки отката")
	{
		FreeBytes = free;
	}
}
