namespace MiamiGraphics.Core.Services;

public sealed record BackpackStatus(BackpackFileState State, string FullPath, long SizeBytes, string Sha256, bool BackupAvailable);
