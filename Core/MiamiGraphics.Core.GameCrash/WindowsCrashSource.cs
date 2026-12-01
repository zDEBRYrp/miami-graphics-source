using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace MiamiGraphics.Core.GameCrash;

public static class WindowsCrashSource
{
	public sealed record RawEvent(int EventId, DateTime AtUtc, List<string> Data, Dictionary<string, string> Named);

	public static readonly string[] GameProcesses = new string[6] { "GTA5.exe", "GTA5_Enhanced.exe", "GTA5_BE.exe", "PlayGTAV.exe", "ragemp_v.exe", "ragemp_game_ui.exe" };

	private static readonly Regex GameName = new Regex("^(?:gta5(?:_enhanced|_be)?|playgtav|ragemp_v|ragemp_game_ui)\\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const int EventsLimit = 300;

	private static readonly TimeSpan PairWindow = TimeSpan.FromSeconds(60.0);

	private static readonly TimeSpan HangLead = TimeSpan.FromSeconds(15.0);

	public static bool IsGameProcess(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return GameName.IsMatch(name);
		}
		return false;
	}

	public static string Query(TimeSpan since)
	{
		long value = Math.Max(1000L, (long)Math.Ceiling(since.TotalMilliseconds));
		string value2 = string.Join(" or ", GameProcesses.Select((string n) => "Data='" + n + "'"));
		return $"*[System[(EventID=1000 or EventID=1001 or EventID=1002) and TimeCreated[timediff(@SystemTime) <= {value}]]] and *[EventData[{value2}]]";
	}

	public static List<RawEvent> ParseEventXml(string? xml)
	{
		List<RawEvent> list = new List<RawEvent>();
		if (string.IsNullOrWhiteSpace(xml))
		{
			return list;
		}
		XDocument xDocument;
		try
		{
			xDocument = XDocument.Parse("<Events>" + xml + "</Events>");
		}
		catch
		{
			return ParseEventXmlLoose(xml);
		}
		foreach (XElement item in from e in xDocument.Root.Elements()
			where e.Name.LocalName == "Event"
			select e)
		{
			RawEvent rawEvent = FromElement(item);
			if ((object)rawEvent != null)
			{
				list.Add(rawEvent);
			}
		}
		return list;
	}

	private static List<RawEvent> ParseEventXmlLoose(string xml)
	{
		List<RawEvent> list = new List<RawEvent>();
		foreach (Match item in Regex.Matches(xml, "<Event\\b[\\s\\S]*?</Event>"))
		{
			try
			{
				RawEvent rawEvent = FromElement(XElement.Parse(item.Value));
				if ((object)rawEvent != null)
				{
					list.Add(rawEvent);
				}
			}
			catch
			{
			}
		}
		return list;
	}

