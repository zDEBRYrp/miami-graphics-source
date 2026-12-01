using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Gunsmith;

namespace MiamiGraphics.Core.Services.TracerPreview;

public static class TracerPackBuilder
{
	public sealed class Pack
	{
		public string Hash = "";

		public byte[] Json = Array.Empty<byte>();

		public Dictionary<string, object?> Body = new Dictionary<string, object>();

		public bool Gated;

		public bool None;

		public bool CoreUnparsed;

		public Dictionary<string, byte[]> Textures = new Dictionary<string, byte[]>(StringComparer.Ordinal);

		public HashSet<string> KnownTextures = new HashSet<string>(StringComparer.Ordinal);

		public List<string> Notes = new List<string>();
	}

	public sealed class Result
	{
		public Pack?[] Packs = new Pack[3];

		public string[] Sources = new string[3];

		public bool Unreadable;

		public List<string> Notes = new List<string>();
	}

	public static readonly (string Weapon, string Meta, string? Default)[] Weapons = new (string, string, string)[7]
	{
		("rifle", "WEAPON_SPECIALCARBINE_MK2", "bullet_tracer"),
		("combatmg_mk2", "WEAPON_COMBATMG_MK2", "bullet_tracer_mg"),
		("heavyshotgun", "WEAPON_HEAVYSHOTGUN", null),
		("precisionrifle", "WEAPON_PRECISIONRIFLE", "bullet_tracer"),
		("marksman_mk2", "WEAPON_MARKSMANRIFLE_MK2", "bullet_tracer"),
		("heavysniper", "WEAPON_HEAVYSNIPER", "bullet_tracer"),
		("heavysniper_mk2", "WEAPON_HEAVYSNIPER_MK2", "bullet_tracer")
	};

	public const string VanillaClipPath = "common/data/effects/ptxclipregions.dat";

	private const double OwnShotDist = 2.5;

	public static string VanillaCorePath(int quality)
	{
		return TracerCoreResolver.QualityArchives[quality] + "/core.ypt";
	}

	public static Result Build(string workDir, Func<string, byte[]?> vanilla, IDictionary<string, Pack>? packCache = null, IReadOnlyDictionary<string, string>? texNames = null)
	{
		string text = Path.Combine(workDir, "patch_files");
		string text2 = Path.Combine(workDir, "manifest.json");
		if (!Directory.Exists(text) || !File.Exists(text2))
		{
			throw new InvalidOperationException("нет разбора версии (patch_files, manifest.json): " + workDir);
		}
		DirectoryPatchSource patch = new DirectoryPatchSource(text);
		string text3 = Path.Combine(workDir, "components", "tracers");
		DirectoryPatchSource tracersComponent = (Directory.Exists(text3) ? new DirectoryPatchSource(text3) : null);
		Dictionary<string, string> actions = TracerCoreResolver.ReadActions(text2);
		return Build(patch, actions, tracersComponent, vanilla, packCache, texNames);
	}

	public static Result Build(ITracerPatchSource patch, IReadOnlyDictionary<string, string> actions, ITracerPatchSource? tracersComponent, Func<string, byte[]?> vanilla, IDictionary<string, Pack>? packCache = null, IReadOnlyDictionary<string, string>? texNames = null)
	{
		Result result = new Result();
		TracerCoreResolver tracerCoreResolver = TracerCoreResolver.Resolve(patch, actions, tracersComponent);
		Array.Copy(tracerCoreResolver.Sources, result.Sources, 3);
		result.Unreadable = tracerCoreResolver.Unreadable;
		if (tracerCoreResolver.Overlays.Count > 0)
		{
			result.Notes.Add("overlay: " + string.Join(", ", tracerCoreResolver.Overlays));
		}
		if (tracerCoreResolver.Unreadable)
		{
			result.Notes.Add("ptfx*.rpf патча не RPF7 - какое ядро у версии в игре, не узнать");
			return result;
		}
		byte[] clip = tracerCoreResolver.Clip ?? vanilla("common/data/effects/ptxclipregions.dat") ?? throw new InvalidOperationException("нет ванильной ptxclipregions.dat (чистый update.rpf / common.rpf)");
		result.Notes.Add("clip: " + ((tracerCoreResolver.Clip != null) ? "patch" : "vanilla") + $", TracerFx в метах: {tracerCoreResolver.TracerFx.Count}");
		if (packCache == null)
		{
			packCache = new Dictionary<string, Pack>(StringComparer.Ordinal);
		}
		for (int i = 0; i < 3; i++)
		{
			byte[] coreYpt = tracerCoreResolver.Cores[i] ?? vanilla(VanillaCorePath(tracerCoreResolver.VanillaQuality[i])) ?? throw new InvalidOperationException("нет ванильного ядра " + VanillaCorePath(tracerCoreResolver.VanillaQuality[i]));
			result.Packs[i] = BuildPack(coreYpt, clip, tracerCoreResolver.TracerFx, packCache, texNames);
		}
		return result;
	}

