using System.IO;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class ChunkMissingException : IOException
{
	public string Sha256 { get; }

	public ChunkMissingException(string sha)
		: base("в кладовой нет куска " + sha.Substring(0, 12))
	{
		Sha256 = sha;
	}
}
