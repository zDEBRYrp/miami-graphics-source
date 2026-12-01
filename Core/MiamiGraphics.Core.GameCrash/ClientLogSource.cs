using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.GameCrash;

public static class ClientLogSource
{
	public sealed record Row(int H, int M, int S, int Ms, string Level, string Area, string Text);

	public const int TailBytes = 98304;

	private const int MaxLogFiles = 12;

	private const int EvidenceLines = 12;

	private static readonly TimeSpan FinalWrite = TimeSpan.FromMinutes(2.0);

	private static readonly Regex MajesticName = new Regex("^client_(\\d{4})-(\\d{2})-(\\d{2})_(\\d{2})-(\\d{2})-(\\d{2})\\.log$", RegexOptions.CultureInvariant);

	private static readonly Regex LogLine = new Regex("^\\[(\\d{2}):(\\d{2}):(\\d{2})\\.(\\d{3})\\]((?:\\[[^\\]]*\\])*)\\s?(.*)$", RegexOptions.CultureInvariant);

	private static readonly HashSet<string> Levels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "trace", "debug", "info", "log", "notice", "warning", "warn", "error", "critical", "fatal" };

	private static readonly Regex HardCrash = new Regex("MINIDUMP|MiniDumpWriteDump", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex AfterCrash = new Regex("draining log queue|MINIDUMP|MiniDumpWriteDump", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex InvalidAsset = new Regex("Invalid asset\\s+([^\\s\"'<>|\\\\/]+\\.[A-Za-z0-9]{2,5})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex OutOfMemory = new Regex("out of memory|bad_alloc|not enough (?:memory|quota)|insufficient memory|VirtualAlloc failed|memory allocation failed", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RageCrashWords = new Regex("\\b(?:crash(?:ed|es)?|fatal|unhandled exception|access violation|assertion failed|stack overflow|abort(?:\\(\\))? called|out of memory)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RageStamp = new Regex("^\\[?(?:(\\d{4})-(\\d{2})-(\\d{2})[ T])?(\\d{2}):(\\d{2}):(\\d{2})(?:[.,]\\d+)?\\]?", RegexOptions.CultureInvariant);

	private static readonly string[] RageFolders = new string[4]
	{
		"",
		"logs",
		"clientdata",
		Path.Combine("clientdata", "logs")
	};

	public static string Tail(string file, int bytes = 98304)
	{
		using FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		int num = (int)Math.Min(bytes, fileStream.Length);
		fileStream.Seek(-num, SeekOrigin.End);
		byte[] array = new byte[num];
		int i;
		int num2;
		for (i = 0; i < num; i += num2)
		{
			num2 = fileStream.Read(array, i, num - i);
			if (num2 == 0)
			{
				break;
			}
		}
		return Encoding.UTF8.GetString(array, 0, i);
	}

	public static List<Row> ParseLines(string? text)
	{
		List<Row> list = new List<Row>();
		string[] array = (text ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].TrimEnd('\r');
			if (text2.Length == 0)
			{
				continue;
			}
			Match match = LogLine.Match(text2);
			if (match.Success)
			{
				List<string> list2 = (from b in Regex.Matches(match.Groups[5].Value, "\\[([^\\]]*)\\]")
					select b.Groups[1].Value).ToList();
				string text3 = ((list2.Count > 0 && Levels.Contains(list2[0])) ? list2[0] : "");
				if (text3.Length > 0)
				{
					list2.RemoveAt(0);
				}
				list.Add(new Row(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture), text3, list2.FirstOrDefault() ?? "", match.Groups[6].Value));
			}
			else if (list.Count > 0)
			{
				Row row = list[list.Count - 1];
				list[list.Count - 1] = row with
				{
					Text = row.Text + " " + text2.Trim()
				};
			}
		}
		return list;
	}

	public static DateTime LineTimeUtc(int h, int m, int s, int ms, DateTime modifiedUtc)
	{
		DateTime dateTime = modifiedUtc.ToLocalTime();
		DateTime dateTime2 = new DateTime(dateTime.Year, dateTime.Month, dateTime.Day, h, m, s, ms, DateTimeKind.Local);
		if (dateTime2 > dateTime.AddMinutes(2.0))
		{
			dateTime2 = dateTime2.AddDays(-1.0);
		}
		return dateTime2.ToUniversalTime();
	}

	private static bool IsFatal(Row r)
	{
		if (!r.Level.Equals("critical", StringComparison.OrdinalIgnoreCase) && !r.Level.Equals("fatal", StringComparison.OrdinalIgnoreCase))
		{
			return HardCrash.IsMatch(r.Text);
		}
		return true;
	}

	private static string Render(Row r, int count)
	{
		return "[" + string.Join("/", new string[2] { r.Level, r.Area }.Where((string x) => x.Length > 0)) + "] " + r.Text + ((count > 1) ? $" ×{count}" : "");
	}

	private static List<string> Collapsed(IEnumerable<Row> rows, int take)
	{
		List<(Row, int)> list = new List<(Row, int)>();
		foreach (Row row in rows)
		{
			if (list.Count > 0)
			{
				if (list[list.Count - 1].Item1.Level == row.Level)
				{
					if (list[list.Count - 1].Item1.Area == row.Area)
					{
						if (list[list.Count - 1].Item1.Text == row.Text)
						{
							list[list.Count - 1] = (list[list.Count - 1].Item1, list[list.Count - 1].Item2 + 1);
							continue;
						}
					}
				}
			}
			list.Add((row, 1));
		}
		return list.Skip(Math.Max(0, list.Count - take)).Select(((Row Row, int Count) x) => GameCrashScrub.Line(Render(x.Row, x.Count))).ToList();
	}

	public static ClientLogCrash ParseMajesticTail(string? text, DateTime modifiedUtc)
	{
		List<Row> list = ParseLines(text);
		int num = list.FindLastIndex((Row r) => IsFatal(r) && !AfterCrash.IsMatch(r.Text));
		if (num < 0)
		{
			num = list.FindLastIndex(IsFatal);
		}
		Row row = ((num >= 0) ? list[num] : null);
		bool flag = row != null && list.Skip(num + 1).All((Row r) => IsFatal(r) || AfterCrash.IsMatch(r.Text));
		DateTime dateTime = ((row != null) ? LineTimeUtc(row.H, row.M, row.S, row.Ms, modifiedUtc) : modifiedUtc);
		bool flag2 = ((row != null) & flag) && modifiedUtc - dateTime <= FinalWrite;
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		bool outOfMemory = false;
		foreach (Row item in list)
		{
			Match match = InvalidAsset.Match(item.Text);
			if (match.Success)
			{
				dictionary[match.Groups[1].Value] = dictionary.GetValueOrDefault(match.Groups[1].Value) + 1;
			}
			if (OutOfMemory.IsMatch(item.Text))
			{
				outOfMemory = true;
			}
		}
		return new ClientLogCrash
		{
			Source = "majestic",
			ModifiedUtc = modifiedUtc,
			Crashed = flag2,
			AtUtc = (flag2 ? dateTime : modifiedUtc),
			FatalText = (flag2 ? GameCrashScrub.Line(row.Text) : ""),
			Assets = (from kv in dictionary.Take(8)
				select (Key: kv.Key, Value: kv.Value)).ToList(),
			OutOfMemory = outOfMemory,
			LastLines = Collapsed(list, 12)
		};
	}

	public static string MajesticLogDir()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		if (!string.IsNullOrEmpty(folderPath))
		{
			return Path.Combine(folderPath, "majestic-launcher", "Multiplayer", "logs");
		}
		return "";
	}

	public static List<ClientLogCrash> ReadMajestic(DateTime sinceUtc, string? dir = null)
	{
		if (dir == null)
		{
			dir = MajesticLogDir();
		}
		List<ClientLogCrash> list = new List<ClientLogCrash>();
		if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
		{
			return list;
		}
		foreach (FileInfo item in (from f in new DirectoryInfo(dir).EnumerateFiles("client_*.log")
			where MajesticName.IsMatch(f.Name) && f.LastWriteTimeUtc >= sinceUtc
			orderby f.LastWriteTimeUtc descending
			select f).Take(12))
		{
			try
			{
				ClientLogCrash clientLogCrash = ParseMajesticTail(Tail(item.FullName), item.LastWriteTimeUtc);
				clientLogCrash.File = item.Name;
				list.Add(clientLogCrash);
			}
			catch
			{
			}
		}
		return list;
	}

	public static DateTime? RageLineTimeUtc(string? line, DateTime modifiedUtc)
	{
		Match m = RageStamp.Match((line ?? "").TrimStart());
		if (!m.Success)
		{
			return null;
		}
		if (m.Groups[1].Success)
		{
			try
			{
				return new DateTime(I(1), I(2), I(3), I(4), I(5), I(6), DateTimeKind.Local).ToUniversalTime();
			}
			catch (ArgumentOutOfRangeException)
			{
				return null;
			}
		}
		if (I(4) > 23 || I(5) > 59 || I(6) > 59)
		{
			return null;
		}
		return LineTimeUtc(I(4), I(5), I(6), 0, modifiedUtc);
		int I(int g)
		{
			return int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
		}
	}

	public static ClientLogCrash ParseRageTail(string? text, DateTime modifiedUtc)
	{
		List<string> list = (from l in (text ?? "").Split('\n')
			select l.TrimEnd('\r') into l
			where l.Length > 0
			select l).ToList();
		List<(DateTime, string)> list2 = new List<(DateTime, string)>();
		foreach (string item in list)
		{
			if (RageCrashWords.IsMatch(item))
			{
				DateTime? dateTime = RageLineTimeUtc(item, modifiedUtc);
				if (dateTime.HasValue)
				{
					DateTime valueOrDefault = dateTime.GetValueOrDefault();
					list2.Add((valueOrDefault, GameCrashScrub.Line(item)));
				}
			}
		}
		ClientLogCrash clientLogCrash = new ClientLogCrash
		{
			Source = "ragemp",
			ModifiedUtc = modifiedUtc,
			Crashed = (list2.Count > 0)
		};
		DateTime atUtc;
		if (list2.Count <= 0)
		{
			atUtc = modifiedUtc;
		}
		else
		{
			atUtc = list2[list2.Count - 1].Item1;
		}
		clientLogCrash.AtUtc = atUtc;
		string fatalText;
		if (list2.Count <= 0)
		{
			fatalText = "";
		}
		else
		{
			fatalText = list2[list2.Count - 1].Item2;
		}
		clientLogCrash.FatalText = fatalText;
		clientLogCrash.OutOfMemory = list.Any((string l) => OutOfMemory.IsMatch(l));
		clientLogCrash.Hits = list2.Skip(Math.Max(0, list2.Count - 6)).ToList();
		clientLogCrash.LastLines = list.Skip(Math.Max(0, list.Count - 12)).Select(GameCrashScrub.Line).ToList();
		return clientLogCrash;
	}

	public static List<string> RageRoots(IEnumerable<string>? hints = null)
	{
		List<string> list = new List<string>();
		string text = "CDEFGH";
		foreach (char value in text)
		{
			list.Add($"{value}:\\RAGEMP");
			list.Add($"{value}:\\Games\\GTA5RP\\RageMP");
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		if (!string.IsNullOrEmpty(folderPath))
		{
			list.Add(Path.Combine(folderPath, "RAGEMP"));
		}
		if (!string.IsNullOrEmpty(folderPath2))
		{
			list.Add(Path.Combine(folderPath2, "RAGEMP"));
		}
		if (hints != null)
		{
			list.AddRange(hints.Where((string h) => !string.IsNullOrEmpty(h)));
		}
		List<(string Path, Task<bool> Task)> list2 = (from g in list.Distinct(StringComparer.OrdinalIgnoreCase)
			select (Path: g, Task: Task.Run(() => Directory.Exists(g)))).ToList();
		DateTime dateTime = DateTime.UtcNow.AddSeconds(2.0);
		List<string> list3 = new List<string>();
		foreach (var item in list2)
		{
			TimeSpan timeSpan = dateTime - DateTime.UtcNow;
			if (timeSpan > TimeSpan.Zero && item.Task.Wait(timeSpan) && item.Task.Result)
			{
				list3.Add(item.Path);
			}
		}
		return list3;
	}

	public static string RageRootFromPath(string? value)
	{
		Match match = Regex.Match(value ?? "", "^(.*?[\\\\/]ragemp)(?:[\\\\/]|$)", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return "";
		}
		return match.Groups[1].Value;
	}

	public static List<ClientLogCrash> ReadRage(IEnumerable<string> roots, DateTime sinceUtc)
	{
		List<ClientLogCrash> list = new List<ClientLogCrash>();
		foreach (string root in roots)
		{
			string[] rageFolders = RageFolders;
			foreach (string text in rageFolders)
			{
				string path = Path.Combine(root, text);
				IEnumerable<FileInfo> enumerable;
				try
				{
					if (!Directory.Exists(path))
					{
						continue;
					}
					enumerable = (from f in new DirectoryInfo(path).EnumerateFiles()
						where (f.Extension.Equals(".log", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)) && f.LastWriteTimeUtc >= sinceUtc
						select f).Take(60).ToList();
					goto IL_0099;
				}
				catch
				{
				}
				continue;
				IL_0099:
				foreach (FileInfo item in enumerable)
				{
					try
					{
						ClientLogCrash clientLogCrash = ParseRageTail(Tail(item.FullName, 49152), item.LastWriteTimeUtc);
						clientLogCrash.File = Path.Combine(text, item.Name);
						list.Add(clientLogCrash);
					}
					catch
					{
					}
				}
			}
		}
		return list.OrderByDescending((ClientLogCrash f) => f.ModifiedUtc).Take(12).ToList();
	}
}
