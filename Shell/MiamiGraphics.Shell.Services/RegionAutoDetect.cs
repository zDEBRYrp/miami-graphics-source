using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public static class RegionAutoDetect
{
	private enum Verdict
	{
		Ru,
		Eu,
		Unknown
	}

	private static readonly HashSet<string> RuTimeZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Kaliningrad Standard Time", "Russian Standard Time", "Volgograd Standard Time", "Astrakhan Standard Time", "Saratov Standard Time", "Russia Time Zone 3", "Ekaterinburg Standard Time", "Omsk Standard Time", "N. Central Asia Standard Time", "Altai Standard Time",
		"Tomsk Standard Time", "North Asia Standard Time", "North Asia East Standard Time", "Yakutsk Standard Time", "Transbaikal Standard Time", "Vladivostok Standard Time", "Magadan Standard Time", "Sakhalin Standard Time", "Russia Time Zone 10", "Russia Time Zone 11",
		"Belarus Standard Time"
	};

	private static readonly HashSet<string> RuCountries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "RU", "BY" };

	private static readonly string[] TraceUrls = new string[2] { "https://miamigraphicsstorage.uk/cdn-cgi/trace", "https://cdn.miamigraphicsstorage.uk/cdn-cgi/trace" };

	public static void ApplyAtStartup()
	{
		try
		{
			bool flag = ServerRegionStore.IsConfigured();
			bool flag2 = flag && ServerRegionStore.IsAuto();
			bool flag3 = flag && !flag2;
			bool migrate = flag3 && !ServerRegionStore.RuOnceDone();
			if (!flag3 && !ServerRegionStore.RuOnceDone())
			{
				ServerRegionStore.MarkRuOnceDone("новая установка");
			}
			if (!flag3 || migrate)
			{
				if (!flag)
				{
					ServerRegionStore.SaveAuto(ServerRegion.Eu);
				}
				string tzId = TimeZoneInfo.Local.Id;
				Task.Run(() => DecideAsync(tzId, migrate));
			}
		}
		catch (Exception ex)
		{
			SessionLog.Error("region", "auto-detect failed", ex);
		}
	}

	private static async Task DecideAsync(string tzId, bool migrate)
	{
		try
		{
			Task<string?> countryTask = CountryAsync();
			Task<bool> ruOkTask = RuServerReachableAsync();
			await Task.WhenAll(countryTask, ruOkTask);
			string result = countryTask.Result;
			bool result2 = ruOkTask.Result;
			bool tzRu = RuTimeZones.Contains(tzId);
			Verdict verdict = Decide(result, tzRu, result2);
			string text = $"страна {result ?? "?"}, пояс {tzId}, ru. {(result2 ? "открывается" : "не открывается")}";
			SessionLog.Info("region", $"auto: {text} -> {verdict}" + (migrate ? ", старая установка" : ""));
			if (migrate)
			{
				if (!ServerRegionStore.RuOnceDone())
				{
					switch (verdict)
					{
					case Verdict.Ru:
						MoveToRuOnce(text);
						SupabaseClient.ReloadRegion();
						break;
					case Verdict.Eu:
						ServerRegionStore.MarkRuOnceDone(text);
						break;
					}
				}
			}
			else if (verdict != Verdict.Unknown && ServerRegionStore.IsAuto())
			{
				ServerRegion serverRegion = ((verdict != Verdict.Ru) ? ServerRegion.Eu : ServerRegion.Ru);
				if (ServerRegionStore.Load() != serverRegion)
				{
					ServerRegionStore.SaveAuto(serverRegion);
					SupabaseClient.ReloadRegion();
				}
			}
		}
		catch (Exception ex)
		{
			SessionLog.Error("region", "auto-detect (background) failed", ex);
		}
	}

	private static Verdict Decide(string? country, bool tzRu, bool ruServerOk)
	{
		if (country != null)
		{
			if (RuCountries.Contains(country))
			{
				if (!ruServerOk)
				{
					return Verdict.Unknown;
				}
				return Verdict.Ru;
			}
			return Verdict.Eu;
		}
		if (!(tzRu & ruServerOk))
		{
			return Verdict.Unknown;
		}
		return Verdict.Ru;
	}

	private static void MoveToRuOnce(string why)
	{
		ServerRegion serverRegion = ServerRegionStore.Load();
		if (serverRegion != ServerRegion.Ru)
		{
			ServerRegionStore.SaveAuto(ServerRegion.Ru);
		}
		bool flag = DownloadSourceStore.ResetManualEu();
		ServerRegionStore.MarkRuOnceDone(why);
		SessionLog.Info("region", $"разовый перевод на RU ({why}): регион {serverRegion} -> Ru" + (flag ? ", ручной EU у загрузок снят" : ""));
	}

	private static async Task<bool> RuServerReachableAsync()
	{
		try
		{
			using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(6.0));
			using (await http.GetAsync("https://ru.miamigraphicsstorage.uk/rest/v1/", HttpCompletionOption.ResponseHeadersRead))
			{
				return true;
			}
		}
		catch (Exception ex)
		{
			SessionLog.Warn("region", "ru. не открывается: " + ex.Message);
			return false;
		}
	}

	private static async Task<string?> CountryAsync()
	{
		string[] traceUrls = TraceUrls;
		foreach (string url in traceUrls)
		{
			try
			{
				using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(6.0));
				string[] array = (await http.GetStringAsync(url)).Split('\n');
				for (int j = 0; j < array.Length; j++)
				{
					string text = array[j].Trim();
					if (text.StartsWith("loc=", StringComparison.OrdinalIgnoreCase))
					{
						string text2 = text;
						return text2.Substring(4, text2.Length - 4).Trim();
					}
				}
			}
			catch (Exception ex)
			{
				SessionLog.Warn("region", "trace " + url + ": " + ex.Message);
			}
		}
		return null;
	}
}
