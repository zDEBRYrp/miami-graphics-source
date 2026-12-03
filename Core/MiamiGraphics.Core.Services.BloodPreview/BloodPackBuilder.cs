using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace MiamiGraphics.Core.Services.BloodPreview;

public static class BloodPackBuilder
{
	public sealed class Part
	{
		public string? Id;

		public string? Entry;

		public string? Exit;

		public double? SizeEvo;
	}

	public sealed class Names
	{
		public Part Body = new Part();

		public Part Head = new Part();

		public List<string> Effects => (from n in new string[4] { Body.Entry, Body.Exit, Head.Entry, Head.Exit }
			where !string.IsNullOrEmpty(n)
			select (n)).Distinct(StringComparer.Ordinal).OrderBy((string n) => n, StringComparer.Ordinal).ToList();

		internal string Key => string.Join("|", new Part[2] { Body, Head }.Select((Part p) =>
		{
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(3, 4);
			defaultInterpolatedStringHandler.AppendFormatted(p.Id);
			defaultInterpolatedStringHandler.AppendLiteral("|");
			defaultInterpolatedStringHandler.AppendFormatted(p.Entry);
			defaultInterpolatedStringHandler.AppendLiteral("|");
			defaultInterpolatedStringHandler.AppendFormatted(p.Exit);
			defaultInterpolatedStringHandler.AppendLiteral("|");
			double? sizeEvo = p.SizeEvo;
			string value;
			if (sizeEvo.HasValue)
			{
				double valueOrDefault = sizeEvo.GetValueOrDefault();
				value = PyCompat.Repr(valueOrDefault);
			}
			else
			{
				value = "-";
			}
			defaultInterpolatedStringHandler.AppendFormatted(value);
			return defaultInterpolatedStringHandler.ToStringAndClear();
		}));
	}

	public sealed class Pack
	{
		public string Hash = "";

		public string ContentHash = "";

		public bool InCatalog;

		public byte[] Json = Array.Empty<byte>();

		public Dictionary<string, byte[]> Textures = new Dictionary<string, byte[]>(StringComparer.Ordinal);

		public bool None;

		public List<string> Missing = new List<string>();

		public List<string> TextureErrors = new List<string>();

		public string FxCompact = "";
	}

	public sealed class Result
	{
		public Pack?[] Packs = new Pack[3];

		public string?[] Errors = new string[3];

		public Names Names = new Names();

		public string BloodFx = "vanilla";

		public string[] CoreSources = new string[3];

		public List<string> Notes = new List<string>();
	}

	private sealed record FieldsRow(List<string> Fx, double? SizeEvo);

	private sealed class WorkDir
	{
		public readonly string Root;

		public readonly Dictionary<string, (string Type, string? Source)> Acts = new Dictionary<string, (string, string)>(StringComparer.Ordinal);

		private List<(string Rel, string Full)>? _files;

		private List<(string Rel, string Full)> Files
		{
			get
			{
				if (_files != null)
				{
					return _files;
				}
				_files = new List<(string, string)>();
				string text = Path.Combine(Root, "patch_files");
				if (Directory.Exists(text))
				{
					foreach (string item in Directory.EnumerateFiles(text, "*", SearchOption.AllDirectories))
					{
						_files.Add((Norm(Path.GetRelativePath(text, item)), item));
					}
				}
				return _files;
			}
		}