	private static RawEvent? FromElement(XElement ev)
	{
		XElement? xElement = ev.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "System");
		string s = xElement?.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "EventID")?.Value;
		string s2 = xElement?.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "TimeCreated")?.Attribute("SystemTime")?.Value;
		bool flag = !int.TryParse(s, out var result);
		if (!flag)
		{
			bool flag2 = ((result < 1000 || result > 1002) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return null;
		}
		if (!DateTime.TryParse(s2, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result2))
		{
			return null;
		}
		List<string> list = new List<string>();
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (XElement item in ev.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "EventData")?.Elements().Where((XElement e) => e.Name.LocalName == "Data") ?? Enumerable.Empty<XElement>())
		{
			string text = item.Value.Trim();
			list.Add(text);
			string text2 = item.Attribute("Name")?.Value;
			if (!string.IsNullOrEmpty(text2))
			{
				dictionary[text2] = text;
			}
		}
		return new RawEvent(result, DateTime.SpecifyKind(result2, DateTimeKind.Utc), list, dictionary);
	}

	public static DateTime? FileTime(string? value)
	{
		string text = (value ?? "").Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			text = text2.Substring(2, text2.Length - 2);
		}
		int length = text.Length;
		bool flag = ((length > 16 || length == 0) ? true : false);
		if (flag || !text.All(Uri.IsHexDigit))
		{
			return null;
		}
		return FromFileTimeTicks(long.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
	}

	private static DateTime? FromFileTimeTicks(long ticks)
	{
		try
		{
			DateTime value = DateTime.FromFileTimeUtc(ticks);
			int year = value.Year;
			return (year >= 2000 && year <= 2100) ? new DateTime?(value) : ((DateTime?)null);
		}
		catch (ArgumentOutOfRangeException)
		{
			return null;
		}
	}

	private static int? Pid(string? value)
	{
		string text = (value ?? "").Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			if (!int.TryParse(text2.Substring(2, text2.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
			{
				return null;
			}
			return result;
		}
		if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
		{
			return null;
		}
		return result2;
	}

	private static string At(List<string> list, int i)
	{
		if (i >= list.Count)
		{
			return "";
		}
		return list[i];
	}

	public static List<WindowsCrash> FromEvents(IEnumerable<RawEvent> events)
	{
		List<WindowsCrash> list = new List<WindowsCrash>();
		List<WindowsCrash> list2 = new List<WindowsCrash>();
		foreach (RawEvent item in events.OrderBy((RawEvent e) => e.AtUtc))
		{
			WindowsCrash windowsCrash;
			if (item.EventId == 1000)
			{
				List<string> data = item.Data;
				windowsCrash = new WindowsCrash
				{
					Kind = "crash",
					Name = At(data, 0),
					Version = At(data, 1),
					Module = At(data, 3),
					ModuleVersion = At(data, 4),
					Exception = CrashExceptionCodes.Normalize(At(data, 6)),
					Offset = At(data, 7),
					Pid = Pid(At(data, 8)),
					StartedUtc = FileTime(At(data, 9)),
					AppPath = At(data, 10),
					ModulePath = At(data, 11)
				};
			}
			else if (item.EventId == 1002)
			{
				List<string> data2 = item.Data;
				windowsCrash = new WindowsCrash
				{
					Kind = "hang",
					Name = At(data2, 0),
					Version = At(data2, 1),
					Pid = Pid(At(data2, 2)),
					StartedUtc = FileTime(At(data2, 3)),
					AppPath = At(data2, 5)
				};
			}
			else
			{
				Dictionary<string, string> named = item.Named;
				string text = named.GetValueOrDefault("EventName") ?? "";
				bool flag = text.Contains("hang", StringComparison.OrdinalIgnoreCase);
				bool flag2 = text.StartsWith("BEX", StringComparison.OrdinalIgnoreCase);
				windowsCrash = new WindowsCrash
				{
					Kind = (flag ? "hang" : "crash"),
					Name = (named.GetValueOrDefault("P1") ?? ""),
					Version = (named.GetValueOrDefault("P2") ?? ""),
					Module = (flag ? "" : (named.GetValueOrDefault("P4") ?? "")),
					ModuleVersion = (flag ? "" : (named.GetValueOrDefault("P5") ?? "")),
					Exception = (flag ? "" : CrashExceptionCodes.Normalize(named.GetValueOrDefault(flag2 ? "P8" : "P7"))),
					Offset = (flag ? "" : (named.GetValueOrDefault(flag2 ? "P7" : "P8") ?? "")),
					Bucket = text
				};
			}
			if (IsGameProcess(windowsCrash.Name))
			{
				windowsCrash.AtUtc = item.AtUtc;
				windowsCrash.EventId = item.EventId;
				windowsCrash.Sources.Add("eventlog");
				((item.EventId == 1001) ? list2 : list).Add(windowsCrash);
			}
		}
		foreach (WindowsCrash r in list2)
		{
			TimeSpan before = ((r.Kind == "hang") ? HangLead : TimeSpan.FromSeconds(2.0));
			WindowsCrash windowsCrash2 = list.FirstOrDefault((WindowsCrash c) => c.Kind == r.Kind && SameName(c.Name, r.Name) && string.IsNullOrEmpty(c.Bucket) && r.AtUtc - c.AtUtc >= -before && r.AtUtc - c.AtUtc <= PairWindow);
			if (windowsCrash2 != null)
			{
				windowsCrash2.Bucket = r.Bucket;
			}
			else if (!list.Any((WindowsCrash c) => c.Kind == r.Kind && SameName(c.Name, r.Name) && r.AtUtc - c.AtUtc >= -before && r.AtUtc - c.AtUtc <= PairWindow))
			{
				list.Add(r);
			}
		}
		return list.OrderByDescending((WindowsCrash c) => c.AtUtc).ToList();
	}

	private static bool SameName(string a, string b)
	{
		return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsSystemModule(string? modulePathOrName)
	{
		string text = modulePathOrName ?? "";
		if (text.Length == 0)
		{
			return false;
		}
		if (Regex.IsMatch(text, "^(?:[a-z]:)?[\\\\/]+(?:windows|program files|program files \\(x86\\))[\\\\/]", RegexOptions.IgnoreCase))
		{
			return true;
		}
		return Regex.IsMatch(text.Split('\\', '/').Last(), "^(?:ntdll|kernel32|kernelbase|ucrtbase|msvcp\\d*(?:_\\w+)?|vcruntime\\d*(?:_\\d+)?|d3d\\d*|dxgi|nvwgf2umx|nvlddmkm|nvgpucomp64|atidxx64|amdxx64|amdxc64|igd\\w+|win32u|user32|gdi32|combase|ole32)\\.(?:dll|sys)$", RegexOptions.IgnoreCase);
	}

	public static (List<WindowsCrash> Crashes, bool Ok) ReadEventLog(TimeSpan since, CancellationToken ct = default(CancellationToken))
	{
		if (!OperatingSystem.IsWindows())
		{
			return (Crashes: new List<WindowsCrash>(), Ok: true);
		}
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo("wevtutil.exe")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.Unicode
			};
			string[] array = new string[7]
			{
				"qe",
				"Application",
				"/q:" + Query(since),
				"/f:xml",
				"/rd:true",
				"/c:" + 300,
				"/uni:true"
			};
			foreach (string item in array)
			{
				processStartInfo.ArgumentList.Add(item);
			}
			using Process process = Process.Start(processStartInfo);
			Task<string> task = process.StandardOutput.ReadToEndAsync(ct);
			Task<string> task2 = process.StandardError.ReadToEndAsync(ct);
			if (!process.WaitForExit(15000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return (Crashes: new List<WindowsCrash>(), Ok: false);
			}
			string result = task.GetAwaiter().GetResult();
			string result2 = task2.GetAwaiter().GetResult();
			if (process.ExitCode != 0 && !result2.Contains("15007") && !result2.Contains("No events", StringComparison.OrdinalIgnoreCase))
			{
				return (Crashes: new List<WindowsCrash>(), Ok: false);
			}
			return (Crashes: FromEvents(ParseEventXml(result.TrimStart('\ufeff'))), Ok: true);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return (Crashes: new List<WindowsCrash>(), Ok: false);
		}
	}

	public static IEnumerable<string> ReportRoots()
	{
		string[] array = new string[2]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		};
		foreach (string baseDir in array)
		{
			if (!string.IsNullOrEmpty(baseDir))
			{
				yield return Path.Combine(baseDir, "Microsoft", "Windows", "WER", "ReportArchive");
				yield return Path.Combine(baseDir, "Microsoft", "Windows", "WER", "ReportQueue");
			}
		}
	}

	public static WindowsCrash? ParseReportWer(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].TrimEnd('\r');
			int num = text2.IndexOf('=');
			if (num > 0)
			{
				string key = text2.Substring(0, num).Trim();
				string text3 = text2;
				int num2 = num + 1;
				dictionary[key] = text3.Substring(num2, text3.Length - num2).Trim();
			}
		}
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		for (int j = 0; j < 16; j++)
		{
			if (dictionary.TryGetValue($"Sig[{j}].Name", out var value) && dictionary.TryGetValue($"Sig[{j}].Value", out var value2))
			{
				dictionary2[value] = value2;
			}
		}
		string text4 = dictionary.GetValueOrDefault("EventType") ?? "";
		string name = dictionary2.GetValueOrDefault("Application Name") ?? dictionary.GetValueOrDefault("AppName") ?? "";
		if (!IsGameProcess(name))
		{
			return null;
		}
		if (!long.TryParse(dictionary.GetValueOrDefault("EventTime"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		DateTime? dateTime = FromFileTimeTicks(result);
		if (dateTime.HasValue)
		{
			DateTime valueOrDefault = dateTime.GetValueOrDefault();
			bool flag = text4.Contains("hang", StringComparison.OrdinalIgnoreCase);
			return new WindowsCrash
			{
				AtUtc = valueOrDefault,
				Kind = (flag ? "hang" : "crash"),
				Name = name,
				Version = (dictionary2.GetValueOrDefault("Application Version") ?? ""),
				Module = (flag ? "" : (dictionary2.GetValueOrDefault("Fault Module Name") ?? "")),
				ModuleVersion = (flag ? "" : (dictionary2.GetValueOrDefault("Fault Module Version") ?? "")),
				Exception = (flag ? "" : CrashExceptionCodes.Normalize(dictionary2.GetValueOrDefault("Exception Code"))),
				Offset = (flag ? "" : (dictionary2.GetValueOrDefault("Exception Offset") ?? "")),
				AppPath = (dictionary.GetValueOrDefault("AppPath") ?? ""),
				Bucket = text4,
				Sources = { "wer" }
			};
		}
		return null;
	}

	public static (List<WindowsCrash> Crashes, bool Ok) ReadReports(DateTime sinceUtc, IEnumerable<string>? roots = null, CancellationToken ct = default(CancellationToken))
	{
		List<WindowsCrash> list = new List<WindowsCrash>();
		bool item = true;
		foreach (string item2 in roots ?? ReportRoots())
		{
			IEnumerable<string> enumerable;
			try
			{
				if (!Directory.Exists(item2))
				{
					continue;
				}
				enumerable = Directory.EnumerateDirectories(item2).ToList();
				goto IL_0048;
			}
			catch
			{
				item = false;
			}
			continue;
			IL_0048:
			foreach (string item3 in enumerable)
			{
				ct.ThrowIfCancellationRequested();
				string leaf = Path.GetFileName(item3);
				if (!GameProcesses.Any((string n) => leaf.Contains(n, StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				try
				{
					if (Directory.GetLastWriteTimeUtc(item3) < sinceUtc.AddMinutes(-5.0))
					{
						continue;
					}
					string text = Path.Combine(item3, "Report.wer");
					if (File.Exists(text) && new FileInfo(text).Length <= 524288)
					{
						WindowsCrash windowsCrash = ParseReportWer(File.ReadAllText(text));
						if (windowsCrash != null && windowsCrash.AtUtc >= sinceUtc)
						{
							list.Add(windowsCrash);
						}
					}
				}
				catch
				{
				}
			}
		}
		return (Crashes: list, Ok: item);
	}

	public static List<WindowsCrash> Merge(IEnumerable<WindowsCrash> fromLog, IEnumerable<WindowsCrash> fromReports)
	{
		List<WindowsCrash> list = fromLog.ToList();
		foreach (WindowsCrash r in fromReports.OrderBy((WindowsCrash windowsCrash2) => windowsCrash2.AtUtc))
		{
			WindowsCrash windowsCrash = list.FirstOrDefault((WindowsCrash c) => c.Kind == r.Kind && SameName(c.Name, r.Name) && (c.AtUtc - r.AtUtc).Duration() <= PairWindow && !c.Sources.Contains("wer"));
			if (windowsCrash == null)
			{
				if (!list.Any((WindowsCrash c) => c.Kind == r.Kind && SameName(c.Name, r.Name) && (c.AtUtc - r.AtUtc).Duration() <= PairWindow))
				{
					list.Add(r);
				}
				continue;
			}
			windowsCrash.Sources.Add("wer");
			if (string.IsNullOrEmpty(windowsCrash.Bucket))
			{
				windowsCrash.Bucket = r.Bucket;
			}
			if (string.IsNullOrEmpty(windowsCrash.Module))
			{
				windowsCrash.Module = r.Module;
				windowsCrash.ModuleVersion = r.ModuleVersion;
			}
			if (string.IsNullOrEmpty(windowsCrash.Exception))
			{
				windowsCrash.Exception = r.Exception;
			}
			if (string.IsNullOrEmpty(windowsCrash.Offset))
			{
				windowsCrash.Offset = r.Offset;
			}
			if (string.IsNullOrEmpty(windowsCrash.AppPath))
			{
				windowsCrash.AppPath = r.AppPath;
			}
		}
		return list.OrderByDescending((WindowsCrash c) => c.AtUtc).ToList();
	}
}
