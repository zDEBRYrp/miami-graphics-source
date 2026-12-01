using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services.BloodPreview;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxFirePreview
{
	public sealed class Result
	{
		public JsonElement Fx { get; init; }

		public Dictionary<string, string> Tex { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

		public Dictionary<string, List<string>> Targets { get; init; } = new Dictionary<string, List<string>>(StringComparer.Ordinal);
	}

	public const int MaxTexture = 1024;

	private const int SpawnRounds = 3;

	public static Result Build(byte[] core, byte[]? clip, string? explosionFx, IReadOnlyCollection<string>? only = null)
	{
		return FxHudPrimary.TryFirePreview(core, clip, explosionFx, only) ?? BuildCSharp(core, clip, explosionFx, only);
	}

	public static Result BuildCSharp(byte[] core, byte[]? clip, string? explosionFx, IReadOnlyCollection<string>? only = null)
	{
		Dictionary<string, string> source = FxFireTargets.Resolve(explosionFx);
		Dictionary<string, List<string>> dictionary = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		foreach (FxFireTargetDef t in FxFireTargets.All)
		{
			if (only == null || only.Contains(t.Id))
			{
				dictionary[t.Id] = (from kv in source
					where kv.Value == t.Id
					select kv.Key).ToList();
			}
		}
		List<string> list = dictionary.Values.SelectMany((List<string> result) => result).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string n) => n, StringComparer.Ordinal)
			.ToList();
		HashSet<string> hashSet = FxYptXml.EffectNames(core);
		Dictionary<string, string> keepAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in list)
		{
			if (hashSet.Contains("mg_fire_k_" + item))
			{
				keepAlias["mg_fire_k_" + item] = item;
			}
		}
		List<string> list2 = list.Select((string n) => (!keepAlias.ContainsValue(n)) ? n : ("mg_fire_k_" + n)).ToList();
		SortedDictionary<string, PillowDds.Image> sortedDictionary = new SortedDictionary<string, PillowDds.Image>(StringComparer.Ordinal);
		BloodPackBuilder.Pack pack = new BloodPackBuilder.Pack();
		PyDict pyDict = BloodPackBuilder.ExportFx(core, clip, list2, sortedDictionary, pack);
		string key;
		object value;
		for (int num = 0; num < 3; num++)
		{
			HashSet<string> hashSet2 = new HashSet<string>(((PyDict)pyDict.Get("effects")).Keys, StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet3 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (KeyValuePair<string, object> item2 in (PyDict)pyDict.Get("particles"))
			{
				item2.Deconstruct(out key, out value);
				if (!(value is PyDict pyDict2))
				{
					continue;
				}
				string[] array = new string[2] { "EffectSpawnerAtRatio", "EffectSpawnerOnCollision" };
				foreach (string k in array)
				{
					if (pyDict2.Get(k) is PyDict pyDict3 && pyDict3.Get("EffectRule") is string { Length: >0 } text && !hashSet2.Contains(text))
					{
						hashSet3.Add(text);
					}
				}
			}
			if (hashSet3.Count == 0)
			{
				break;
			}
			list2 = list2.Concat(hashSet3).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			sortedDictionary = new SortedDictionary<string, PillowDds.Image>(StringComparer.Ordinal);
			pyDict = BloodPackBuilder.ExportFx(core, clip, list2, sortedDictionary, pack);
		}
		PyDict pyDict4 = (PyDict)pyDict.Get("effects");
		PyDict renamed = new PyDict();
		foreach (KeyValuePair<string, object> item3 in pyDict4)
		{
			item3.Deconstruct(out key, out value);
			string text2 = key;
			object v = value;
			renamed.Set(keepAlias.TryGetValue(text2, out string value2) ? value2 : text2, v);
		}
		pyDict.Set("effects", renamed);
		List<KeyValuePair<string, PillowDds.Image>> texList = sortedDictionary.ToList();
		string[] pngs = new string[texList.Count];
		Parallel.For(0, texList.Count, (int i) =>
		{
			PillowDds.Image image = texList[i].Value;
			while (image.Width > 1024 || image.Height > 1024)
			{
				image = Half(image);
			}
			pngs[i] = "data:image/png;base64," + Convert.ToBase64String(PillowDds.EncodePng(image));
		});
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
		for (int num3 = 0; num3 < texList.Count; num3++)
		{
			dictionary2[texList[num3].Key] = pngs[num3];
		}
		Dictionary<string, List<string>> dictionary3 = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		Dictionary<string, string[]> rows = FxFireTargets.ReadRows(explosionFx);
		foreach (KeyValuePair<string, List<string>> item4 in dictionary)
		{
			item4.Deconstruct(out key, out var value3);
			string text3 = key;
			List<string> source2 = value3;
			List<string> have = source2.Where((string n) => renamed.ContainsKey(n)).ToList();
			if (have.Count == 0)
			{
				continue;
			}
			FxFireTargetDef fxFireTargetDef = FxFireTargets.Get(text3);
			string main = fxFireTargetDef.Tags.Select((string tag) => (!rows.TryGetValue(tag, out string[] value4)) ? null : value4[0]).FirstOrDefault((string n) => n != null && have.Contains(n, StringComparer.OrdinalIgnoreCase)) ?? fxFireTargetDef.Effects.FirstOrDefault((string n) => have.Contains(n, StringComparer.OrdinalIgnoreCase));
			if (main != null)
			{
				have.RemoveAll((string n) => string.Equals(n, main, StringComparison.OrdinalIgnoreCase));
				have.Insert(0, main);
			}
			dictionary3[text3] = have;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(PyCompat.Json(pyDict, compact: true, ensureAscii: false));
		return new Result
		{
			Fx = jsonDocument.RootElement.Clone(),
			Tex = dictionary2,
			Targets = dictionary3
		};
	}

	private static PillowDds.Image Half(PillowDds.Image s)
	{
		int num = Math.Max(1, s.Width / 2);
		int num2 = Math.Max(1, s.Height / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num3 = Math.Min(s.Width - 1, j * 2);
					int num4 = Math.Min(s.Height - 1, i * 2);
					int num5 = Math.Min(s.Width - 1, num3 + 1);
					int num6 = Math.Min(s.Height - 1, num4 + 1);
					int num7 = s.Rgba[(num4 * s.Width + num3) * 4 + k] + s.Rgba[(num4 * s.Width + num5) * 4 + k] + s.Rgba[(num6 * s.Width + num3) * 4 + k] + s.Rgba[(num6 * s.Width + num5) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num7 + 2) / 4);
				}
			}
		}
		return new PillowDds.Image
		{
			Width = num,
			Height = num2,
			Rgba = array
		};
	}
}