		public WorkDir(string root)
		{
			Root = root;
			string text = Path.Combine(root, "manifest.json");
			if (!File.Exists(text))
			{
				throw new FileNotFoundException("в рабочей папке версии нет manifest.json", text);
			}
			byte[] array = File.ReadAllBytes(text);
			using JsonDocument jsonDocument = JsonDocument.Parse(array.AsMemory((array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191) ? 3 : 0));
			if (!jsonDocument.RootElement.TryGetProperty("Actions", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return;
			}
			foreach (JsonElement item in value.EnumerateArray())
			{
				JsonElement a = item;
				Acts[Norm(S("TargetPath"))] = (S("Type") ?? "", S("SourcePath"));
				string? S(string n)
				{
					if (!a.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value2.GetString();
				}
			}
		}

		public bool Has(string target, params string[] types)
		{
			if (Acts.TryGetValue(target, out (string, string) value))
			{
				return Enumerable.Contains(types, value.Item1);
			}
			return false;
		}

		public string? Type(string target)
		{
			if (!Acts.TryGetValue(target, out (string, string) value))
			{
				return null;
			}
			return value.Item1;
		}

		public string? PatchPath(string target, bool anySuffix = false)
		{
			if (Acts.TryGetValue(target, out (string, string) value) && !string.IsNullOrEmpty(value.Item2))
			{
				string fullPath = Path.GetFullPath(Path.Combine(Root, value.Item2.Replace('\\', '/')));
				if (fullPath.StartsWith(Path.GetFullPath(Root), StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
				{
					return fullPath;
				}
			}
			return Files.FirstOrDefault(((string Rel, string Full) x) => x.Rel == target).Full ?? Files.FirstOrDefault(((string Rel, string Full) x) => x.Rel.EndsWith((anySuffix ? "" : "/") + target, StringComparison.Ordinal)).Full;
		}

		public byte[]? PatchFile(string target, bool anySuffix = false)
		{
			string text = PatchPath(target, anySuffix);
			if (text == null)
			{
				return null;
			}
			return File.ReadAllBytes(text);
		}

		public byte[]? LastPatchFileEndingWith(string suffix)
		{
			string item = Files.LastOrDefault(((string Rel, string Full) x) => x.Rel.EndsWith(suffix, StringComparison.Ordinal)).Full;
			if (item == null)
			{
				return null;
			}
			return File.ReadAllBytes(item);
		}
	}

	private sealed record Clip(BigInteger N, BigInteger M, List<object?> Regions);

	public static readonly string[] QualityArchives = new string[3] { "x64/patch/data/effects/ptfx_lo.rpf", "x64/patch/data/effects/ptfx.rpf", "x64/patch/data/effects/ptfx_hi.rpf" };

	public const string BloodFxPath = "common/data/effects/bloodfx.dat";

	public const string ClipRegionsPath = "common/data/effects/ptxclipregions.dat";

	private const int RifleAssaultColumn = 11;

	private static readonly Regex EnabledRx = new Regex("<Item>\\s*([^<>\\s]+\\.rpf)\\s*</Item>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex RpfItemRx = new Regex("<Item>\\s*<filename>([^<]+)</filename>(.*?)</Item>", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

	private static readonly Regex OverlayTrueRx = new Regex("<overlay\\s+value=\"true\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex DevicePrefixRx = new Regex("^[a-z0-9_]+:/", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex CoreNameRx = new Regex("core|effect|ptfx|fx|particle|tracer", RegexOptions.Compiled);

	private static readonly ConcurrentDictionary<string, Pack> PackCache = new ConcurrentDictionary<string, Pack>(StringComparer.Ordinal);

	public static string CorePath(int q)
	{
		return QualityArchives[q] + "/core.ypt";
	}

	public static Result Build(string workDir, Func<string, byte[]?> vanilla)
	{
		Result result = new Result();
		WorkDir workDir2 = new WorkDir(workDir);
		byte[] array = null;
		bool flag = workDir2.Acts.TryGetValue("common/data/effects/bloodfx.dat", out (string, string) value);
		if (flag)
		{
			string item = value.Item1;
			bool flag2 = ((item == "Replace" || item == "Import") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			array = workDir2.PatchFile("common/data/effects/bloodfx.dat", anySuffix: true);
			result.BloodFx = ((array != null) ? "patch" : "vanilla?");
		}
		if (array == null)
		{
			array = vanilla("common/data/effects/bloodfx.dat") ?? throw new InvalidOperationException("нет ванильного bloodfx.dat (чистый update.rpf)");
			if (result.BloodFx != "vanilla?")
			{
				result.BloodFx = "vanilla";
			}
		}
		result.Names = ReadNames(array);
		byte[] array2 = workDir2.LastPatchFileEndingWith("common/data/effects/ptxclipregions.dat");
		if (array2 == null && result.Names.Effects.Count > 0)
		{
			array2 = vanilla("common/data/effects/ptxclipregions.dat") ?? throw new InvalidOperationException("нет ванильного ptxclipregions.dat (чистый update.rpf)");
		}
		(byte[], string)[] array3 = ResolveCores(workDir2, vanilla, result.Notes);
		for (int i = 0; i < 3; i++)
		{
			result.CoreSources[i] = array3[i].Item2;
			if (array3[i].Item1 == null && result.Names.Effects.Count > 0 && array3[i].Item2.StartsWith("vanilla", StringComparison.Ordinal))
			{
				result.Errors[i] = "нет ванильного ядра (" + array3[i].Item2 + "): нужен чистый update.rpf - настройка админки или backup\\clean лаунчера";
				continue;
			}
			try
			{
				result.Packs[i] = BuildPack(array3[i].Item1, result.Names, array2);
			}
			catch (Exception ex)
			{
				result.Errors[i] = ex.Message;
			}
		}
		result.Notes.Insert(0, $"bloodfx: {result.BloodFx}; тело {result.Names.Body.Entry ?? "-"}/{result.Names.Body.Exit ?? "-"}, голова {result.Names.Head.Entry ?? "-"}/{result.Names.Head.Exit ?? "-"}");
		return result;
	}

	public static Pack?[] BuildVanilla(Func<string, byte[]?> vanilla, List<string>? notes = null)
	{
		Pack[] array = new Pack[3];
		byte[] array2 = vanilla("common/data/effects/bloodfx.dat");
		byte[] array3 = vanilla("common/data/effects/ptxclipregions.dat");
		if (array2 == null || array3 == null)
		{
			notes?.Add("ванильная кровь: нет bloodfx.dat/ptxclipregions.dat");
			return array;
		}
		Names names = ReadNames(array2);
		for (int i = 0; i < 3; i++)
		{
			try
			{
				array[i] = BuildPack(vanilla(CorePath(i)), names, array3);
			}
			catch (Exception ex)
			{
				notes?.Add($"ванильная кровь q{i}: {ex.Message}");
			}
		}
		return array;
	}

	public static Names ReadNames(byte[] bloodfx)
	{
		string s = Encoding.Latin1.GetString(bloodfx);
		Dictionary<string, Dictionary<string, List<string>>> dictionary = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.Ordinal);
		Dictionary<string, Dictionary<string, List<string>>> dictionary2 = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.Ordinal)
		{
			["ENTRY"] = new Dictionary<string, List<string>>(StringComparer.Ordinal),
			["EXIT"] = new Dictionary<string, List<string>>(StringComparer.Ordinal)
		};
		string text = null;
		foreach (string item3 in PyCompat.SplitLines(s))
		{
			string text2 = PyCompat.Strip(item3);
			if (text2.Length == 0 || text2[0] == '#')
			{
				continue;
			}
			List<string> list = PyCompat.Split(text2);
			string text3 = list[0];
			if (text3.StartsWith("BLOODFX_", StringComparison.Ordinal) && text3.EndsWith("_START", StringComparison.Ordinal))
			{
				text = PyCompat.Slice(text3, 8, -6);
			}
			else if (text3.StartsWith("BLOODFX_", StringComparison.Ordinal) && text3.EndsWith("_END", StringComparison.Ordinal))
			{
				text = null;
			}
			else
			{
				if (string.IsNullOrEmpty(text))
				{
					continue;
				}
				if (text.StartsWith("TABLE_", StringComparison.Ordinal))
				{
					string key = text.Substring(6);
					if (!dictionary.TryGetValue(key, out var value))
					{
						value = (dictionary[key] = new Dictionary<string, List<string>>(StringComparer.Ordinal));
					}
					value[list[0]] = list.Skip(1).ToList();
				}
				else if ((text == "ENTRY_INFO" || text == "EXIT_INFO") ? true : false)
				{
					dictionary2[text.Substring(0, text.Length - 5)][list[0]] = list;
				}
			}
		}
		Names names = new Names();
		(Part, string)[] array = new (Part, string)[2]
		{
			(names.Body, "SPINE3"),
			(names.Head, "HEAD")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(Part, string) tuple = array[i];
			Part item = tuple.Item1;
			string item2 = tuple.Item2;
			List<string> value2 = null;
			if (dictionary.TryGetValue("ALIVE", out var value3))
			{
				value3.TryGetValue(item2, out value2);
			}
			string text4 = ((value2 != null && value2.Count > 11) ? value2[11] : null);
			FieldsRow fieldsRow = Fields((text4 != null && dictionary2["ENTRY"].TryGetValue(text4, out var value4)) ? value4 : null);
			FieldsRow f = Fields((text4 != null && dictionary2["EXIT"].TryGetValue(text4, out var value5)) ? value5 : null);
			item.Id = text4;
			item.Entry = FxName(fieldsRow);
			item.Exit = FxName(f);
			item.SizeEvo = fieldsRow?.SizeEvo;
		}
		return names;
	}

	private static FieldsRow? Fields(List<string>? t)
	{
		if (t == null || t.Count == 0)
		{
			return null;
		}
		int num = -1;
		for (int i = 20; i < t.Count; i++)
		{
			if (!PyCompat.TryFloat(t[i], out var _))
			{
				num = i;
				break;
			}
		}
		if (num < 0)
		{
			return null;
		}
		List<string> fx = t.Skip(num).Take(4).ToList();
		double? sizeEvo = ((num + 4 < t.Count && PyCompat.TryFloat(t[num + 4], out var v2)) ? new double?(v2) : ((double?)null));
		return new FieldsRow(fx, sizeEvo);
	}

	private static string? FxName(FieldsRow? f)
	{
		if (!(f != null) || f.Fx.Count <= 0 || !(f.Fx[0] != "-"))
		{
			return null;
		}
		return f.Fx[0];
	}

	private static string Norm(string? p)
	{
		return (p ?? "").Replace('\\', '/').Trim('/').ToLowerInvariant();
	}

	private static List<string> OverlaysOf(string xml)
	{
		HashSet<string> hashSet = new HashSet<string>(from m in EnabledRx.Matches(xml)
			select Norm(m.Groups[1].Value), StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (Match item in RpfItemRx.Matches(xml))
		{
			string text = PyCompat.Strip(item.Groups[1].Value);
			string value = item.Groups[2].Value;
			if (value.Contains("RPF_FILE", StringComparison.Ordinal) && OverlayTrueRx.IsMatch(value) && hashSet.Contains(Norm(text)))
			{
				list.Add(Norm(DevicePrefixRx.Replace(text, "", 1).Replace("%PLATFORM%", "x64")));
			}
		}
		return list;
	}

	private static byte[]? CoreFromRpf(string rpfPath)
	{
		try
		{
			return PatchCustomizationSupport.TryExtractFirstMatchingFileBytes(rpfPath, "core.ypt");
		}
		catch
		{
			return null;
		}
	}

	private static (byte[]? Bytes, string Source)[] ResolveCores(WorkDir wd, Func<string, byte[]?> vanilla, List<string> notes)
	{
		(byte[], string)[] array = new (byte[], string)[3];
		byte[] array2 = null;
		string item = null;
		if (wd.Has("content.xml", "Replace", "Import"))
		{
			List<string> source = (from p in OverlaysOf(Encoding.UTF8.GetString(wd.PatchFile("content.xml") ?? Array.Empty<byte>()))
				where wd.Has(p, "Replace", "Import")
				select p).ToList();
			List<string> named = source.Where((string p) => CoreNameRx.IsMatch(p.Split('/')[^1])).ToList();
			List<string> list = source.Where((string p) => !named.Contains(p)).ToList();
			List<string>[] array3 = new List<string>[2] { named, list };
			for (int num = 0; num < array3.Length; num++)
			{
				foreach (string item3 in array3[num])
				{
					byte[] array4 = null;
					string path = Path.Combine(wd.Root, "components", "tracers", item3.Replace('/', Path.DirectorySeparatorChar), "core.ypt");
					if (File.Exists(path))
					{
						array4 = File.ReadAllBytes(path);
					}
					else
					{
						string text = wd.PatchPath(item3);
						if (text != null)
						{
							array4 = CoreFromRpf(text);
						}
					}
					if (array4 != null)
					{
						array2 = array4;
						item = "overlay " + item3;
					}
				}
				if (array2 != null)
				{
					break;
				}
			}
		}
		if (array2 != null)
		{
			for (int num2 = 0; num2 < 3; num2++)
			{
				array[num2] = (array2, item);
			}
			return array;
		}
		for (int num3 = 0; num3 < 3; num3++)
		{
			string text2 = QualityArchives[num3];
			int num4 = num3;
			if (wd.Type(text2) == "Delete" && num3 != 1)
			{
				text2 = QualityArchives[1];
				num4 = 1;
			}
			string text3 = text2 + "/core.ypt";
			byte[] array5 = null;
			string item2 = "";
			bool flag = false;
			if (wd.Has(text3, "Replace", "Import"))
			{
				array5 = wd.PatchFile(text3);
				item2 = "patch " + text3;
			}
			else if (wd.Has(text2, "Replace", "Import"))
			{
				string text4 = wd.PatchPath(text2);
				array5 = ((text4 != null) ? CoreFromRpf(text4) : null);
				item2 = "patch rpf " + text2;
				if (array5 == null && text4 != null)
				{
					byte[] array6 = new byte[4];
					using (FileStream fileStream = File.OpenRead(text4))
					{
						fileStream.Read(array6, 0, 4);
					}
					if (fs(array6) != "7FPR")
					{
						flag = true;
						item2 = "unreadable " + text2;
					}
				}
			}
			if (array5 == null && !flag)
			{
				item2 = "vanilla " + text2 + ((wd.Type(text3) == "Delete") ? " (core.ypt удалён)" : "") + ((wd.Type(QualityArchives[1]) == "Delete" && num4 == 1) ? " (ptfx.rpf удалён)" : "");
				array5 = vanilla(CorePath(num4));
				if (array5 == null)
				{
					notes.Add($"q{num3}: нет ванильного ядра {CorePath(num4)}");
				}
			}
			array[num3] = (array5, item2);
		}
		return array;
		static string fs(byte[] h)
		{
			return Encoding.ASCII.GetString(h);
		}
	}

	public static Pack BuildPack(byte[]? core, Names names, byte[]? clip)
	{
		List<string> effects = names.Effects;
		if (effects.Count > 0 && core == null)
		{
			throw new InvalidDataException("ядро версии нечитаемо");
		}
		string key = ((core == null) ? "-" : Sha1Hex(core)) + "|" + names.Key + "|" + ((clip == null) ? "-" : Sha1Hex(clip));
		if (PackCache.TryGetValue(key, out Pack value))
		{
			return value;
		}
		Pack pack = new Pack();
		SortedDictionary<string, PillowDds.Image> sortedDictionary = new SortedDictionary<string, PillowDds.Image>(StringComparer.Ordinal);
		PyDict pyDict;
		if (effects.Count == 0)
		{
			pyDict = new PyDict();
			string[] array = new string[4] { "effects", "emitters", "particles", "textures" };
			foreach (string k in array)
			{
				pyDict.Set(k, new PyDict());
			}
		}
		else
		{
			pyDict = ExportFx(core, clip, effects, sortedDictionary, pack);
		}
		PyDict effects2 = (PyDict)pyDict.Get("effects");
		pack.Missing = effects.Where((string n) => !effects2.ContainsKey(n)).ToList();
		pack.FxCompact = PyCompat.Json(pyDict, compact: true, ensureAscii: true);
		pack.ContentHash = ContentHash(names, pack.FxCompact, sortedDictionary);
		pack.InCatalog = BloodCatalogV1.Packs.TryGetValue(pack.ContentHash, out string value2);
		pack.Hash = value2 ?? pack.ContentHash;
		PyDict pyDict2 = new PyDict();
		foreach (string item in sortedDictionary.Keys.OrderBy((string n) => (n + ".png").ToUpperInvariant(), StringComparer.Ordinal))
		{
			PillowDds.Image im = sortedDictionary[item];
			if (!BloodCatalogV1.Textures.TryGetValue(TextureKey(im), out string value3))
			{
				byte[] array2 = PillowDds.EncodePng(im);
				value3 = Sha1Hex(array2);
				pack.Textures[value3] = array2;
			}
			pyDict2.Set(item, value3);
		}
		PyDict pyDict3 = new PyDict();
		pyDict3.Set("v", new BigInteger(1));
		pyDict3.Set("names", NamesDict(names, full: false));
		pyDict3.Set("fx", pyDict);
		pyDict3.Set("tex", pyDict2);
		pack.Json = Encoding.UTF8.GetBytes(PyCompat.Json(pyDict3, compact: true, ensureAscii: true));
		pack.None = IsNone(pyDict, names, sortedDictionary);
		if (PackCache.Count >= 12)
		{
			PackCache.Clear();
		}
		PackCache[key] = pack;
		return pack;
	}

	private static PyDict NamesDict(Names names, bool full)
	{
		PyDict pyDict = new PyDict();
		(string, Part)[] array = new (string, Part)[2]
		{
			("body", names.Body),
			("head", names.Head)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, Part) tuple = array[i];
			string item = tuple.Item1;
			Part item2 = tuple.Item2;
			PyDict pyDict2 = new PyDict();
			if (full)
			{
				pyDict2.Set("id", item2.Id);
			}
			pyDict2.Set("entry", item2.Entry);
			pyDict2.Set("exit", item2.Exit);
			if (full)
			{
				double? sizeEvo = item2.SizeEvo;
				object v;
				if (sizeEvo.HasValue)
				{
					double valueOrDefault = sizeEvo.GetValueOrDefault();
					v = valueOrDefault;
				}
				else
				{
					v = null;
				}
				pyDict2.Set("sizeEvo", v);
			}
			pyDict.Set(item, pyDict2);
		}
		return pyDict;
	}

	private static string ContentHash(Names names, string fxCompact, IReadOnlyDictionary<string, PillowDds.Image> tex)
	{
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
		incrementalHash.AppendData(Encoding.UTF8.GetBytes(PyCompat.Json(NamesDict(names, full: true), compact: true, ensureAscii: true, sortKeys: true)));
		incrementalHash.AppendData(Encoding.UTF8.GetBytes(fxCompact));
		foreach (string item in tex.Keys.OrderBy((string n) => n, StringComparer.Ordinal))
		{
			PillowDds.Image image = tex[item];
			incrementalHash.AppendData(Encoding.UTF8.GetBytes($"{item}\0{image.Width}x{image.Height}\0"));
			incrementalHash.AppendData(image.Rgba);
		}
		return Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant().Substring(0, 12);
	}

	private static string TextureKey(PillowDds.Image im)
	{
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
		incrementalHash.AppendData(Encoding.ASCII.GetBytes($"{im.Width}x{im.Height}\0"));
		incrementalHash.AppendData(im.Rgba);
		return Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
	}

	internal static PyDict ExportFx(byte[] coreBytes, byte[]? clip, List<string> names, SortedDictionary<string, PillowDds.Image> texOut, Pack pack)
	{
		YptFile yptFile = new YptFile();
		try
		{
			yptFile.Load(coreBytes);
		}
		catch (Exception ex)
		{
			throw new InvalidDataException("CodeWalker не разобрал ядро: " + ex.Message);
		}
		ParticleEffectsList particleEffectsList = yptFile.PtfxList ?? throw new InvalidDataException("CodeWalker не разобрал ядро (пустой XML)");
		if (particleEffectsList.EffectRuleDictionary == null || particleEffectsList.EmitterRuleDictionary == null || particleEffectsList.ParticleRuleDictionary == null || particleEffectsList.TextureDictionary == null)
		{
			throw new InvalidDataException("в ядре нет словаря эффектов/излучателей/частиц/текстур");
		}
		List<ParticleEffectRule?> effRules = Sorted(particleEffectsList.EffectRuleDictionary.EffectRules?.data_items, (ParticleEffectRule? r) => r?.Name?.Value);
		List<ParticleEmitterRule?> emRules = Sorted(particleEffectsList.EmitterRuleDictionary.EmitterRules?.data_items, (ParticleEmitterRule? r) => r?.Name?.Value);
		List<ParticleRule?> ptRules = Sorted(particleEffectsList.ParticleRuleDictionary.ParticleRules?.data_items, (ParticleRule? r) => r?.Name?.Value);
		Dictionary<string, XElement?> emCache = new Dictionary<string, XElement>(StringComparer.Ordinal);
		Dictionary<string, XElement?> ptCache = new Dictionary<string, XElement>(StringComparer.Ordinal);
		PyDict pyDict = new PyDict();
		PyDict pyDict2 = new PyDict();
		PyDict pyDict3 = new PyDict();
		PyDict pyDict4 = new PyDict();
		PyDict pyDict5 = new PyDict();
		pyDict.Set("effects", pyDict2);
		pyDict.Set("emitters", pyDict3);
		pyDict.Set("particles", pyDict4);
		pyDict.Set("textures", pyDict5);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (string name in names)
		{
			XElement xElement = FindEffect(name);
			if (xElement == null)
			{
				continue;
			}
			pyDict2.Set(name, Conv(xElement));
			foreach (XElement item in xElement.Elements("EventEmitters").SelectMany((XElement x) => x.Elements("Item")))
			{
				string text = item.Element("EmitterRule")?.Value;
				string text2 = item.Element("ParticleRule")?.Value;
				if (text != null && !pyDict3.ContainsKey(text))
				{
					XElement xElement2 = FindEmitter(text);
					if (xElement2 != null)
					{
						pyDict3.Set(text, Conv(xElement2));
					}
				}
				if (text2 == null || pyDict4.ContainsKey(text2))
				{
					continue;
				}
				XElement xElement3 = FindParticle(text2);
				if (xElement3 == null)
				{
					continue;
				}
				object obj = Conv(xElement3);
				pyDict4.Set(text2, obj);
				if (!(obj is PyDict pyDict6) || !(pyDict6.Get("ShaderVars") is List<object> list))
				{
					continue;
				}
				foreach (object item2 in list)
				{
					if (item2 is PyDict pyDict7 && pyDict7.Get("TextureName") is string { Length: >0 } text3)
					{
						hashSet.Add(text3.ToLowerInvariant());
					}
				}
			}
		}
		Dictionary<string, Texture> dictionary = new Dictionary<string, Texture>(StringComparer.Ordinal);
		Texture[] array = particleEffectsList.TextureDictionary.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			if (texture != null)
			{
				dictionary[(texture.Name ?? "null").ToLowerInvariant()] = texture;
			}
		}
		Dictionary<string, Clip> dictionary2 = LoadClips(clip);
		foreach (string item3 in hashSet.OrderBy((string x) => x, StringComparer.Ordinal))
		{
			PyDict pyDict8 = new PyDict();
			if (dictionary2.TryGetValue(item3, out var value))
			{
				pyDict8.Set("grid", new List<object> { value.N, value.M });
				pyDict8.Set("clipRegions", value.Regions);
			}
			else
			{
				pyDict8.Set("grid", new List<object>
				{
					new BigInteger(1),
					new BigInteger(1)
				});
				pyDict8.Set("clipRegions", new List<object>());
			}
			pyDict5.Set(item3, pyDict8);
			PillowDds.Image image = null;
			string error;
			if (!dictionary.TryGetValue(item3, out var value2))
			{
				error = "[Errno 2] No such file or directory: '" + item3 + ".dds'";
			}
			else
			{
				byte[] array2 = null;
				try
				{
					array2 = DDSIO.GetDDSFile(value2);
				}
				catch
				{
				}
				if (array2 == null)
				{
					error = "[Errno 2] No such file or directory: '" + value2.Name + ".dds'";
				}
				else
				{
					image = PillowDds.Decode(array2, out error);
				}
			}
			if (image == null)
			{
				pyDict8.Set("error", error ?? "?");
				pack.TextureErrors.Add(item3 + ": " + error);
			}
			else
			{
				texOut[item3] = image;
			}
		}
		return pyDict;
		XElement? FindEffect(string n)
		{
			ParticleEffectRule r = effRules.LastOrDefault((ParticleEffectRule x) => (x?.Name?.Value ?? "") == n);
			if (r != null)
			{
				return Item((StringBuilder sb) =>
				{
					r.WriteXml(sb, 1);
				});
			}
			return null;
		}
		XElement? FindEmitter(string n)
		{
			if (emCache.TryGetValue(n, out XElement value3))
			{
				return value3;
			}
			ParticleEmitterRule r = emRules.LastOrDefault((ParticleEmitterRule x) => (x?.Name?.Value ?? "") == n);
			return emCache[n] = ((r == null) ? null : Item((StringBuilder sb) =>
			{
				r.WriteXml(sb, 1);
			}));
		}
		XElement? FindParticle(string n)
		{
			if (ptCache.TryGetValue(n, out XElement value3))
			{
				return value3;
			}
			ParticleRule r = ptRules.LastOrDefault((ParticleRule x) => (x?.Name?.Value ?? "") == n);
			return ptCache[n] = ((r == null) ? null : Item((StringBuilder sb) =>
			{
				r.WriteXml(sb, 1, "");
			}));
		}
		static XElement? Item(Action<StringBuilder> write)
		{
			StringBuilder stringBuilder = new StringBuilder("<Item>\n");
			write(stringBuilder);
			stringBuilder.Append("</Item>");
			return XElement.Parse(stringBuilder.ToString());
		}
	}

	private static List<T?> Sorted<T>(T[]? items, Func<T?, string?> name) where T : class
	{
		List<T> list = (items ?? Array.Empty<T>()).ToList();
		list.Sort((T? a, T? b) => name(a)?.CompareTo(name(b)) ?? ((name(b) != null) ? 1 : 0));
		return list;
	}

	private static object? Conv(XElement e)
	{
		XElement xElement = e.Element("Keyframes");
		if (xElement != null)
		{
			List<object> list = KeysOf(xElement);
			PyDict pyDict = new PyDict();
			foreach (XElement item in e.Elements())
			{
				bool flag;
				switch (item.Name.LocalName)
				{
				case "Keyframes":
				case "Name":
				case "InvertBiasLink":
				case "RandomIndex":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (!flag)
				{
					pyDict.Set(item.Name.LocalName, Conv(item));
				}
			}
			if (pyDict.Count == 0)
			{
				return list;
			}
			pyDict.Set("keys", list);
			return pyDict;
		}
		bool flag2 = !e.HasElements;
		if (flag2)
		{
			XAttribute xAttribute = e.Attribute("value");
			if (xAttribute != null)
			{
				return PyCompat.Num(xAttribute.Value);
			}
		}
		if (flag2 && e.Attribute("x") != null)
		{
			List<object> list2 = new List<object>();
			string[] array = new string[4] { "x", "y", "z", "w" };
			foreach (string text in array)
			{
				XAttribute xAttribute2 = e.Attribute(text);
				if (xAttribute2 != null)
				{
					list2.Add(PyCompat.Float(xAttribute2.Value));
				}
			}
			return list2;
		}
		if (flag2)
		{
			return PyCompat.Strip(e.Value);
		}
		List<XElement> list3 = e.Elements().ToList();
		if (list3.All((XElement c) => c.Name.LocalName == "Item"))
		{
			if (list3.All((XElement c) => c.Element("Keyframes") != null && c.Element("Name") != null))
			{
				PyDict pyDict2 = new PyDict();
				{
					foreach (XElement item2 in list3)
					{
						pyDict2.Set(Short(item2.Element("Name").Value), KeysOf(item2.Element("Keyframes")));
					}
					return pyDict2;
				}
			}
			return list3.Select(Conv).ToList();
		}
		PyDict pyDict3 = new PyDict();
		foreach (XElement item3 in list3)
		{
			pyDict3.Set(item3.Name.LocalName, Conv(item3));
		}
		return pyDict3;
	}

	private static List<object?> KeysOf(XElement kf)
	{
		List<object> list = new List<object>();
		foreach (XElement item in kf.Elements("Item"))
		{
			XElement xElement = item.Element("KeyframeTime") ?? throw new InvalidDataException("Keyframes/Item без KeyframeTime");
			XElement xElement2 = item.Element("KeyframeValue") ?? throw new InvalidDataException("Keyframes/Item без KeyframeValue");
			List<object> list2 = new List<object> { PyCompat.Float(xElement.Attribute("x")?.Value) };
			string[] array = new string[4] { "x", "y", "z", "w" };
			foreach (string text in array)
			{
				list2.Add(PyCompat.Float(xElement2.Attribute(text)?.Value));
			}
			list.Add(list2);
		}
		return list;
	}

	private static string Short(string name)
	{
		int num = name.LastIndexOf(":m_", StringComparison.Ordinal);
		string text = ((num >= 0) ? name.Substring(num + 3) : name);
		if (!text.EndsWith("KFP", StringComparison.Ordinal))
		{
			return text;
		}
		return text.Substring(0, text.Length - 3);
	}

	private static Dictionary<string, Clip> LoadClips(byte[]? clip)
	{
		Dictionary<string, Clip> dictionary = new Dictionary<string, Clip>(StringComparer.Ordinal);
		if (clip == null)
		{
			return dictionary;
		}
		foreach (string item in Encoding.Latin1.GetString(clip).Replace("\r\n", "\n").Replace('\r', '\n')
			.Split('\n')
			.Skip(2))
		{
			List<string> list = PyCompat.Split(item);
			if (list.Count < 3 || !PyCompat.TryInt(list[1], out var v) || !PyCompat.TryInt(list[2], out var v2))
			{
				continue;
			}
			BigInteger bigInteger = 3 + v * v2 * 4;
			int count = list.Count;
			long num;
			if (bigInteger > count)
			{
				num = count;
			}
			else
			{
				num = ((bigInteger < -count) ? 0 : ((long)bigInteger));
			}
			if (num < 0)
			{
				num += count;
			}
			List<double> list2 = new List<double>();
			bool flag = true;
			for (int i = 3; i < num; i++)
			{
				if (!PyCompat.TryFloat(list[i], out var v3))
				{
					flag = false;
					break;
				}
				list2.Add(v3);
			}
			if (!flag)
			{
				continue;
			}
			List<object> list3 = new List<object>();
			for (int j = 0; j < list2.Count; j += 4)
			{
				list3.Add(list2.Skip(j).Take(4).Select((Func<double, object>)((double num2) => num2))
					.ToList());
			}
			dictionary[list[0].ToLowerInvariant()] = new Clip(v, v2, list3);
		}
		return dictionary;
	}

	private static bool IsNone(PyDict fx, Names names, IReadOnlyDictionary<string, PillowDds.Image> tex)
	{
		PyDict pyDict = (PyDict)fx.Get("effects");
		PyDict pyDict2 = (PyDict)fx.Get("particles");
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
		Stack<string> stack = new Stack<string>(from r in new string[4]
			{
				names.Body.Entry,
				names.Body.Exit,
				names.Head.Entry,
				names.Head.Exit
			}
			where !string.IsNullOrEmpty(r)
			select (r));
		while (stack.Count > 0)
		{
			string text = stack.Pop();
			if (!hashSet.Add(text) || !(pyDict.Get(text) is PyDict pyDict3) || !(pyDict3.Get("EventEmitters") is List<object> list))
			{
				continue;
			}
			foreach (object item in list)
			{
				if (!(item is PyDict pyDict4) || !(pyDict4.Get("ParticleRule") is string text2) || !(pyDict2.Get(text2) is PyDict pyDict5))
				{
					continue;
				}
				hashSet2.Add(text2);
				string[] array = new string[2] { "EffectSpawnerAtRatio", "EffectSpawnerOnCollision" };
				foreach (string k in array)
				{
					if (pyDict5.Get(k) is PyDict pyDict6 && pyDict6.Get("EffectRule") is string { Length: >0 } text3)
					{
						stack.Push(text3);
					}
				}
			}
		}
		bool flag = false;
		foreach (string item2 in hashSet2)
		{
			PyDict pyDict7 = (PyDict)pyDict2.Get(item2);
			string text4 = null;
			if (pyDict7.Get("ShaderVars") is List<object> list2)
			{
				foreach (object item3 in list2)
				{
					if (item3 is PyDict pyDict8 && pyDict8.Get("TextureName") is string { Length: >0 } text5)
					{
						text4 = text5;
						break;
					}
				}
			}
			if (text4 == null || !tex.TryGetValue(text4.ToLowerInvariant(), out PillowDds.Image value))
			{
				continue;
			}
			byte b = 0;
			for (int num2 = 3; num2 < value.Rgba.Length; num2 += 4)
			{
				if (value.Rgba[num2] > b)
				{
					b = value.Rgba[num2];
				}
			}
			if (b > 8)
			{
				flag = true;
				object obj = pyDict7.Get("DrawType");
				if (obj != null && IsTwo(obj))
				{
					return false;
				}
			}
		}
		return !flag;
		static bool IsTwo(object v)
		{
			if (v is BigInteger bigInteger)
			{
				return bigInteger == 2L;
			}
			if (v is double num3)
			{
				return num3 == 2.0;
			}
			return false;
		}
	}

	private static string Sha1Hex(byte[] b)
	{
		return Convert.ToHexString(SHA1.HashData(b)).ToLowerInvariant();
	}
}
