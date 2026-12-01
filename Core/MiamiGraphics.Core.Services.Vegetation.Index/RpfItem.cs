using System;

namespace MiamiGraphics.Core.Services.Vegetation.Index;

public sealed record RpfItem(string Path, string Name, bool Resource, long At, long Size, uint SystemFlags, uint GraphicsFlags, uint Uncompressed, bool Encrypted)
{
	public bool Compressed { get; init; }

	public bool IsArchive
	{
		get
		{
			if (!Resource)
			{
				return Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}
}