	private static string Sha1(byte[] b)
	{
		return Convert.ToHexString(SHA1.HashData(b)).ToLowerInvariant();
	}

	public static Pack BuildPack(byte[] coreYpt, byte[] clip, IReadOnlyDictionary<string, string> tracerFx, IDictionary<string, Pack>? cache = null, IReadOnlyDictionary<string, string>? texNames = null, IEnumerable<string>? extraEffects = null)
	{
		List<string> list = (extraEffects ?? Array.Empty<string>()).Where((string e) => !string.IsNullOrEmpty(e)).Distinct(StringComparer.Ordinal).OrderBy((string e) => e, StringComparer.Ordinal)
			.ToList();
		List<(string, string)> list2 = new List<(string, string)>();
		(string, string, string)[] weapons = Weapons;
		for (int num = 0; num < weapons.Length; num++)
		{
			(string, string, string) tuple = weapons[num];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			string text = (tracerFx.TryGetValue(item2, out string value) ? value : item3);
			list2.Add((item, string.IsNullOrEmpty(text) ? null : text));
		}
		string key = Sha1(coreYpt) + "|" + Sha1(clip) + "|" + string.Join(",", list2.Select(((string W, string E) x) => x.W + "=" + x.E)) + ((list.Count > 0) ? ("|+" + string.Join(",", list)) : "");
		if (cache != null && cache.TryGetValue(key, out Pack value2))
		{
			return value2;
		}
		Pack pack = new Pack();
		TracerEffectExport tracerEffectExport = null;
		try
		{
			tracerEffectExport = new TracerEffectExport(coreYpt);
		}
		catch (Exception ex)
		{
			pack.CoreUnparsed = true;
			pack.Notes.Add("ядро не разобралось (" + ex.Message.Split('\n')[0].Trim() + ") - эффектов нет");
		}
		HashSet<string> hashSet = tracerEffectExport?.EffectNames ?? new HashSet<string>(StringComparer.Ordinal);
		Dictionary<string, TracerClipRegions.Grid> grids = TracerClipRegions.Load(clip);
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
		List<string> list3 = new List<string>();
		foreach (var item6 in list2)
		{
			string item4 = item6.Item1;
			string item5 = item6.Item2;
			dictionary[item4] = ((item5 != null && hashSet.Contains(item5)) ? item5 : null);
			if (item5 != null && !hashSet.Contains(item5))
			{
				list3.Add(item4 + ": " + item5);
			}
		}
		if (list3.Count > 0)
		{
			pack.Notes.Add("нет в ядре: " + string.Join(", ", list3));
		}
		Dictionary<string, object?> effects = new Dictionary<string, object>(StringComparer.Ordinal);
		Dictionary<string, object> dictionary2 = new Dictionary<string, object>(StringComparer.Ordinal);
		Dictionary<string, int> alpha = new Dictionary<string, int>(StringComparer.Ordinal);
		Dictionary<string, (string, byte[], int)?> dictionary3 = new Dictionary<string, (string, byte[], int)?>(StringComparer.Ordinal);
		foreach (string item7 in dictionary.Values.OfType<string>().Concat(list.Where(hashSet.Contains)).Distinct()
			.OrderBy((string x) => x, StringComparer.Ordinal))
		{
			HashSet<string> usedTextures = new HashSet<string>(StringComparer.Ordinal);
			Dictionary<string, object> dictionary4 = tracerEffectExport.Export(item7, grids, usedTextures, pack.Notes);
			foreach (Dictionary<string, object> item8 in ((List<object>)dictionary4["emitters"]).Cast<Dictionary<string, object>>())
			{
				string text2 = ((item8["texture"] as string) ?? "").ToLowerInvariant();
				if (text2.Length == 0 || dictionary2.ContainsKey(text2))
				{
					continue;
				}
				if (!dictionary3.TryGetValue(text2, out var value3))
				{
					Texture texture = tracerEffectExport.TextureByName(text2);
					value3 = (dictionary3[text2] = ((texture != null) ? DecodeTexture(texture) : (((string, byte[], int)?)null)));
					if (!value3.HasValue)
					{
						pack.Notes.Add("текстура не прочиталась: " + text2);
					}
				}
				if (!value3.HasValue)
				{
					continue;
				}
				(string, byte[], int) valueOrDefault = value3.GetValueOrDefault();
				string value4 = null;
				int num2;
				string text3;
				if (texNames != null)
				{
					num2 = (texNames.TryGetValue(valueOrDefault.Item1, out value4) ? 1 : 0);
					if (num2 != 0)
					{
						text3 = value4;
						goto IL_0461;
					}
				}
				else
				{
					num2 = 0;
				}
				(text3, _, _) = valueOrDefault;
				goto IL_0461;
				IL_0461:
				string text4 = (string)(dictionary2[text2] = text3);
				alpha[text2] = valueOrDefault.Item3;
				pack.Textures[text4] = valueOrDefault.Item2;
				if (num2 != 0)
				{
					pack.KnownTextures.Add(text4);
				}
			}
			effects[item7] = dictionary4;
		}
		List<object> list4 = effects.Keys.Where((string e) => Gated((Dictionary<string, object>)effects[e], TexAlpha)).OrderBy((string x) => x, StringComparer.Ordinal).Cast<object>()
			.ToList();
		List<object> hidden = (from kv in dictionary
			where kv.Value is string eff && Invisible(eff)
			select kv.Key).OrderBy((string x) => x, StringComparer.Ordinal).Cast<object>().ToList();
		pack.Body = new Dictionary<string, object>(StringComparer.Ordinal)
		{
			["v"] = 1L,
			["weapons"] = dictionary,
			["effects"] = effects,
			["tex"] = dictionary2,
			["hidden"] = hidden,
			["gatedFx"] = list4
		};
		pack.Json = PyJson.Dumps(pack.Body);
		pack.Hash = Sha1(pack.Json).Substring(0, 16);
		pack.Gated = list4.Count > 0;
		pack.None = dictionary.All((KeyValuePair<string, object> kv) => kv.Value == null || hidden.Contains(kv.Key));
		if (cache != null)
		{
			cache[key] = pack;
		}
		return pack;
		bool Invisible(string eff)
		{
			Dictionary<string, object> p = (Dictionary<string, object>)effects[eff];
			double ne = NearEvo(p);
			return !Emitters(p).Any((Dictionary<string, object> em) => EmitterVisible(em, ne, TexAlpha(em)) || EmitterVisible(em, 1.0, TexAlpha(em)));
		}
		int TexAlpha(Dictionary<string, object?> em)
		{
			string text6 = ((em["texture"] as string) ?? "").ToLowerInvariant();
			if (text6.Length <= 0 || !alpha.TryGetValue(text6, out var value5))
			{
				return 0;
			}
			return value5;
		}
	}

