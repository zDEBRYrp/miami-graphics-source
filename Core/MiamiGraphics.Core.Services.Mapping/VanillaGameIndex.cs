using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.GunSounds;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class VanillaGameIndex
{
	public sealed class Hit
	{
		public RpfFileEntry Entry { get; init; }

		public string Path { get; init; } = "";

		public int Rank { get; init; }
	}

	private readonly Dictionary<string, List<Hit>> _byName = new Dictionary<string, List<Hit>>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, string> _txdParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public int Files => _byName.Count;

	public IEnumerable<string> Names => _byName.Keys;

	public IReadOnlyDictionary<string, string> TxdParents => _txdParents;

	public static VanillaGameIndex Build(string gameDir, string? cleanUpdateRpf, Action<string>? log = null, IReadOnlyList<string>? serverPacks = null, Func<string, bool>? skipServerFile = null)
	{
		EnsureKeys();
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		VanillaGameIndex vanillaGameIndex = new VanillaGameIndex();
		List<(string, string, int)> list = new List<(string, string, int)>();
		foreach (string item2 in Directory.EnumerateFiles(gameDir, "*.rpf", SearchOption.TopDirectoryOnly).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			list.Add((item2, Path.GetFileName(item2), 0));
		}
		int num = 100;
		string[] array = new string[2]
		{
			Path.Combine(gameDir, "x64", "dlcpacks"),
			Path.Combine(gameDir, "update", "x64", "dlcpacks")
		};
		foreach (string path in array)
		{
			if (!Directory.Exists(path))
			{
				continue;
			}
			foreach (string item3 in Directory.EnumerateDirectories(path).OrderBy(DlcOrder, StringComparer.OrdinalIgnoreCase))
			{
				if (!Path.GetFileName(item3).StartsWith("miami_", StringComparison.OrdinalIgnoreCase))
				{
					string text = Path.Combine(item3, "dlc.rpf");
					if (File.Exists(text))
					{
						list.Add((text, "dlcpacks/" + Path.GetFileName(item3) + "/dlc.rpf", num++));
					}
				}
			}
		}
		string text2 = cleanUpdateRpf ?? Path.Combine(gameDir, "update", "update.rpf");
		if (File.Exists(text2))
		{
			list.Add((text2, "update.rpf", 10000));
		}
		for (int num3 = 0; num3 < (serverPacks?.Count ?? 0); num3++)
		{
			list.Add((serverPacks[num3], "server/" + Path.GetFileName(Path.GetDirectoryName(serverPacks[num3])) + "/dlc.rpf", 20000 + num3));
		}
		foreach (var item4 in list)
		{
			var (fpath, rel, num4) = item4;
			try
			{
				RpfFile rpfFile = new RpfFile(fpath, rel);
				if (rel == "update.rpf")
				{
					rpfFile.Name = "update.rpf";
					rpfFile.NameLower = "update.rpf";
				}
				rpfFile.ScanStructure((string _) =>
				{
				}, (string e) =>
				{
					log("  " + rel + ": " + e);
				});
				foreach (RpfFile f in All(rpfFile))
				{
					foreach (RpfFileEntry item5 in from x in (f.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
						where x.File == f
						select x)
					{
						if (num4 < 20000 || skipServerFile == null || !skipServerFile(item5.Name))
						{
							Hit item = new Hit
							{
								Entry = item5,
								Path = item5.Path.Replace('\\', '/'),
								Rank = num4
							};
							if (!vanillaGameIndex._byName.TryGetValue(item5.Name, out List<Hit> value))
							{
								value = (vanillaGameIndex._byName[item5.Name] = new List<Hit>(1));
							}
							value.Add(item);
						}
					}
				}
			}
			catch (Exception ex)
			{
				log($"  {rel}: не прочитан ({ex.Message})");
			}
		}
		foreach (List<Hit> value2 in vanillaGameIndex._byName.Values)
		{
			value2.Sort((Hit a, Hit b) => b.Rank.CompareTo(a.Rank));
		}
		foreach (string key in vanillaGameIndex._byName.Keys)
		{
			string text3 = Path.GetFileNameWithoutExtension(key).ToLowerInvariant();
			JenkIndex.Ensure(text3);
			int num5 = text3.IndexOf('+');
			if (num5 > 0)
			{
				JenkIndex.Ensure(text3.Substring(0, num5));
			}
		}
		log($"индекс игры: {vanillaGameIndex._byName.Count} имён, архивов {list.Count}");
		vanillaGameIndex.LoadTxdParents(log);
		return vanillaGameIndex;
	}

	private void LoadTxdParents(Action<string> log)
	{
		foreach (Hit item in Where((string n) => n.Equals("gtxd.ymt", StringComparison.OrdinalIgnoreCase) || n.Equals("gtxd.meta", StringComparison.OrdinalIgnoreCase) || n.Equals("mph4_gtxd.ymt", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			foreach (Hit item2 in FindAll(item.Entry.Name))
			{
				try
				{
					GtxdFile gtxdFile = new GtxdFile();
					gtxdFile.Load(Data(item2), item2.Entry);
					AddTxdRelationships(_txdParents, gtxdFile.TxdRelationships ?? new Dictionary<string, string>());
				}
				catch (Exception ex)
				{
					log("gtxd " + item2.Path + ": " + ex.Message);
				}
			}
		}
		log($"связей txd: {_txdParents.Count}");
	}

	internal static void AddTxdRelationships(Dictionary<string, string> map, IEnumerable<KeyValuePair<string, string>> relationships)
	{
		foreach (KeyValuePair<string, string> relationship in relationships)
		{
			string text = relationship.Key.ToLowerInvariant();
			string text2 = relationship.Value.ToLowerInvariant();
			map.TryAdd(text, text2);
			JenkIndex.Ensure(text);
			JenkIndex.Ensure(text2);
		}
	}

	private static string DlcOrder(string dir)
	{
		string text = Path.GetFileName(dir).ToLowerInvariant();
		if (text.StartsWith("patchday"))
		{
			string s = new string(text.Skip(8).TakeWhile(char.IsDigit).ToArray());
			int result;
			return "~patchday" + (int.TryParse(s, out result) ? result.ToString("D4") : "9999") + text;
		}
		return text;
	}

	private static IEnumerable<RpfFile> All(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(All));
	}

	public string NameOfHash(uint h)
	{
		string text = JenkIndex.TryGetString(h);
		if (!string.IsNullOrEmpty(text))
		{
			return text.ToLowerInvariant();
		}
		return $"0x{h:X8}";
	}

	public Hit? Find(string name)
	{
		if (!_byName.TryGetValue(name, out List<Hit> value) || value.Count <= 0)
		{
			return null;
		}
		return value[0];
	}

	public IReadOnlyList<Hit> FindAll(string name)
	{
		if (!_byName.TryGetValue(name, out List<Hit> value))
		{
			return Array.Empty<Hit>();
		}
		return value;
	}

	public IEnumerable<Hit> Where(Func<string, bool> name)
	{
		return from kv in _byName
			where name(kv.Key)
			select kv.Value[0];
	}

	public static byte[]? Raw(Hit h)
	{
		byte[] array = h.Entry.File.ExtractFile(h.Entry);
		if (array == null)
		{
			return null;
		}
		if (h.Entry is RpfResourceFileEntry entry)
		{
			return ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array));
		}
		return array;
	}

	public byte[]? Raw(string name)
	{
		Hit hit = Find(name);
		if (hit == null)
		{
			return null;
		}
		return Raw(hit);
	}

	public static byte[]? Data(Hit h)
	{
		return h.Entry.File.ExtractFile(h.Entry);
	}

	public static void EnsureKeys(string? keysDir = null)
	{
		GunSoundKeys.Ensure(keysDir);
		if (GTA5Keys.PC_NG_KEYS == null || GTA5Keys.PC_NG_KEYS.Length == 0)
		{
			GTA5Keys.PC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
			GTA5Keys.PC_NG_DECRYPT_TABLES = GTA5Constants.PC_NG_DECRYPT_TABLES;
			GTA5Keys.PC_LUT = GTA5Constants.PC_LUT;
		}
		if (GTA5Keys.PC_AES_KEY == null)
		{
			GTA5Keys.PC_AES_KEY = GTA5Constants.PC_AES_KEY;
		}
	}
}
