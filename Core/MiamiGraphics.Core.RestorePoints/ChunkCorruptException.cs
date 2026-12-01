using System.IO;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class ChunkCorruptException : IOException
{
	public string Sha256 { get; }

	public ChunkCorruptException(string sha)
		: base("кусок " + sha.Substring(0, 12) + " испорчен")
	{
		Sha256 = sha;
	}
}