	public static (string Hash, byte[] Json) Rehash(Dictionary<string, object?> body, IReadOnlyDictionary<string, string> texSha)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, object> item in (Dictionary<string, object>)body["tex"])
		{
			dictionary[item.Key] = (texSha.TryGetValue(item.Key, out string value) ? value : item.Value);
		}
		byte[] array = PyJson.Dumps(new Dictionary<string, object>(body, StringComparer.Ordinal) { ["tex"] = dictionary });
		return (Hash: Sha1(array).Substring(0, 16), Json: array);
	}

	public static (string PixelSha, byte[] Png, int Alpha)? DecodeTexture(Texture t)
	{
		try
		{
			int num = t.Width;
			int num2 = t.Height;
			byte[] array = TracerTextureDecode.Decode(t);
			if (array == null)
			{
				try
				{
					array = DDSIO.GetPixels(t, 0);
				}
				catch
				{
				}
			}
			int num3 = 0;
			long num4 = (long)num * (long)num2 * 4;
			byte[] item;
			if (array != null && num > 0 && num2 > 0 && num4 <= int.MaxValue && array.Length >= num4)
			{
				int num5 = (int)num4;
				if (array.Length != num5)
				{
					array = array[..num5];
				}
				if (t.Format == TextureFormat.D3DFMT_L8)
				{
					for (int i = 0; i < num5; i += 4)
					{
						byte b = array[i + 2];
						array[i] = (array[i + 1] = b);
					}
				}
				for (int j = 3; j < num5; j += 4)
				{
					if (array[j] > num3)
					{
						num3 = array[j];
					}
				}
				item = TracerPng.Encode(array, num, num2);
			}
			else
			{
				(byte[] Bgra, int W, int H) tuple = TracerPng.Decode(TextureCodec.ToPng(t));
				byte[] item2 = tuple.Bgra;
				int item3 = tuple.W;
				int item4 = tuple.H;
				array = item2;
				num = item3;
				num2 = item4;
				for (int k = 3; k < item2.Length; k += 4)
				{
					if (item2[k] > num3)
					{
						num3 = item2[k];
					}
				}
				item = TracerPng.Encode(item2, item3, item4);
			}
			return (PixelSha(array, num, num2), item, num3);
		}
		catch
		{
			return null;
		}
	}

	public static string PixelSha(byte[] bgra, int w, int h)
	{
		byte[] bytes = Encoding.ASCII.GetBytes($"RGBA8 {w}x{h}\n");
		byte[] array = new byte[checked(bytes.Length + w * h * 4)];
		Buffer.BlockCopy(bytes, 0, array, 0, bytes.Length);
		int num = 0;
		int num2 = bytes.Length;
		while (num < w * h * 4)
		{
			array[num2] = bgra[num + 2];
			array[num2 + 1] = bgra[num + 1];
			array[num2 + 2] = bgra[num];
			array[num2 + 3] = bgra[num + 3];
			num += 4;
			num2 += 4;
		}
		return Sha1(array);
	}

	private static IEnumerable<Dictionary<string, object?>> Emitters(Dictionary<string, object?> p)
	{
		return ((List<object>)p["emitters"]).Cast<Dictionary<string, object>>();
	}

	private static double? Num(object? o)
	{
		if (!(o is double value))
		{
			if (!(o is long num))
			{
				if (o is int num2)
				{
					return num2;
				}
				return null;
			}
			return num;
		}
		return value;
	}

	private static double OrZero(object? o)
	{
		return Num(o).GetValueOrDefault();
	}

	private static double[]? KeyAt(object? keysObj, double t)
	{
		if (!(keysObj is List<object> { Count: not 0 } list))
		{
			return null;
		}
		double[] array = (double[])list[0];
		if (list.Count == 1 || t <= array[0])
		{
			return array[1..];
		}
		for (int i = 1; i < list.Count; i++)
		{
			double[] array2 = (double[])list[i - 1];
			double[] array3 = (double[])list[i];
			if (t <= array3[0])
			{
				double num = (t - array2[0]) / Math.Max(1E-06, array3[0] - array2[0]);
				return new double[4]
				{
					array2[1] + (array3[1] - array2[1]) * num,
					array2[2] + (array3[2] - array2[2]) * num,
					array2[3] + (array3[3] - array2[3]) * num,
					array2[4] + (array3[4] - array2[4]) * num
				};
			}
		}
		return ((double[])list[list.Count - 1])[1..];
	}

	private static double EvolveAt(Dictionary<string, object?> em, string prop, double evo, double bas, int comp, double t, bool percent)
	{
		double num = bas;
		if (em.TryGetValue("evolved", out object value) && value is List<object> source)
		{
			foreach (Dictionary<string, object> item in source.Cast<Dictionary<string, object>>())
			{
				if (item["prop"] as string != prop)
				{
					continue;
				}
				object obj = item["lod"];
				if (obj is bool && (bool)obj)
				{
					double[] array = KeyAt(item["keys"], t);
					if (array != null)
					{
						double num2 = (percent ? (array[comp] / 100.0) : array[comp]);
						num = ((item["blend"] is long num3 && num3 == 1) ? (num + (num2 - num) * evo) : (num * num2 * evo));
					}
				}
			}
		}
		return num;
	}

	private static bool EmitterVisible(Dictionary<string, object?> em, double evo, int texAlpha)
	{
		if (texAlpha <= 0)
		{
			return false;
		}
		Dictionary<string, object> dictionary = (Dictionary<string, object>)em["props"];
		double[] array = KeyAt(dictionary.GetValueOrDefault("spawnRateOverTime"), 0.0) ?? new double[2] { 1.0, 1.0 };
		if (EvolveAt(em, "spawnRateOverTime", evo, Math.Max(array[0], array[1]), 0, evo, percent: false) <= 0.0)
		{
			return false;
		}
		double[] array2 = KeyAt(dictionary.GetValueOrDefault("sizeScalar"), 0.0) ?? new double[2] { 100.0, 100.0 };
		if (Math.Max(EvolveAt(em, "sizeScalar", evo, array2[0] / 100.0, 0, evo, percent: true), EvolveAt(em, "sizeScalar", evo, array2[1] / 100.0, 1, evo, percent: true)) <= 0.0)
		{
			return false;
		}
		if (!(((Dictionary<string, object>)em["behaviours"]).GetValueOrDefault("colour") is Dictionary<string, object> { Count: not 0 } dictionary2))
		{
			return true;
		}
		double[] array3 = new double[5] { 0.0, 0.25, 0.5, 0.75, 1.0 };
		foreach (double t in array3)
		{
			double num = EvolveAt(em, "rgbaMin", evo, (KeyAt(dictionary2.GetValueOrDefault("min"), t) ?? new double[4] { 1.0, 1.0, 1.0, 1.0 })[3], 3, t, percent: false);
			object valueOrDefault = dictionary2.GetValueOrDefault("maxEnable");
			double val = ((valueOrDefault is bool && (bool)valueOrDefault) ? EvolveAt(em, "rgbaMax", evo, (KeyAt(dictionary2.GetValueOrDefault("max"), t) ?? new double[4] { 0.0, 0.0, 0.0, num })[3], 3, t, percent: false) : num);
			if (Math.Max(num, val) > 0.01)
			{
				return true;
			}
		}
		return false;
	}

	private static double NearEvo(Dictionary<string, object?> p)
	{
		double num = OrZero(p.GetValueOrDefault("lodMin"));
		double num2 = OrZero(p.GetValueOrDefault("lodMax"));
		if (num2 <= num + 0.0001)
		{
			if (!(2.5 >= num2))
			{
				return 0.0;
			}
			return 1.0;
		}
		return Math.Min(1.0, Math.Max(0.0, (2.5 - num) / (num2 - num)));
	}

	private static bool Gated(Dictionary<string, object?> p, Func<Dictionary<string, object?>, int> texAlpha)
	{
		if (OrZero(p.GetValueOrDefault("lodMax")) <= 0.051)
		{
			return false;
		}
		List<Dictionary<string, object>> source = (from em in Emitters(p)
			where !((em["particle"] as string) ?? "").ToLowerInvariant().Contains("smoke")
			select em).ToList();
		double ne = NearEvo(p);
		if (!source.Any((Dictionary<string, object> em) => EmitterVisible(em, ne, texAlpha(em))))
		{
			return source.Any((Dictionary<string, object> em) => EmitterVisible(em, 1.0, texAlpha(em)));
		}
		return false;
	}
}
