using System.IO;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.WorldLook;

public sealed record WorldResource(string Path, byte[] Data, RpfResourceFileEntry Entry)
{
	public string Name => global::System.IO.Path.GetFileName(Path);
}
