namespace MiamiGraphics.Bridge;

public sealed record CacheSettingsDto(bool Enabled, string? RootOverride, string EffectiveRoot, string DefaultRoot, long SizeBytes, string DataRoot = "", string DefaultDataRoot = "", string BackupRoot = "", long BackupBytes = 0L, long TotalBytes = 0L, long WorkBytes = 0L, string WorkRoot = "", long LimitBytes = 0L, long MinLimitBytes = 0L, long MaxLimitBytes = 0L, long ProtectedBytes = 0L, long FreeSpaceBytes = 0L, bool BackupOnLegacyRoot = false, long OtherBytes = 0L);
