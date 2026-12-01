namespace MiamiGraphics.Shell.Services;

public static class ServerRegionConfig
{
	public const string EuUrl = "https://eu.miamigraphicsstorage.uk";

	public const string RuUrl = "https://ru.miamigraphicsstorage.uk";

	public const string RuFallbackUrl = "https://eu.miamigraphicsstorage.uk";

	public const string EuFallbackUrl = "https://ru.miamigraphicsstorage.uk";

	public static string PrimaryUrl(ServerRegion region)
	{
		return region switch
		{
			ServerRegion.Ru => "https://ru.miamigraphicsstorage.uk", 
			ServerRegion.Eu => "https://eu.miamigraphicsstorage.uk", 
			_ => "https://eu.miamigraphicsstorage.uk", 
		};
	}

	public static string[] AllUrls(ServerRegion region)
	{
		return region switch
		{
			ServerRegion.Ru => new string[2] { "https://ru.miamigraphicsstorage.uk", "https://eu.miamigraphicsstorage.uk" }, 
			ServerRegion.Eu => new string[2] { "https://eu.miamigraphicsstorage.uk", "https://ru.miamigraphicsstorage.uk" }, 
			_ => new string[2] { "https://eu.miamigraphicsstorage.uk", "https://ru.miamigraphicsstorage.uk" }, 
		};
	}
}
