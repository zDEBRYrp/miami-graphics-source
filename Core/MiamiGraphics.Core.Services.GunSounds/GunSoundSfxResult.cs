using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundSfxResult
{
	public List<GunSoundSfxFile> Files { get; } = new List<GunSoundSfxFile>();

	public List<GunSoundAwcPatch> AwcPatches { get; } = new List<GunSoundAwcPatch>();

	public List<GunSoundSfxBankReport> Banks { get; } = new List<GunSoundSfxBankReport>();

	public List<string> Warnings { get; } = new List<string>();

	public List<GunSoundSfxSkippedBank> Skipped { get; } = new List<GunSoundSfxSkippedBank>();
}
