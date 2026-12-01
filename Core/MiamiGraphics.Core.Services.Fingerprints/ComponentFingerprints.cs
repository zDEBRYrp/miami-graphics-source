using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.KillFx;

namespace MiamiGraphics.Core.Services.Fingerprints;

public static class ComponentFingerprints
{
	public interface ISource
	{
		IReadOnlyList<string> Files { get; }

		(long Size, uint Crc) Id(string path);

		byte[] Read(string path);
	}

	public sealed class DirSource : ISource
	{
		private readonly string _root;

		private readonly Dictionary<string, string> _abs = new Dictionary<string, string>(StringComparer.Ordinal);

		public IReadOnlyList<string> Files { get; }

		public DirSource(string root)
		{
			_root = root;
			foreach (string item in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
			{
				_abs[NormPath(Path.GetRelativePath(_root, item))] = item;
			}
			Files = _abs.Keys.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		}

		public (long Size, uint Crc) Id(string path)
		{
			using FileStream fileStream = File.OpenRead(_abs[path]);
			return (Size: fileStream.Length, Crc: Crc32.Of(fileStream));
		}

		public byte[] Read(string path)
		{
			return File.ReadAllBytes(_abs[path]);
		}
	}

	public sealed class ZipSource : ISource
	{
		private readonly Dictionary<string, ZipArchiveEntry> _e = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);

		public IReadOnlyList<string> Files { get; }

		public ZipSource(ZipArchive zip)
		{
			foreach (ZipArchiveEntry entry in zip.Entries)
			{
				if (!entry.FullName.EndsWith("/") && !entry.FullName.EndsWith("\\"))
				{
					_e[NormPath(entry.FullName)] = entry;
				}
			}
			Files = _e.Keys.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		}

		public (long Size, uint Crc) Id(string path)
		{
			return (Size: _e[path].Length, Crc: _e[path].Crc32);
		}

		public byte[] Read(string path)
		{
			using Stream stream = _e[path].Open();
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
	}

	public const int Version = 1;

	public const string Timecycle = "timecycle";

	public const string Crosshair = "crosshair";

	public const string Tracers = "tracers";

	public const string HitFx = "hitfx";

	public const string KillFx = "killfx";

	public static readonly string[] Kinds = new string[5] { "timecycle", "crosshair", "tracers", "hitfx", "killfx" };

	public static readonly string[] SourceComponents = new string[4] { "timecycle", "crosshair", "tracers", "bloodfx" };

	private static readonly Regex Comment = new Regex("<!--[\\s\\S]*?-->", RegexOptions.Compiled);

	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.Compiled);

	private static readonly Regex AroundMarkup = new Regex(" ?([<>=]) ?", RegexOptions.Compiled);

	private static readonly Regex Number = new Regex("(?<![\\w.])-?\\d+(?:\\.\\d+)?(?:[eE][-+]?\\d+)?(?![\\w.])", RegexOptions.Compiled);

	private static readonly Regex ModifierBlock = new Regex("<modifier\\s+name=\"(?<name>[^\"]+)\"[^>]*?(?:/>|>[\\s\\S]*?</modifier>)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Lazy<string> VanillaKill = new Lazy<string>(() => KillLines(KillFxModifiers.VanillaBlocks()));

	private static readonly Lazy<string> EmptyKill = new Lazy<string>(() => KillLines(KillFxModifiers.EmptyBlocks()));

	public static Dictionary<string, string> Compute(Func<string, ISource?> component)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		ISource tc = component("timecycle");
		ISource xh = component("crosshair");
		ISource tr = component("tracers");
		ISource bf = component("bloodfx");
		if (tc != null)
		{
			string text = Hash("timecycle", from p in tc.Files
				where !IsMeta(p)
				select Line(tc, p));
			if (text != null)
			{
				dictionary["timecycle"] = text;
			}
			string text2 = KillFxPrint(tc);
			if (text2 != null)
			{
				dictionary["killfx"] = text2;
			}
		}
		if (xh != null)
		{
			string text3 = Hash("crosshair", from p in xh.Files
				where !IsMeta(p)
				select Line(xh, p));
			if (text3 != null)
			{
				dictionary["crosshair"] = text3;
			}
		}
		List<string> list = tr?.Files.Where(IsCore).Select((string p) => Line(tr, p)).ToList() ?? new List<string>();
		if (list.Count > 0)
		{
			string text4 = Hash("tracers", list);
			if (text4 != null)
			{
				dictionary["tracers"] = text4;
			}
		}
		if (bf != null)
		{
			List<string> lines = (from p in bf.Files
				where !IsMeta(p)
				select Line(bf, p)).Concat(list).ToList();
			string text5 = Hash("hitfx", lines);
			if (text5 != null)
			{
				dictionary["hitfx"] = text5;
			}
		}
		return dictionary;
	}

