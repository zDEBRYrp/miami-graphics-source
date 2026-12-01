using System.IO;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record HitSoundPaths(string UpdateRpf, string ResidentRpf, string StateDir)
{
	internal GunSoundArchiveRef Sounds => new GunSoundArchiveRef(UpdateRpf, "update/update.rpf", "x64/audio/config/sounds.dat54.rel");

	internal GunSoundArchiveRef Categories => new GunSoundArchiveRef(UpdateRpf, "update/update.rpf", "x64/audio/config/categories.dat22.rel");

	internal GunSoundArchiveRef Bank => new GunSoundArchiveRef(ResidentRpf, "x64/audio/sfx/RESIDENT.rpf", "collision.awc");

	public static HitSoundPaths ForGame(string gtaRoot, string stateDir)
	{
		return new HitSoundPaths(Path.Combine(gtaRoot, "update", "update.rpf"), Path.Combine(gtaRoot, "x64/audio/sfx/RESIDENT.rpf".Replace('/', Path.DirectorySeparatorChar)), stateDir);
	}
}
