using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Flags;

public static class FlagsConflicts
{
	public sealed record Hit(string Where, string Pack, string Path, IReadOnlyList<string> Files);

	private sealed class CacheDto
	{
		public int V { get; set; }

		public List<CacheEntry> Entries { get; set; } = new List<CacheEntry>();
	}

	private sealed class CacheEntry
	{
		public string File { get; set; } = "";

		public long Len { get; set; }

		public long Time { get; set; }

		public List<CacheHit> Hits { get; set; } = new List<CacheHit>();
	}

	internal sealed class CacheHit
	{
		public string Path { get; set; } = "";

		public List<string> Files { get; set; } = new List<string>();
	}

	internal sealed record PackScan(List<CacheHit> Hits, bool Ok);

	private const int CacheVersion = 1;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	public static IReadOnlyList<Hit> Scan(string gtaRoot, string cacheDir, Action<string>? log = null)
	{
		return Scan(gtaRoot, cacheDir, log, null);
	}

	internal static IReadOnlyList<Hit> Scan(string gtaRoot, string cacheDir, Action<string>? log, Func<string, string, Action<string>, PackScan>? scanPack)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (string.IsNullOrWhiteSpace(gtaRoot) || !Directory.Exists(gtaRoot))
		{
			throw new FlagException("no_game", "папка игры не найдена");
		}
		List<(string File, string Where, string Pack, string Rel)> packs = new List<(string, string, string, string)>();
		Packs(Path.Combine(gtaRoot, "update", "x64", "dlcpacks"), "dlcpack", "update/x64/dlcpacks");
		Packs(Path.Combine(gtaRoot, "x64", "dlcpacks"), "dlcpack", "x64/dlcpacks");
		Packs(Path.Combine(gtaRoot, "mods", "update", "x64", "dlcpacks"), "mods", "mods/update/x64/dlcpacks");
		Packs(Path.Combine(gtaRoot, "mods", "x64", "dlcpacks"), "mods", "mods/x64/dlcpacks");
		string text = Path.Combine(cacheDir, "conflicts.json");
		CacheDto cacheDto = LoadCache(text);
		Dictionary<string, CacheEntry> dictionary = cacheDto.Entries.ToDictionary((CacheEntry e) => e.File, StringComparer.OrdinalIgnoreCase);
		CacheDto cacheDto2 = new CacheDto
		{
			V = 1
		};
		bool flag = scanPack != null;
		bool flag2 = false;
		List<Hit> list = new List<Hit>();
		foreach (var item5 in packs)
		{
			string item = item5.File;
			string item2 = item5.Where;
			string item3 = item5.Pack;
			string item4 = item5.Rel;
			FileInfo fileInfo = new FileInfo(item);
			string fullName = fileInfo.FullName;
			CacheEntry cacheEntry;
			if (dictionary.TryGetValue(fullName, out var value) && value.Len == fileInfo.Length && value.Time == fileInfo.LastWriteTimeUtc.Ticks)
			{
				cacheEntry = value;
				cacheDto2.Entries.Add(cacheEntry);
			}
			else
			{
				if (!flag)
				{
					try
					{
						VanillaGameIndex.EnsureKeys();
					}
					catch (Exception ex)
					{
						throw new FlagException("no_keys", "ключи архивов игры не загрузились: " + ex.Message, ex);
					}
					flag = true;
				}
				long length = fileInfo.Length;
				long ticks = fileInfo.LastWriteTimeUtc.Ticks;
				PackScan packScan = (scanPack ?? new Func<string, string, Action<string>, PackScan>(ScanRpf))(fullName, item4, log);
				cacheEntry = new CacheEntry
				{
					File = fullName,
					Len = length,
					Time = ticks,
					Hits = packScan.Hits
				};
				flag2 = true;
				if (packScan.Ok)
				{
					cacheDto2.Entries.Add(cacheEntry);
				}
				else
				{
					log("[flags] " + item4 + ": проверка неполная, повторим в следующий раз");
				}
			}
			foreach (CacheHit hit in cacheEntry.Hits)
			{
				list.Add(new Hit(item2, item3, hit.Path, hit.Files));
			}
		}
		if (cacheDto2.Entries.Count != cacheDto.Entries.Count)
		{
			flag2 = true;
		}
		if (File.Exists(Path.Combine(gtaRoot, "mods", "update", "update.rpf")))
		{
			list.Insert(0, new Hit("mods", "mods", "mods/update/update.rpf", Array.Empty<string>()));
		}
		if (flag2)
		{
			try
			{
				Directory.CreateDirectory(cacheDir);
				string text2 = text + ".tmp";
				File.WriteAllText(text2, JsonSerializer.Serialize(cacheDto2, Json));
				File.Move(text2, text, overwrite: true);
			}
			catch (Exception ex2)
			{
				log("[flags] кеш конфликтов не записан: " + ex2.Message);
			}
		}
		if (list.Count > 0)
		{
			log("[flags] чужие флаги: " + string.Join("; ", list.Select((Hit h) => h.Path + ((h.Files.Count > 0) ? $" ({h.Files.Count})" : ""))));
		}
		return list;
		void Packs(string root, string where, string relRoot)
		{
			if (!Directory.Exists(root))
			{
				return;
			}
			foreach (string item6 in Directory.EnumerateDirectories(root).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				if (!(where == "dlcpack") || !IsOwnPack(Path.GetFileName(item6)))
				{
					string text3 = Path.Combine(item6, "dlc.rpf");
					if (File.Exists(text3))
					{
						packs.Add((text3, where, Path.GetFileName(item6).ToLowerInvariant(), relRoot + "/" + Path.GetFileName(item6).ToLowerInvariant() + "/dlc.rpf"));
					}
				}
			}
		}
	}

	internal static bool IsOwnPack(string folder)
	{
		return folder.StartsWith("miami_", StringComparison.OrdinalIgnoreCase);
	}

	private static CacheDto LoadCache(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				CacheDto cacheDto = JsonSerializer.Deserialize<CacheDto>(File.ReadAllText(path), Json);
				if (cacheDto != null && cacheDto.V == 1)
				{
					return cacheDto;
				}
			}
		}
		catch
		{
		}
		return new CacheDto
		{
			V = 1
		};
	}

	private static PackScan ScanRpf(string file, string rel, Action<string> log)
	{
		List<CacheHit> list = new List<CacheHit>();
		bool ok = true;
		try
		{
			RpfFile rpfFile = new RpfFile(file, rel);
			rpfFile.ScanStructure((string _) =>
			{
			}, (string e) =>
			{
				ok = false;
				log("[flags] " + rel + ": " + e);
			});
			foreach (RpfFile f in FlagGame.Flatten(rpfFile))
			{
				if (f.LastException != null)
				{
					ok = false;
					log("[flags] " + f.Path + ": " + f.LastException.Message);
				}
				List<string> list2 = (from e in (f.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
					where e.File == f && FlagCatalog.FileSignature.IsMatch(e.Name)
					select e.Name.ToLowerInvariant()).Distinct().OrderBy((string n) => n, StringComparer.Ordinal).ToList();
				if (list2.Count > 0)
				{
					list.Add(new CacheHit
					{
						Path = f.Path.Replace('\\', '/'),
						Files = list2
					});
				}
			}
		}
		catch (Exception ex)
		{
			ok = false;
			log("[flags] " + rel + " не прочитан: " + ex.Message);
		}
		return new PackScan(list, ok);
	}
}