	public static Dictionary<string, string> FromWorkDir(string workDir)
	{
		string comps = Path.Combine(workDir, "components");
		return Compute((string name) =>
		{
			string text = Path.Combine(comps, name);
			return (!Directory.Exists(text)) ? null : new DirSource(text);
		});
	}

	private static string NormPath(string p)
	{
		return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	private static bool IsMeta(string p)
	{
		if (!(p == "component_info.json") && !(p == "tracers_textures.json"))
		{
			return p.StartsWith("dds/", StringComparison.Ordinal);
		}
		return true;
	}

	private static bool IsCore(string p)
	{
		return p.EndsWith(".ypt", StringComparison.Ordinal);
	}

	private static bool IsText(string p)
	{
		if (!p.EndsWith(".xml", StringComparison.Ordinal) && !p.EndsWith(".dat", StringComparison.Ordinal) && !p.EndsWith(".meta", StringComparison.Ordinal))
		{
			return p.EndsWith(".txt", StringComparison.Ordinal);
		}
		return true;
	}

	private static string Line(ISource s, string p)
	{
		if (IsText(p))
		{
			return p + "\tt:" + Sha(Encoding.UTF8.GetBytes(NormText(p, s.Read(p))));
		}
		var (num, num2) = s.Id(p);
		return p + "\tb:" + num.ToString(CultureInfo.InvariantCulture) + ":" + num2.ToString("x8");
	}

	private static string? Hash(string kind, IEnumerable<string> lines)
	{
		List<string> list = lines.ToList();
		if (list.Count == 0)
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder().Append("mgfp").Append(1).Append('\t')
			.Append(kind)
			.Append('\n');
		foreach (string item in list.OrderBy((string x) => x, StringComparer.Ordinal))
		{
			stringBuilder.Append(item).Append('\n');
		}
		return Sha(Encoding.UTF8.GetBytes(stringBuilder.ToString())).Substring(0, 16);
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	internal static string NormText(string path, byte[] bytes)
	{
		string text = Encoding.UTF8.GetString(bytes).TrimStart('\ufeff');
		if (path.EndsWith(".dat", StringComparison.Ordinal))
		{
			List<string> list = (from l in text.Split('\n')
				select NormLine(l) into l
				where l.Length > 0 && !l.StartsWith('#')
				select l).ToList();
			if (path.EndsWith("visualsettings.dat", StringComparison.Ordinal))
			{
				list.Sort(StringComparer.Ordinal);
			}
			return string.Join("\n", list);
		}
		text = Comment.Replace(text, "");
		return NormLine(text);
	}

	private static string NormLine(string s)
	{
		s = Spaces.Replace(s, " ");
		s = AroundMarkup.Replace(s, "$1");
		s = Number.Replace(s, (Match m) =>
		{
			if (!double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return m.Value;
			}
			if (result == 0.0)
			{
				result = 0.0;
			}
			return result.ToString("R", CultureInfo.InvariantCulture);
		});
		return s.Trim();
	}

	private static string? KillFxPrint(ISource tc)
	{
		List<string> list = tc.Files.Where((string p) =>
		{
			int num = p.LastIndexOf('/') + 1;
			return Regex.IsMatch(p.Substring(num, p.Length - num), "^timecycle_mods_.*\\.xml$");
		}).ToList();
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in list)
		{
			string input;
			try
			{
				input = Encoding.UTF8.GetString(tc.Read(item));
			}
			catch
			{
				continue;
			}
			foreach (Match item2 in ModifierBlock.Matches(input))
			{
				string value = item2.Groups["name"].Value;
				if (KillFxModifiers.IsKillModifier(value) && !dictionary.ContainsKey(value))
				{
					dictionary[value] = item2.Value;
				}
			}
		}
		Dictionary<string, string> dictionary2 = (list.Any((string p) => p.EndsWith("/timecycle_mods_4.xml", StringComparison.Ordinal) || p == "timecycle_mods_4.xml") ? KillFxModifiers.EmptyBlocks() : KillFxModifiers.VanillaBlocks());
		foreach (string name in KillFxModifiers.Names)
		{
			if (!dictionary.ContainsKey(name))
			{
				dictionary[name] = dictionary2[name];
			}
		}
		string text = KillLines(dictionary);
		if (text == VanillaKill.Value || text == EmptyKill.Value)
		{
			return null;
		}
		return Hash("killfx", new string[1] { text });
	}

	private static string KillLines(IReadOnlyDictionary<string, string> blocks)
	{
		return string.Join("|", from n in KillFxModifiers.Names.OrderBy((string n) => n, StringComparer.Ordinal)
			select n + ":" + string.Join(";", from kv in KillFxScanner.Vars(blocks[n]).OrderBy((KeyValuePair<string, (double A, double B)> kv) => kv.Key, StringComparer.OrdinalIgnoreCase)
				select kv.Key.ToLowerInvariant() + "=" + Math.Round(kv.Value.A, 3).ToString(CultureInfo.InvariantCulture) + "/" + Math.Round(kv.Value.B, 3).ToString(CultureInfo.InvariantCulture)));
	}
}
