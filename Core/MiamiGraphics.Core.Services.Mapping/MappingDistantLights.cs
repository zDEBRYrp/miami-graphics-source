using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RageLib.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingDistantLights
{
	public sealed record Target(double R, double G, double B, bool HasColor, double Brightness)
	{
		public bool IsEmpty
		{
			get
			{
				if (!HasColor)
				{
					return Math.Abs(Brightness - 1.0) < 0.001;
				}
				return false;
			}
		}
	}

	public sealed class State
	{
		public List<PatchedLine> Lines { get; set; } = new List<PatchedLine>();

		[JsonIgnore]
		public bool IsEmpty => Lines.Count == 0;
	}

	public sealed class PatchedLine
	{
		public string Key { get; set; } = "";

		public int Nth { get; set; }

		public string Original { get; set; } = "";

		public string Ours { get; set; } = "";
	}

	public sealed class Result
	{
		public State State { get; } = new State();

		public int Changed { get; set; }

		public int Restored { get; set; }

		public bool Written { get; set; }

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

	public const string TargetPath = "common/data/visualsettings.dat";

	public const string RedKey = "distantlights.streetlight.color.red";

	public const string GreenKey = "distantlights.streetlight.color.green";

	public const string BlueKey = "distantlights.streetlight.color.blue";

	public const string IntensityKey = "distantlights.streetlight.HDRIntensity";

	public static readonly IReadOnlyDictionary<string, int> Poles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
	{
		["prop_streetlight_01"] = 2794,
		["prop_streetlight_01b"] = 1115,
		["prop_streetlight_02"] = 26,
		["prop_streetlight_03"] = 2183,
		["prop_streetlight_03b"] = 365,
		["prop_streetlight_03c"] = 1006,
		["prop_streetlight_03d"] = 253,
		["prop_streetlight_03e"] = 63,
		["prop_streetlight_04"] = 531,
		["prop_streetlight_05"] = 194,
		["prop_streetlight_05_b"] = 270,
		["prop_streetlight_06"] = 114,
		["prop_streetlight_07a"] = 135,
		["prop_streetlight_07b"] = 102,
		["prop_streetlight_08"] = 494,
		["prop_streetlight_09"] = 869,
		["prop_streetlight_10"] = 198,
		["prop_streetlight_11a"] = 545,
		["prop_streetlight_11b"] = 622,
		["prop_streetlight_11c"] = 401,
		["prop_streetlight_12a"] = 142,
		["prop_streetlight_12b"] = 86,
		["prop_streetlight_14a"] = 227,
		["prop_streetlight_15a"] = 97,
		["prop_streetlight_16a"] = 21
	};

	private static readonly Regex LineRx = new Regex("^(?<lead>\\s*)(?<key>[A-Za-z0-9_.]+)(?<sep>\\s+)(?<num>[-+]?\\d*\\.?\\d+(?:[eE][-+]?\\d+)?)(?<tail>.*)$", RegexOptions.Compiled);

	public static Target? Choose(IReadOnlyDictionary<(string Model, int Index), MappingLodLights.Lamp> lamps, bool distantOff = false)
	{
		if (distantOff)
		{
			return new Target(0.0, 0.0, 0.0, HasColor: false, 0.0);
		}
		if (lamps.Count == 0)
		{
			return null;
		}
		Dictionary<string, int> dictionary = MappingLodLights.Vanilla.GroupBy((MappingLodLights.VanillaLight v) => v.Model, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, MappingLodLights.VanillaLight> g) => g.Key, (IGrouping<string, MappingLodLights.VanillaLight> g) => g.Count(), StringComparer.OrdinalIgnoreCase);
		double num = 0.0;
		double num2 = 0.0;
		Dictionary<(byte, byte, byte), double> dictionary2 = new Dictionary<(byte, byte, byte), double>();
		MappingLodLights.VanillaLight[] vanilla = MappingLodLights.Vanilla;
		foreach (MappingLodLights.VanillaLight vanillaLight in vanilla)
		{
			double num4 = (double)Poles.GetValueOrDefault(vanillaLight.Model) / (double)dictionary[vanillaLight.Model];
			if (num4 <= 0.0)
			{
				continue;
			}
			num += num4;
			if (!lamps.TryGetValue((vanillaLight.Model, vanillaLight.Index), out var value))
			{
				num2 += num4;
				continue;
			}
			num2 += num4 * (double)((vanillaLight.Intensity > 0f) ? (value.Intensity / vanillaLight.Intensity) : 1f);
			if ((Math.Abs(value.R - vanillaLight.R) > 2 || Math.Abs(value.G - vanillaLight.G) > 2 || Math.Abs(value.B - vanillaLight.B) > 2) && value.Intensity > 0f)
			{
				dictionary2[(value.R, value.G, value.B)] = dictionary2.GetValueOrDefault((value.R, value.G, value.B)) + num4;
			}
		}
		if (num <= 0.0)
		{
			return null;
		}
		KeyValuePair<(byte, byte, byte), double> keyValuePair = dictionary2.OrderByDescending((KeyValuePair<(byte R, byte G, byte B), double> kv) => kv.Value).FirstOrDefault();
		bool flag = dictionary2.Count > 0 && keyValuePair.Value > num / 2.0;
		Target target = new Target(flag ? ((double)(int)keyValuePair.Key.Item1 / 255.0) : 0.0, flag ? ((double)(int)keyValuePair.Key.Item2 / 255.0) : 0.0, flag ? ((double)(int)keyValuePair.Key.Item3 / 255.0) : 0.0, flag, Math.Clamp(num2 / num, 0.0, 16.0));
		if (!target.IsEmpty)
		{
			return target;
		}
		return null;
	}

	public static Result Apply(IArchiveDirectory root, Target? target, State? previous, Action<string>? log = null)
	{
		Result result = new Result();
		if (target == null && previous == null)
		{
			return result;
		}
		if (!(MappingLodLightsInstall.FindPlain(root, "common/data/visualsettings.dat") is IArchiveBinaryFile archiveBinaryFile))
		{
			result.Notes.Add("в update.rpf нет common/data/visualsettings.dat - точки вдали как в игре");
			return result;
		}
		string text = Encoding.Latin1.GetString(ZalazyService.ReadEntryDecoded(archiveBinaryFile));
		string text2 = ApplyToText(text, target, previous, result);
		if (text2 != text)
		{
			MappingLodLightsInstall.ImportRaw(archiveBinaryFile, Encoding.Latin1.GetBytes(text2));
			result.Written = true;
		}
		log?.Invoke($"[distantlights] строк поставлено {result.Changed}, возвращено {result.Restored}{(result.Written ? "" : ", файл как был")}");
		return result;
	}

	public static byte[] OverWholeFile(byte[] file, Target? target, State? previous, Result res)
	{
		if (target == null && previous == null)
		{
			return file;
		}
		string text = Encoding.Latin1.GetString(file);
		string text2 = ApplyToText(text, target, previous, res);
		if (text2 == text)
		{
			return file;
		}
		res.Written = true;
		return Encoding.Latin1.GetBytes(text2);
	}

	public static byte[] WithoutOurs(byte[] live, State? journal)
	{
		if (journal != null)
		{
			return OverWholeFile(live, null, journal, new Result());
		}
		return live;
	}

	public static string ApplyToText(string text, Target? target, State? previous, Result res)
	{
		string[] lines = text.Split('\n');
		foreach (PatchedLine item3 in previous?.Lines ?? new List<PatchedLine>())
		{
			List<int> list = Find(item3.Key);
			if (item3.Nth < list.Count && !(Body(list[item3.Nth]) != item3.Ours))
			{
				SetBody(list[item3.Nth], item3.Original);
				res.Restored++;
			}
		}
		if (target != null)
		{
			List<(string, Func<double, double>)> list2 = new List<(string, Func<double, double>)>();
			if (target.HasColor)
			{
				list2.Add(("distantlights.streetlight.color.red", (double _) => target.R));
				list2.Add(("distantlights.streetlight.color.green", (double _) => target.G));
				list2.Add(("distantlights.streetlight.color.blue", (double _) => target.B));
			}
			if (Math.Abs(target.Brightness - 1.0) >= 0.001)
			{
				list2.Add(("distantlights.streetlight.HDRIntensity", (double v) => v * target.Brightness));
			}
			foreach (var item4 in list2)
			{
				string item = item4.Item1;
				Func<double, double> item2 = item4.Item2;
				List<int> list3 = Find(item);
				if (list3.Count == 0)
				{
					res.Notes.Add("в common/data/visualsettings.dat нет строки " + item);
					continue;
				}
				for (int num = 0; num < list3.Count; num++)
				{
					string text2 = Body(list3[num]);
					Match match = LineRx.Match(text2);
					if (double.TryParse(match.Groups["num"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
					{
						double num2 = Math.Round(item2(result), 4);
						if (!(Math.Abs(num2 - result) < 5E-05))
						{
							string text3 = match.Groups["lead"].Value + match.Groups["key"].Value + match.Groups["sep"].Value + Num(num2) + match.Groups["tail"].Value;
							res.State.Lines.Add(new PatchedLine
							{
								Key = item,
								Nth = num,
								Original = text2,
								Ours = text3
							});
							SetBody(list3[num], text3);
							res.Changed++;
						}
					}
				}
			}
		}
		return string.Join("\n", lines);
		string Body(int i)
		{
			if (!lines[i].EndsWith('\r'))
			{
				return lines[i];
			}
			string text4 = lines[i];
			return text4.Substring(0, text4.Length - 1);
		}
		List<int> Find(string key)
		{
			List<int> list4 = new List<int>();
			for (int i = 0; i < lines.Length; i++)
			{
				string text4 = Body(i);
				if (!text4.TrimStart().StartsWith('#'))
				{
					Match match2 = LineRx.Match(text4);
					if (match2.Success && match2.Groups["key"].Value.Equals(key, StringComparison.OrdinalIgnoreCase))
					{
						list4.Add(i);
					}
				}
			}
			return list4;
		}
		void SetBody(int i, string body)
		{
			lines[i] = body + (lines[i].EndsWith('\r') ? "\r" : "");
		}
	}

	private static string Num(double v)
	{
		if (v == 0.0)
		{
			v = 0.0;
		}
		return v.ToString("0.0###", CultureInfo.InvariantCulture);
	}
}
