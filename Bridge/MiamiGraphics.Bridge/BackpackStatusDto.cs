namespace MiamiGraphics.Bridge;

public sealed record BackpackStatusDto(string State, long SizeBytes, bool BackupAvailable, bool LegacyOverlay, bool GtaFound);
