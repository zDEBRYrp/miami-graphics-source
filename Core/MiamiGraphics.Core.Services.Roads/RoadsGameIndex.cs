using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Roads;

public sealed class RoadsGameIndex
{
	public sealed class Hit
	{
		public RpfFileEntry Entry { get; set; }

		public string Path { get; set; } = "";

		public int Rank { get; set; }
	}

	private readonly Dictionary<string, Hit> _ytd = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, Hit> _files = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);

	private static readonly Regex OrderRe = new Regex("<order\\s+value=\"(\\d+)\"", RegexOptions.CultureInvariant);

	public static readonly string[] ForeignPackPrefixes = new string[1] { "astral_" };

	public string GameKey { get; private set; } = "";

	public IReadOnlyDictionary<string, Hit> Ytd => _ytd;

	public IReadOnlyDictionary<string, Hit> Files => _files;

	public Hit? Find(string name)
	{
		if (!_ytd.TryGetValue(name, out Hit value) && !_files.TryGetValue(name, out value))
		{
			return null;
		}
		return value;
	}

	public static bool IsOurs(string dlcpackFolder)
	{
		return dlcpackFolder.StartsWith("miami_roads", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsForeign(string dlcpackFolder)
	{
		return ForeignPackPrefixes.Any((string p) => dlcpackFolder.StartsWith(p, StringComparison.OrdinalIgnoreCase));
	}

	public static bool IsForeignPath(string entryPath)
	{
		string[] array = entryPath.Split('/');
		for (int i = 1; i < array.Length - 1; i++)
		{
			object obj;
			if (!array[i].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				obj = array[i];
			}
			else
			{
				string text = array[i];
				obj = text.Substring(0, text.Length - 4);
			}
			string s = (string)obj;
			if (IsForeign(s) || ForeignPackPrefixes.Any((string p) => s.Equals(p.TrimEnd('_'), StringComparison.OrdinalIgnoreCase)))
			{
				return true;
			}
		}
		return false;
	}

	public static string ComputeGameKey(string gtaRoot, RoadBase @base)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("roads-index/3|").Append(@base).Append('|');
		foreach (var item3 in Archives(gtaRoot))
		{
			string item = item3.Path;
			string item2 = item3.Rel;
			FileInfo fileInfo = new FileInfo(item);
			stringBuilder.Append(item2).Append(':').Append(fileInfo.Length)
				.Append(':')
				.Append(fileInfo.LastWriteTimeUtc.Ticks)
				.Append('|');
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).Substring(0, 20).ToLowerInvariant();
	}

	private static IEnumerable<(string Path, string Rel)> Archives(string gtaRoot)
	{
		foreach (string item in Directory.EnumerateFiles(gtaRoot, "*.rpf", SearchOption.TopDirectoryOnly).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			yield return (Path: item, Rel: Path.GetFileName(item));
		}
		string[] array = new string[2]
		{
			Path.Combine(gtaRoot, "x64", "dlcpacks"),
			Path.Combine(gtaRoot, "update", "x64", "dlcpacks")
		};
		foreach (string path in array)
		{
			if (!Directory.Exists(path))
			{
				continue;
			}
			foreach (string item2 in Directory.EnumerateDirectories(path).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				string fileName = Path.GetFileName(item2);
				if (!IsOurs(fileName) && !IsForeign(fileName))
				{
					string text = Path.Combine(item2, "dlc.rpf");
					if (File.Exists(text))
					{
						yield return (Path: text, Rel: "dlcpacks/" + fileName + "/dlc.rpf");
					}
				}
			}
		}
		string text2 = Path.Combine(gtaRoot, "update", "update.rpf");
		if (File.Exists(text2))
		{
			yield return (Path: text2, Rel: "update.rpf");
		}
	}

	public static RoadsGameIndex Build(string gtaRoot, RoadBase @base, bool roadPackInstalled, Action<string>? log = null, IReadOnlySet<string>? wanted = null, IReadOnlyDictionary<string, string>? replace = null)
	{
		VanillaGameIndex.EnsureKeys();
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		RoadsGameIndex roadsGameIndex = new RoadsGameIndex
		{
			GameKey = ComputeGameKey(gtaRoot, @base)
		};
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		List<(RpfFile, string)> list = new List<(RpfFile, string)>();
		foreach (var item2 in Archives(gtaRoot))
		{
			string item = item2.Path;
			string rel = item2.Rel;
			string fpath = ((replace != null && replace.TryGetValue(rel, out string value)) ? value : item);
			if (((@base == RoadBase.Game) & roadPackInstalled) && rel.Equals("dlcpacks/mpairraces/dlc.rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				RpfFile rpfFile = new RpfFile(fpath, rel);
				rpfFile.ScanStructure((string _) =>
				{
				}, (string e) =>
				{
					log("  " + rel + ": " + e);
				});
				list.Add((rpfFile, rel));
				if (rel.StartsWith("dlcpacks/", StringComparison.OrdinalIgnoreCase))
				{
					string key = rel.Split('/')[1];
					dictionary[key] = ReadOrder(rpfFile);
				}
			}
			catch (Exception ex)
			{
				log($"  {rel}: не прочитан ({ex.Message})");
			}
		}
		foreach (var (f, rel2) in list)
		{
			foreach (RpfFile f2 in All(f))
			{
				foreach (RpfFileEntry item3 in from x in (f2.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
					where x.File == f2
					select x)
				{
					Dictionary<string, Hit> dictionary2;
					if (item3.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
					{
						dictionary2 = roadsGameIndex._ytd;
					}
					else
					{
						dictionary2 = ((wanted != null && wanted.Contains(item3.Name)) ? roadsGameIndex._files : null);
					}
					if (dictionary2 == null)
					{
						continue;
					}
					string text = item3.Path.Replace('\\', '/');
					if (!IsForeignPath(text))
					{
						int num = Rank(rel2, text, dictionary);
						if (!dictionary2.TryGetValue(item3.Name, out var value2) || num > value2.Rank)
						{
							dictionary2[item3.Name] = new Hit
							{
								Entry = item3,
								Path = text,
								Rank = num
							};
						}
					}
				}
			}
		}
		log($"индекс дорог: ytd {roadsGameIndex._ytd.Count}, прочих {roadsGameIndex._files.Count}, архивов {list.Count}");
		return roadsGameIndex;
	}

	private static int Rank(string rel, string entryPath, Dictionary<string, int> orders)
	{
		if (rel.StartsWith("dlcpacks/", StringComparison.OrdinalIgnoreCase))
		{
			return 100 + orders.GetValueOrDefault(rel.Split('/')[1]) * 2;
		}
		if (rel.Equals("update.rpf", StringComparison.OrdinalIgnoreCase))
		{
			string[] array = entryPath.Split('/');
			if (array.Length > 3 && array[1].Equals("dlc_patch", StringComparison.OrdinalIgnoreCase))
			{
				return 100 + orders.GetValueOrDefault(array[2]) * 2 + 1;
			}
			return 1;
		}
		return 0;
	}

	private static int ReadOrder(RpfFile rpf)
	{
		List<RpfEntry> allEntries = rpf.AllEntries;
		RpfFileEntry rpfFileEntry = ((allEntries != null) ? allEntries.OfType<RpfFileEntry>().FirstOrDefault((RpfFileEntry x) => x.File == rpf && x.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase)) : null);
		if (rpfFileEntry == null)
		{
			return 0;
		}
		byte[] array = rpf.ExtractFile(rpfFileEntry);
		if (array == null)
		{
			return 0;
		}
		Match match = OrderRe.Match(Encoding.UTF8.GetString(array));
		if (!match.Success || !int.TryParse(match.Groups[1].Value, out var result))
		{
			return 0;
		}
		return result;
	}

	private static IEnumerable<RpfFile> All(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(All));
	}

	public static byte[] Data(Hit h)
	{
		return h.Entry.File.ExtractFile(h.Entry) ?? throw new InvalidDataException(h.Path + ": не извлекается");
	}

	public static byte[] Raw(Hit h)
	{
		byte[] array = Data(h);
		if (!(h.Entry is RpfResourceFileEntry entry))
		{
			return array;
		}
		return ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array));
	}
}
