using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundRelSource
{
	public int Order { get; set; }

	public string Pack { get; set; } = "";

	public GunSoundArchiveRef Where { get; set; }

	public RelFile Rel { get; set; }

	public string PackInner { get; set; } = "";

	public GunSoundPackMeta? PackMeta { get; set; }
}
