using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using RageLib.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class GameMaps
{
	public sealed class Copy
	{
		public string Name { get; init; } = "";

		public string Archive { get; init; } = "";

		public string Inner { get; init; } = "";

		public string? PatchPath { get; init; }
	}

	private sealed record Raw(string Name, string Archive, string Inner, string? Dlc, string? Device);

	private readonly List<Copy> _copies;

	private static readonly object Gate = new object();

	private static (string stamp, List<Raw> raw)? _cache;

	private GameMaps(List<Copy> copies)
	{
		_copies = copies;
	}

	public IEnumerable<Copy> Copies(Func<string, bool> name)
	{
		return _copies.Where((Copy c) => name(c.Name));
	}

	public static GameMaps Open(string gtaRoot, IArchiveDirectory updateRoot, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		List<Raw> list = Scan(gtaRoot, log);
		Dictionary<string, string> dictionary = Mounts(MappingPropSwapInstall.ReadPlain(updateRoot, "common/data/extratitleupdatedata.meta"));
		Dictionary<string, HashSet<string>> dictionary2 = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		List<Copy> list2 = new List<Copy>();
		foreach (Raw item in list)
		{
			string patchPath = null;
			string value;
			if (item.Dlc == null)
			{
				patchPath = "x64/" + item.Inner;
			}
			else if (item.Device != null && dictionary.TryGetValue(item.Device, out value))
			{
				if (!dictionary2.TryGetValue(item.Dlc, out var value2))
				{
					value2 = (dictionary2[item.Dlc] = Declared(MappingPropSwapInstall.ReadPlain(updateRoot, "dlc_patch/" + value + "/content.xml") ?? ReadDlcFile(item.Archive, "content.xml"), item.Device));
				}
				if (value2 != null && value2.Contains(item.Inner))
				{
					patchPath = ("dlc_patch/" + value + "/" + item.Inner).ToLowerInvariant();
				}
			}
			list2.Add(new Copy
			{
				Name = item.Name,
				Archive = item.Archive,
				Inner = item.Inner,
				PatchPath = patchPath
			});
		}
		return new GameMaps(list2);
	}

	public Dictionary<string, byte[]>? Entries(Copy c)
	{
		MappingTryKeys();
		RpfFile top = new RpfFile(c.Archive, Path.GetFileName(c.Archive));
		top.ScanStructure((string _) =>
		{
		}, (string _) =>
		{
		});
		RpfFile nested = All(top).FirstOrDefault((RpfFile f) => f != top && Rel(f).Equals(c.Inner, StringComparison.OrdinalIgnoreCase));
		if (nested == null)
		{
			return null;
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string text = nested.Path.Replace('\\', '/') + "/";
		foreach (RpfFileEntry item in from x in (nested.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
			where x.File == nested
			select x)
		{
			byte[] array = nested.ExtractFile(item);
			if (array == null)
			{
				return null;
			}
			if (item is RpfResourceFileEntry entry)
			{
				array = ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array));
			}
			string text2 = item.Path.Replace('\\', '/');
			string key;
			if (!text2.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				key = item.Name;
			}
			else
			{
				string text3 = text2;
				int length = text.Length;
				key = text3.Substring(length, text3.Length - length);
			}
			dictionary[key] = array;
		}
		return dictionary;
	}

	private static List<Raw> Scan(string gtaRoot, Action<string> log)
	{
		List<(string, string)> list = (from item in Directory.EnumerateFiles(gtaRoot, "x64*.rpf")
			select ((string f, string dlc))(f: item, dlc: null)).ToList();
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
			foreach (string item in Directory.EnumerateDirectories(path))
			{
				if (!Path.GetFileName(item).StartsWith("miami_", StringComparison.OrdinalIgnoreCase))
				{
					string text = Path.Combine(item, "dlc.rpf");
					if (File.Exists(text))
					{
						list.Add((text, Path.GetFileName(item).ToLowerInvariant()));
					}
				}
			}
		}
		string text2 = string.Join("|", list.Select(((string f, string dlc) x) =>
		{
			FileInfo fileInfo = new FileInfo(x.f);
			return $"{fileInfo.FullName.ToLowerInvariant()}:{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}";
		}));
		lock (Gate)
		{
			(string, List<Raw>)? cache = _cache;
			if (cache.HasValue)
			{
				(string, List<Raw>) valueOrDefault = cache.GetValueOrDefault();
				if (valueOrDefault.Item1 == text2)
				{
					return valueOrDefault.Item2;
				}
			}
			MappingTryKeys();
			Stopwatch stopwatch = Stopwatch.StartNew();
			List<Raw> list2 = new List<Raw>();
			foreach (var (text3, text4) in list)
			{
				try
				{
					RpfFile top = new RpfFile(text3, Path.GetFileName(text3));
					top.ScanStructure((string _) =>
					{
					}, (string _) =>
					{
					});
					string device = ((text4 == null) ? null : DeviceOf(top));
					foreach (RpfFile f in from rpfFile in All(top)
						where rpfFile.Parent == top
						select rpfFile)
					{
						foreach (RpfFileEntry item2 in from x in (f.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
							where x.File == f
							select x)
						{
							if (item2.Name.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase))
							{
								list2.Add(new Raw(item2.Name.ToLowerInvariant(), text3, Rel(f).ToLowerInvariant(), text4, device));
							}
						}
					}
				}
				catch (Exception ex)
				{
					log($"[propswaps] {text3}: не прочитан ({ex.Message})");
				}
			}
			log($"[propswaps] архивы карты игры: {list.Count}, ymap {list2.Count}, {stopwatch.ElapsedMilliseconds} мс");
			_cache = (text2, list2);
			return list2;
		}
	}

	private static void MappingTryKeys()
	{
		try
		{
			VanillaGameIndex.EnsureKeys();
		}
		catch
		{
		}
	}

	private static IEnumerable<RpfFile> All(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(All));
	}

	private static string Rel(RpfFile f)
	{
		return string.Join("/", f.Path.Replace('\\', '/').Split('/').Skip(1));
	}

	private static string? DeviceOf(RpfFile top)
	{
		RpfFileEntry rpfFileEntry = (top.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>().FirstOrDefault((RpfFileEntry x) => x.File == top && x.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase));
		if (rpfFileEntry != null)
		{
			byte[] array = top.ExtractFile(rpfFileEntry);
			if (array != null)
			{
				try
				{
					string text = XDocument.Parse(ZalazyService.DecodeText(array)).Descendants().FirstOrDefault((XElement x) => x.Name.LocalName.Equals("deviceName", StringComparison.OrdinalIgnoreCase))?.Value.Trim();
					return string.IsNullOrEmpty(text) ? null : (text.TrimEnd(':', '/') + ":/");
				}
				catch
				{
					return null;
				}
			}
		}
		return null;
	}

	private static byte[]? ReadDlcFile(string dlcRpf, string name)
	{
		try
		{
			MappingTryKeys();
			RpfFile top = new RpfFile(dlcRpf, Path.GetFileName(dlcRpf));
			top.ScanStructure((string _) =>
			{
			}, (string _) =>
			{
			});
			RpfFileEntry rpfFileEntry = (top.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>().FirstOrDefault((RpfFileEntry x) => x.File == top && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			return (rpfFileEntry == null) ? null : top.ExtractFile(rpfFileEntry);
		}
		catch
		{
			return null;
		}
	}

	private static Dictionary<string, string> Mounts(byte[]? meta)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (meta == null)
		{
			return dictionary;
		}
		try
		{
			foreach (XElement item in XDocument.Parse(ZalazyService.DecodeText(meta)).Descendants("Item"))
			{
				string text = item.Element("deviceName")?.Value.Trim();
				string text2 = item.Element("path")?.Value.Trim().Replace('\\', '/');
				if (!string.IsNullOrEmpty(text) && text2 != null && text2.StartsWith("update:/dlc_patch/", StringComparison.OrdinalIgnoreCase))
				{
					string text3 = text2;
					int length = "update:/dlc_patch/".Length;
					string text4 = text3.Substring(length, text3.Length - length).Trim('/');
					if (text4.Length > 0 && !text4.Contains('/'))
					{
						dictionary[text.TrimEnd(':', '/') + ":/"] = text4;
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static HashSet<string>? Declared(byte[]? contentXml, string device)
	{
		if (contentXml == null)
		{
			return null;
		}
		try
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in from e in XDocument.Parse(ZalazyService.DecodeText(contentXml)).Descendants()
				where e.Name.LocalName.Equals("filename", StringComparison.OrdinalIgnoreCase)
				select e.Value.Trim())
			{
				if (item.StartsWith(device, StringComparison.OrdinalIgnoreCase))
				{
					string text = item;
					int length = device.Length;
					hashSet.Add(text.Substring(length, text.Length - length).Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase).Replace('\\', '/')
						.TrimStart('/')
						.ToLowerInvariant());
				}
			}
			return hashSet;
		}
		catch
		{
			return null;
		}
	}
}
