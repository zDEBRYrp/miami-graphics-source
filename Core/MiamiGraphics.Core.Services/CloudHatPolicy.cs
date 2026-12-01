using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class CloudHatPolicy
{
	public enum Verdict
	{
		None,
		HideHats,
		RestoreStock
	}

	public const string CloudsXmlPath = "common/data/clouds.xml";

	public const string CloudsXmlCommonRpfPath = "data/clouds.xml";

	public const string TimecycleDir = "common/data/timecycle/";

	public const string Marker = "Miami Graphics: cloud hats hidden";

	public static readonly string[] CoreWeathers = new string[10] { "w_clear", "w_extrasunny", "w_clouds", "w_overcast", "w_clearing", "w_neutral", "w_smog", "w_foggy", "w_rain", "w_thunder" };

	public const int MinWeathersForVerdict = 3;

	private static readonly Regex DensityRx = new Regex("<sky_cloud_density_mult>(?<v>[^<]*)</sky_cloud_density_mult>", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

	private static byte[]? _noHats;

	public static bool WeatherWantsNoClouds(IReadOnlyDictionary<string, string> weatherXmlByName)
	{
		if (weatherXmlByName == null || weatherXmlByName.Count == 0)
		{
			return false;
		}
		int num = 0;
		string[] coreWeathers = CoreWeathers;
		foreach (string w in coreWeathers)
		{
			KeyValuePair<string, string> keyValuePair = weatherXmlByName.FirstOrDefault((KeyValuePair<string, string> x) => string.Equals(x.Key, w, StringComparison.OrdinalIgnoreCase));
			if (keyValuePair.Key != null)
			{
				num++;
				if (!IsZeroedSkyClouds(keyValuePair.Value))
				{
					return false;
				}
			}
		}
		return num >= 3;
	}

	public static bool IsZeroedSkyClouds(string weatherXml)
	{
		if (string.IsNullOrEmpty(weatherXml))
		{
			return false;
		}
		Match match = DensityRx.Match(weatherXml);
		if (!match.Success)
		{
			return false;
		}
		string[] array = match.Groups["v"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return false;
		}
		string[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			if (!double.TryParse(array2[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return false;
			}
			if (Math.Abs(result) > 1E-06)
			{
				return false;
			}
		}
		return true;
	}

	public static string? WeatherNameFromPath(string internalPath)
	{
		string text = internalPath.Replace('\\', '/');
		if (!text.StartsWith("common/data/timecycle/", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text);
		if (!fileNameWithoutExtension.StartsWith("w_", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (!text.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return fileNameWithoutExtension;
	}

	public static Dictionary<string, string> ReadWeatherFromDirectory(string componentRoot)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrWhiteSpace(componentRoot) || !Directory.Exists(componentRoot))
		{
			return dictionary;
		}
		foreach (string item in Directory.EnumerateFiles(componentRoot, "w_*.xml", SearchOption.AllDirectories))
		{
			if (Path.GetRelativePath(componentRoot, item).Replace('\\', '/').Contains("common/data/timecycle/", StringComparison.OrdinalIgnoreCase))
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item);
				try
				{
					dictionary[fileNameWithoutExtension] = File.ReadAllText(item, Encoding.UTF8);
				}
				catch
				{
				}
			}
		}
		return dictionary;
	}

	public static bool IsOurCloudsXml(byte[]? bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			return false;
		}
		return Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 1024)).Contains("Miami Graphics: cloud hats hidden", StringComparison.Ordinal);
	}

	public static byte[] NoHatsCloudsXml()
	{
		if (_noHats != null)
		{
			return _noHats;
		}
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("clouds_nohats.xml", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException(Loc.T("errors.clouds.resourceMissing"));
		using Stream stream = executingAssembly.GetManifestResourceStream(text) ?? throw new InvalidOperationException(Loc.T("errors.clouds.resourceOpenFailed", ("name", text)));
		using MemoryStream memoryStream = new MemoryStream();
		stream.CopyTo(memoryStream);
		byte[] array = memoryStream.ToArray();
		if (!IsOurCloudsXml(array))
		{
			throw new InvalidOperationException(Loc.T("errors.clouds.resourceUnmarked"));
		}
		_noHats = array;
		return array;
	}

	public static Verdict Decide(IReadOnlyDictionary<string, string> weatherXmlByName, bool donorShipsCloudsXml, byte[]? liveCloudsXml)
	{
		Verdict? verdict = TweaksCoreShadow.CloudsPrimary(weatherXmlByName, donorShipsCloudsXml, liveCloudsXml);
		if (verdict.HasValue)
		{
			return verdict.GetValueOrDefault();
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		Verdict verdict2 = DecideMg(weatherXmlByName, donorShipsCloudsXml, liveCloudsXml);
		TweaksCoreShadow.Clouds(weatherXmlByName, donorShipsCloudsXml, liveCloudsXml, verdict2, stopwatch.ElapsedMilliseconds);
		return verdict2;
	}

	private static Verdict DecideMg(IReadOnlyDictionary<string, string> weatherXmlByName, bool donorShipsCloudsXml, byte[]? liveCloudsXml)
	{
		if (donorShipsCloudsXml)
		{
			return Verdict.None;
		}
		bool flag = IsOurCloudsXml(liveCloudsXml);
		if (WeatherWantsNoClouds(weatherXmlByName))
		{
			if (liveCloudsXml != null && !flag)
			{
				return Verdict.None;
			}
			if (!flag)
			{
				return Verdict.HideHats;
			}
			return Verdict.None;
		}
		if (!flag)
		{
			return Verdict.None;
		}
		return Verdict.RestoreStock;
	}
}
