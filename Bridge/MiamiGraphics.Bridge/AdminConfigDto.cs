namespace MiamiGraphics.Bridge;

public sealed record AdminConfigDto(string R2Endpoint, string R2Bucket, string R2PublicUrl, string R2AccessKey, string R2SecretKey, string CleanUpdateRpfPath, string? GtaPathOverride, string? WorkDirOverride = null, string SupabaseServiceKey = "", string AdminApiToken = "");
