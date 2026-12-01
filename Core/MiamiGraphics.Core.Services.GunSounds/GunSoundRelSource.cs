using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundRelSource
{
	public int Order { get; init; }

	public string Pack { get; init; } = "";

	public GunSoundArchiveRef Where { get; init; }

	public RelFile Rel { get; init; }

	public string PackInner { get; init; } = "";

	public GunSoundPackMeta? PackMeta { get; init; }
}
