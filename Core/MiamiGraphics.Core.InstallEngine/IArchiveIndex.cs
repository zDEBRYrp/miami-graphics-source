namespace MiamiGraphics.Core.InstallEngine;

public interface IArchiveIndex
{
	bool? Contains(string normalizedPath);
}
