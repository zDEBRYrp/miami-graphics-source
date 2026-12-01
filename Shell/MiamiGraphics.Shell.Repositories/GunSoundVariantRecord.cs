using System;

namespace MiamiGraphics.Shell.Repositories;

public sealed record GunSoundVariantRecord(string Id, string? WeaponKey, string Mode, string Name, string Source, string? SourceLibraryId, string? OwnerId, string OwnerName, string WaveSha256, string WaveUrl, int SampleRate, int DurationMs, int SizeBytes, string Status, int ReportCount, DateTime CreatedAt);
