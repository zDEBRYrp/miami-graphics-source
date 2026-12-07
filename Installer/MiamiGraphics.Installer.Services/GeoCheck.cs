using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

namespace MiamiGraphics.Installer.Services;

public static class GeoCheck
{
	private static readonly string[] TraceUrls = new string[2] { "https://miamigraphicsstorage.uk/cdn-cgi/trace", "https://cdn.miamigraphicsstorage.uk/cdn-cgi/trace" };

	private static readonly HashSet<string> BlockedCountries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "RU", "BY" };

	public static async Task<bool> IsBlockedRegionAsync()
	{
		return IsBlocked(await CountryAsync());
	}

	public static bool IsBlocked(string? country)
	{
		if (country != null)
		{
			return BlockedCountries.Contains(country);
		}
		return true;
	}

	public static async Task<string?> CountryAsync()
	{
		string[] traceUrls = TraceUrls;
		foreach (string url in traceUrls)
		{
			try
			{
				using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
				{
					Timeout = TimeSpan.FromSeconds(6.0)
				};
				string[] array = (await http.GetStringAsync(url)).Split('\n');
				for (int j = 0; j < array.Length; j++)
				{
					string text = array[j].Trim();
					if (text.StartsWith("loc=", StringComparison.OrdinalIgnoreCase))
					{
						string text2 = text.Substring(4).Trim();
						StubLog.Line("[geo] loc=" + text2);
						return text2;
					}
				}
			}
			catch (Exception ex)
			{
				StubLog.Line("[geo] " + url + ": " + ex.Message);
			}
		}
		StubLog.Line("[geo] trace failed on all hosts -> assume blocked (RU)");
		return null;
	}
}
