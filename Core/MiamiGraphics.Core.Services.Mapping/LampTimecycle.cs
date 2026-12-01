using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.Sky;
using RageLib.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class LampTimecycle
{
	public sealed class State
	{
		public List<PatchedLine> Lines { get; set; } = new List<PatchedLine>();

		[JsonIgnore]
		public bool IsEmpty => Lines.Count == 0;
	}

	public sealed class PatchedLine
	{
		public string File { get; set; } = "";

		public string Var { get; set; } = "";

		public int Nth { get; set; }

		public string Original { get; set; } = "";

		public string Ours { get; set; } = "";
	}

	public sealed class Result
	{
		public State State { get; } = new State();

		public int Changed { get; set; }

		public int Restored { get; set; }

		public SortedSet<string> Files { get; } = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

		public List<string> Notes { get; } = new List<string>();
	}

	public sealed class Store
	{
		private readonly string _dir;

		private string StatePath => Path.Combine(_dir, "state.json");

		public Store(string dir)
		{
			_dir = dir;
		}

		public State? Load()
		{
			try
			{
				if (!File.Exists(StatePath))
				{
					return null;
				}
				State state = JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath));
				return (state == null || state.IsEmpty) ? null : state;
			}
			catch
			{
				return null;
			}
		}

		public void Save(Result r)
		{
			if (r.State.IsEmpty)
			{
				Clear();
				return;
			}
			Directory.CreateDirectory(_dir);
			string text = StatePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(r.State));
			File.Move(text, StatePath, overwrite: true);
		}

		public void Clear()
		{
			try
			{
				if (Directory.Exists(_dir))
				{
					Directory.Delete(_dir, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	public const string Dir = "common/data/timecycle/";

	public static readonly IReadOnlyList<string> Vars = new string[3] { "light_falloff_mult", "sprite_brightness", "sprite_size" };

	public static readonly IReadOnlyList<string> Weathers = TimecycleEditApplier.VanillaWeathers.Concat(new string[3] { "w_blizzard", "w_snow", "w_snowlight" }).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

	private const double Zero = 0.001;

	private static readonly Regex LineRx = new Regex("^(?<pre>\\s*<(?<var>[A-Za-z0-9_]+)>)(?<vals>[^<]*)(?<post></\\k<var>>.*)$", RegexOptions.Compiled);

	private static readonly Regex NumRx = new Regex("[-+]?\\d*\\.?\\d+(?:[eE][-+]?\\d+)?", RegexOptions.Compiled);

	public static IEnumerable<string> Paths => Weathers.Select((string w) => "common/data/timecycle/" + w + ".xml");

	public static bool IsWeatherPath(string path)
	{
		string text = path.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		if (text.StartsWith("common/data/timecycle/w_", StringComparison.Ordinal) && text.EndsWith(".xml", StringComparison.Ordinal))
		{
			return text.IndexOf('/', "common/data/timecycle/".Length) < 0;
		}
		return false;
	}

	public static Result Apply(IArchiveDirectory root, bool want, State? previous, Func<string, byte[]?>? vanilla)
	{
		Result result = new Result();
		if (!want && previous == null)
		{
			return result;
		}
		IArchiveDirectory archiveDirectory = FindDir(root, "common/data/timecycle/".TrimEnd('/'));
		if (archiveDirectory == null)
		{
			if (want)
			{
				result.Notes.Add("в update.rpf нет погод таймцикла - свет фонарей как у игры");
			}
			return result;
		}
		foreach (IArchiveBinaryFile item in archiveDirectory.GetFiles().OfType<IArchiveBinaryFile>().ToList())
		{
			string text = "common/data/timecycle/" + item.Name.ToLowerInvariant();
			if (IsWeatherPath(text))
			{
				byte[] bytes;
				try
				{
					bytes = ZalazyService.ReadEntryDecoded(item);
				}
				catch (Exception ex)
				{
					result.Notes.Add(text + " не прочитан - " + ex.Message);
					continue;
				}
				byte[] array = ApplyToFile(text, bytes, want, previous, vanilla, result);
				if (array != null)
				{
					MappingLodLightsInstall.ImportRaw(item, array);
				}
			}
		}
		return result;
	}

	public static Dictionary<string, byte[]> ApplyToFiles(IReadOnlyDictionary<string, byte[]> live, bool want, State? previous, Func<string, byte[]?>? vanilla, Result res)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (!want && previous == null)
		{
			return dictionary;
		}
		foreach (var (text2, bytes) in live)
		{
			string text3 = text2.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
			if (IsWeatherPath(text3))
			{
				byte[] array2 = ApplyToFile(text3, bytes, want, previous, vanilla, res);
				if (array2 != null)
				{
					dictionary[text3] = array2;
				}
			}
		}
		return dictionary;
	}

	public static byte[]? ApplyToFile(string path, byte[] bytes, bool want, State? previous, Func<string, byte[]?>? vanilla, Result res)
	{
		string text = Encoding.Latin1.GetString(bytes);
		string vanillaText = null;
		bool vanillaRead = false;
		string text2 = ApplyToText(path, text, want, previous, Vanilla, res);
		if (!(text2 == text))
		{
			return Encoding.Latin1.GetBytes(text2);
		}
		return null;
		string? Vanilla()
		{
			if (vanillaRead)
			{
				return vanillaText;
			}
			vanillaRead = true;
			try
			{
				byte[] array = vanilla?.Invoke(path);
				if (array != null)
				{
					vanillaText = Encoding.Latin1.GetString(array);
				}
			}
			catch
			{
			}
			return vanillaText;
		}
	}

	public static string ApplyToText(string path, string text, bool want, State? previous, Func<string?> vanilla, Result res)
	{
		string[] lines = text.Split('\n');
		Dictionary<string, List<int>> dictionary = Index(lines.Length, Body);
		foreach (PatchedLine item in previous?.Lines ?? new List<PatchedLine>())
		{
			if (item.File.Equals(path, StringComparison.OrdinalIgnoreCase) && dictionary.TryGetValue(item.Var, out var value) && item.Nth < value.Count && !(Body(value[item.Nth]) != item.Ours))
			{
				SetBody(value[item.Nth], item.Original);
				res.Restored++;
			}
		}
		if (!want)
		{
			return string.Join("\n", lines);
		}
		Dictionary<string, List<double[]>> dictionary2 = null;
		foreach (string var in Vars)
		{
			if (!dictionary.TryGetValue(var, out var value2))
			{
				continue;
			}
			for (int i = 0; i < value2.Count; i++)
			{
				string text2 = Body(value2[i]);
				Match match = LineRx.Match(text2);
				if (!match.Success)
				{
					continue;
				}
				string value3 = match.Groups["vals"].Value;
				MatchCollection matchCollection = NumRx.Matches(value3);
				if (!matchCollection.Cast<Match>().Any((Match x) =>
				{
					double? num6 = Parse(x.Value);
					if (num6.HasValue)
					{
						double valueOrDefault2 = num6.GetValueOrDefault();
						return Math.Abs(valueOrDefault2) < 0.001;
					}
					return false;
				}))
				{
					continue;
				}
				if (dictionary2 == null)
				{
					dictionary2 = ReadValues(vanilla());
				}
				double[] array = ((dictionary2.TryGetValue(var, out var value4) && i < value4.Count) ? value4[i] : null);
				StringBuilder stringBuilder = new StringBuilder();
				int num = 0;
				int num2 = 0;
				int num3 = 0;
				{
					IEnumerator enumerator3 = matchCollection.GetEnumerator();
					try
					{
						Match match2;
						for (; enumerator3.MoveNext(); num = match2.Index + match2.Length, num2++)
						{
							match2 = (Match)enumerator3.Current;
							stringBuilder.Append(value3, num, match2.Index - num);
							double num4 = ((array != null && num2 < array.Length) ? array[num2] : 1.0);
							double? num5 = Parse(match2.Value);
							if (num5.HasValue)
							{
								double valueOrDefault = num5.GetValueOrDefault();
								if (Math.Abs(valueOrDefault) < 0.001 && num4 >= 0.001)
								{
									stringBuilder.Append(num4.ToString("0.0000", CultureInfo.InvariantCulture));
									num3++;
									continue;
								}
							}
							stringBuilder.Append(match2.Value);
						}
					}
					finally
					{
						IDisposable disposable = enumerator3 as IDisposable;
						if (disposable != null)
						{
							disposable.Dispose();
						}
					}
				}
				stringBuilder.Append(value3, num, value3.Length - num);
				if (num3 != 0)
				{
					string text3 = match.Groups["pre"].Value + stringBuilder?.ToString() + match.Groups["post"].Value;
					res.State.Lines.Add(new PatchedLine
					{
						File = path,
						Var = var,
						Nth = i,
						Original = text2,
						Ours = text3
					});
					res.Files.Add(Path.GetFileNameWithoutExtension(path));
					SetBody(value2[i], text3);
					res.Changed++;
				}
			}
		}
		return string.Join("\n", lines);
		string Body(int num6)
		{
			if (!lines[num6].EndsWith('\r'))
			{
				return lines[num6];
			}
			string text4 = lines[num6];
			return text4.Substring(0, text4.Length - 1);
		}
		void SetBody(int num6, string body)
		{
			lines[num6] = body + (lines[num6].EndsWith('\r') ? "\r" : "");
		}
	}

	private static Dictionary<string, List<int>> Index(int count, Func<int, string> body)
	{
		Dictionary<string, List<int>> dictionary = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < count; i++)
		{
			Match match = LineRx.Match(body(i));
			if (!match.Success)
			{
				continue;
			}
			string value = match.Groups["var"].Value;
			if (Vars.Contains(value, StringComparer.OrdinalIgnoreCase))
			{
				if (!dictionary.TryGetValue(value, out var value2))
				{
					value2 = (dictionary[value] = new List<int>());
				}
				value2.Add(i);
			}
		}
		return dictionary;
	}

	private static Dictionary<string, List<double[]>> ReadValues(string? text)
	{
		Dictionary<string, List<double[]>> dictionary = new Dictionary<string, List<double[]>>(StringComparer.OrdinalIgnoreCase);
		if (text == null)
		{
			return dictionary;
		}
		string[] array = text.Split('\n');
		foreach (string text2 in array)
		{
			Match match = LineRx.Match(text2.TrimEnd('\r'));
			if (match.Success && Vars.Contains(match.Groups["var"].Value, StringComparer.OrdinalIgnoreCase))
			{
				double[] item = (from x in NumRx.Matches(match.Groups["vals"].Value)
					select Parse(x.Value) ?? 1.0).ToArray();
				string value = match.Groups["var"].Value;
				if (!dictionary.TryGetValue(value, out var value2))
				{
					value2 = (dictionary[value] = new List<double[]>());
				}
				value2.Add(item);
			}
		}
		return dictionary;
	}

	private static double? Parse(string s)
	{
		if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	private static IArchiveDirectory? FindDir(IArchiveDirectory root, string path)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in array)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory;
	}
}
