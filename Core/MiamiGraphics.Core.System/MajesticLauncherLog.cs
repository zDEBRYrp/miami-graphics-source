using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.System;

public static class MajesticLauncherLog
{
	private static readonly string LogsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "majestic-launcher", "logs");

	private const int TailBytes = 4194304;

	private const int FullBytes = 16777216;

	private const string LaunchMarker = "game.play: starting patcher";

	private static readonly Regex Ansi = new Regex("\\x1b\\[[0-9;]*m", RegexOptions.Compiled);

	private static readonly Regex Stamp = new Regex("^\\[(\\d{4}-\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d)(?:\\.\\d+)?\\]", RegexOptions.Multiline | RegexOptions.Compiled);

	private static readonly Regex ModSupportRx = new Regex("enableModSupport:\\s*(true|false)", RegexOptions.Compiled);

	private static readonly Regex ModEventRx = new Regex("^\\[(\\d{4}-\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d)(?:\\.\\d+)?\\][^\\r\\n]*mods: graphics (install|uninstall) ok \\{(?:[^}]*?)modId: '([^']+)'", RegexOptions.Multiline | RegexOptions.Compiled | RegexOptions.Singleline);

	private static readonly Regex PersistedRx = new Regex("^\\[(\\d{4}-\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d)(?:\\.\\d+)?\\][^\\r\\n]*game install persisted \\{[^}]*?\\bpath:\\s*(?:'((?:\\\\.|[^'\\\\\\r\\n])*)'|\"((?:\\\\.|[^\"\\\\\\r\\n])*)\")", RegexOptions.Multiline | RegexOptions.Compiled);

	private static readonly Regex JsEscape = new Regex("\\\\(.)", RegexOptions.Compiled);

	private const int PersistedTailBytes = 524288;

	public static MajesticLaunchInfo? ReadLastLaunch(string? logsDir = null)
	{
		string[] array = new string[2] { "main.log", "main.old.log" };
		foreach (string path in array)
		{
			string text = ReadTail(Path.Combine(logsDir ?? LogsDir, path));
			if (text != null)
			{
				MajesticLaunchInfo majesticLaunchInfo = ParseLastLaunch(text);
				if (majesticLaunchInfo != null)
				{
					return majesticLaunchInfo;
				}
			}
		}
		return null;
	}

	public static IReadOnlyList<MajesticGraphicsModEvent> ReadGraphicsModEvents(string? logsDir = null)
	{
		List<MajesticGraphicsModEvent> list = new List<MajesticGraphicsModEvent>();
		string[] array = new string[2] { "main.old.log", "main.log" };
		foreach (string path in array)
		{
			string text = ReadTail(Path.Combine(logsDir ?? LogsDir, path), 16777216);
			if (text != null)
			{
				list.AddRange(ParseGraphicsModEvents(text));
			}
		}
		return list.OrderBy((MajesticGraphicsModEvent e) => e.At).Distinct().ToList();
	}

	public static MajesticLaunchInfo? ParseLastLaunch(string text)
	{
		text = Ansi.Replace(text, "");
		int num = text.LastIndexOf("game.play: starting patcher", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		int num2 = text.LastIndexOf('\n', num) + 1;
		DateTime result = DateTime.MinValue;
		Match match = Stamp.Match(text, num2);
		if (match.Success && match.Index == num2)
		{
			DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out result);
		}
		string text2 = text.Substring(num);
		int num3 = text2.IndexOf("\n}", StringComparison.Ordinal);
		string input = ((num3 > 0) ? text2.Substring(0, num3) : text2.Substring(0, Math.Min(text2.Length, 4000)));
		Match match2 = ModSupportRx.Match(input);
		bool? modSupport = (match2.Success ? new bool?(match2.Groups[1].Value == "true") : ((bool?)null));
		return new MajesticLaunchInfo(result, modSupport, text2.Contains("MAJESTIC: Detected ReShade", StringComparison.Ordinal), text2.Contains("MAJESTIC: Injected ReShade", StringComparison.Ordinal));
	}

	public static MajesticGameInstallPersisted? ReadLastGameInstallPersisted(string? logsDir = null)
	{
		string text = ReadTail(Path.Combine(logsDir ?? LogsDir, "main.log"), 524288);
		if (text != null)
		{
			return ParseLastGameInstallPersisted(text);
		}
		return null;
	}

	public static MajesticGameInstallPersisted? ParseLastGameInstallPersisted(string text)
	{
		try
		{
			text = Ansi.Replace(text, "");
			MajesticGameInstallPersisted result = null;
			foreach (Match item in PersistedRx.Matches(text))
			{
				if (DateTime.TryParseExact(item.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var result2))
				{
					string input = (item.Groups[2].Success ? item.Groups[2].Value : item.Groups[3].Value);
					string text2 = JsEscape.Replace(input, "$1");
					if (!string.IsNullOrWhiteSpace(text2))
					{
						result = new MajesticGameInstallPersisted(result2, text2);
					}
				}
			}
			return result;
		}
		catch
		{
			return null;
		}
	}

	public static IEnumerable<MajesticGraphicsModEvent> ParseGraphicsModEvents(string text)
	{
		text = Ansi.Replace(text, "");
		foreach (Match item in ModEventRx.Matches(text))
		{
			if (DateTime.TryParseExact(item.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var result))
			{
				yield return new MajesticGraphicsModEvent(result, item.Groups[2].Value == "install", item.Groups[3].Value);
			}
		}
	}

	private static string? ReadTail(string path, int maxBytes = 4194304)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			int num = (int)Math.Min(fileStream.Length, maxBytes);
			if (fileStream.Length > num)
			{
				fileStream.Seek(-num, SeekOrigin.End);
			}
			byte[] array = new byte[num];
			int i;
			int num2;
			for (i = 0; i < num; i += num2)
			{
				num2 = fileStream.Read(array, i, num - i);
				if (num2 <= 0)
				{
					break;
				}
			}
			return Encoding.UTF8.GetString(array, 0, i);
		}
		catch
		{
			return null;
		}
	}
}
