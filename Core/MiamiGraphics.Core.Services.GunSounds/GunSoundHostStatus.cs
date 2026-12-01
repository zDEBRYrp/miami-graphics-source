using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundHostStatus(GunSoundHostState State, string HostPath, long SizeBytes, string Sha256, bool BackupAvailable, IReadOnlyList<string> OurGuns);
