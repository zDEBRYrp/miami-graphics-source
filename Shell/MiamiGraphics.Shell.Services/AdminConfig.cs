namespace MiamiGraphics.Shell.Services;

public sealed record AdminConfig(string R2Endpoint, string R2Bucket, string R2PublicUrl, string R2AccessKey, string R2SecretKey, string CleanUpdateRpfPath, string? GtaPathOverride, string? WorkDirOverride = null, string SupabaseServiceKey = "", string AdminApiToken = "")
{
	public static AdminConfig Default { get; } = new AdminConfig("", "", "https://miamigraphicsstorage.uk", "", "", string.Empty, null);
}
