using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.GasSigns;

public sealed class GasSignGame
{
	public sealed class Res
	{
		private readonly YtdFile? _ytd;

		private readonly YdrFile? _ydr;

		private readonly YddFile? _ydd;

		public string File { get; }

		public IReadOnlyList<TextureDictionary> Dicts { get; }

		public Res(string file, byte[] rsc)
		{
			File = file;
			List<TextureDictionary> list = new List<TextureDictionary>();
			string text = Path.GetExtension(file).ToLowerInvariant();
			byte[] data = (byte[])rsc.Clone();
			switch (text)
			{
			case ".ytd":
				_ytd = new YtdFile();
				_ytd.Load(data);
				if (_ytd.TextureDict != null)
				{
					list.Add(_ytd.TextureDict);
				}
				break;
			case ".ydr":
			{
				_ydr = new YdrFile();
				_ydr.Load(data);
				TextureDictionary textureDictionary2 = _ydr.Drawable?.ShaderGroup?.TextureDictionary;
				if (textureDictionary2 != null)
				{
					list.Add(textureDictionary2);
				}
				break;
			}
			case ".ydd":
			{
				_ydd = new YddFile();
				_ydd.Load(data);
				Drawable[] array = _ydd.Drawables ?? Array.Empty<Drawable>();
				for (int i = 0; i < array.Length; i++)
				{
					TextureDictionary textureDictionary = array[i]?.ShaderGroup?.TextureDictionary;
					if (textureDictionary != null)
					{
						list.Add(textureDictionary);
					}
				}
				break;
			}
			default:
				throw new GasSignException("bad_input", file + ": не ytd, ydr или ydd");
			}
			Dicts = list;
		}

		public List<Texture> Find(string name)
		{
			uint num = JenkHash.GenHash(name.ToLowerInvariant());
			List<Texture> list = new List<Texture>();
			foreach (TextureDictionary dict in Dicts)
			{
				Texture[] array = dict.Textures?.data_items ?? Array.Empty<Texture>();
				uint[] array2 = dict.TextureNameHashes?.data_items ?? Array.Empty<uint>();
				for (int i = 0; i < array.Length; i++)
				{
					Texture texture = array[i];
					if (texture != null && !list.Contains(texture) && (string.Equals(texture.Name, name, StringComparison.OrdinalIgnoreCase) || (i < array2.Length && array2[i] == num)))
					{
						list.Add(texture);
					}
				}
			}
			return list;
		}

		public byte[] Save()
		{
			return _ytd?.Save() ?? _ydr?.Save() ?? _ydd.Save();
		}
	}

	private readonly Dictionary<string, byte[]> _rsc;

	public string Root { get; }

	public string Stamp { get; }

	public IReadOnlyList<string> Missing { get; }

	public IReadOnlyList<string> Modified { get; }

	private GasSignGame(string root, string stamp, Dictionary<string, byte[]> rsc, List<string> missing, List<string> modified)
	{
		Root = root;
		Stamp = stamp;
		_rsc = rsc;
		Missing = missing;
		Modified = modified;
	}

	public bool Has(string file)
	{
		return _rsc.ContainsKey(file);
	}

	public byte[]? FileRsc(string file)
	{
		if (!_rsc.TryGetValue(file, out byte[] value))
		{
			return null;
		}
		return value;
	}

	public static string MakeStamp(string gtaRoot)
	{
		StringBuilder stringBuilder = new StringBuilder(Path.GetFullPath(gtaRoot).ToLowerInvariant());
		foreach (string item in GasSignCatalog.AllFiles.Select((GasSignCatalog.SheetFile f) => f.Archive).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			FileInfo fileInfo = new FileInfo(Path.Combine(gtaRoot, item));
			stringBuilder.Append('|').Append(item).Append(':')
				.Append(fileInfo.Exists ? $"{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}" : "-");
		}
		return stringBuilder.ToString();
	}

	public static GasSignGame Open(string gtaRoot, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (string.IsNullOrWhiteSpace(gtaRoot) || !File.Exists(Path.Combine(gtaRoot, "x64a.rpf")))
		{
			throw new GasSignException("no_game", "папка игры не найдена");
		}
		try
		{
			VanillaGameIndex.EnsureKeys();
		}
		catch (Exception ex)
		{
			throw new GasSignException("no_keys", "ключи игры не найдены: " + ex.Message, ex);
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		Stopwatch stopwatch = Stopwatch.StartNew();
		foreach (IGrouping<(string, string), GasSignCatalog.SheetFile> item3 in from f in GasSignCatalog.AllFiles
			group f by (f.Archive.ToLowerInvariant(), f.Inner.ToLowerInvariant()))
		{
			(string, string) key = item3.Key;
			string item = key.Item1;
			string item2 = key.Item2;
			string path = Path.Combine(gtaRoot, item);
			HashSet<string> hashSet = new HashSet<string>(item3.Select((GasSignCatalog.SheetFile f) => f.File), StringComparer.OrdinalIgnoreCase);
			if (!File.Exists(path))
			{
				list.AddRange(hashSet);
				continue;
			}
			Dictionary<string, byte[]> dictionary2;
			try
			{
				dictionary2 = ReadNested(path, item, item2, hashSet, log);
			}
			catch (GasSignException)
			{
				throw;
			}
			catch (Exception ex3)
			{
				throw new GasSignException("error", $"{item}/{item2} не читается: {ex3.Message}", ex3);
			}
			foreach (string item4 in hashSet)
			{
				if (!dictionary2.TryGetValue(item4, out var value))
				{
					list.Add(item4);
					continue;
				}
				dictionary[item4] = value;
				if (GasSignCatalog.VanillaSha.TryGetValue(item4, out string value2) && !value2.Equals(MappingLodLights.ContentHash(value), StringComparison.OrdinalIgnoreCase))
				{
					list2.Add(item4);
				}
			}
		}
		log($"[gassigns] игра прочитана за {stopwatch.ElapsedMilliseconds} мс: файлов {dictionary.Count}, нет {list.Count}, изменены {list2.Count}");
		return new GasSignGame(gtaRoot, MakeStamp(gtaRoot), dictionary, list, list2);
	}

	private static Dictionary<string, byte[]> ReadNested(string path, string rel, string inner, HashSet<string> want, Action<string> log)
	{
		RpfFile rpf = new RpfFile(path, rel);
		rpf.ScanStructure((string _) =>
		{
		}, (string e) =>
		{
			log("[gassigns] " + rel + ": " + e);
		});
		RpfFile nested = (string.IsNullOrEmpty(inner) ? rpf : Flatten(rpf).FirstOrDefault((RpfFile f) => f != rpf && f.Path.Replace('\\', '/').EndsWith("/" + inner, StringComparison.OrdinalIgnoreCase)));
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (nested == null)
		{
			if (rpf.LastException != null)
			{
				throw new GasSignException("error", rel + " не читается: " + rpf.LastException.Message, rpf.LastException);
			}
			return dictionary;
		}
		using (FileStream input = new FileStream(nested.GetPhysicalFilePath(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		{
			using BinaryReader br = new BinaryReader(input);
			foreach (RpfResourceFileEntry item in from x in (nested.AllEntries ?? new List<RpfEntry>()).OfType<RpfResourceFileEntry>()
				where x.File == nested
				select x)
			{
				if (want.Contains(item.Name))
				{
					byte[] array = nested.ExtractFileResource(item, br);
					if (array == null)
					{
						log("[gassigns] " + item.Name + ": не извлечён");
					}
					else
					{
						dictionary[item.Name] = ResourceBuilder.AddResourceHeader(item, ResourceBuilder.Compress(array));
					}
				}
			}
			return dictionary;
		}
		static IEnumerable<RpfFile> Flatten(RpfFile f)
		{
			return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(Flatten));
		}
	}

	public (byte[] Bgra, int W, int H)? SheetPixels(GasSignCatalog.Sheet sheet)
	{
		(byte[], int, int)? result = null;
		foreach (GasSignCatalog.SheetFile file in sheet.Files)
		{
			byte[] array = FileRsc(file.File);
			if (array == null)
			{
				continue;
			}
			try
			{
				foreach (Texture item in new Res(file.File, array).Find(sheet.Texture))
				{
					if (!result.HasValue || item.Width * item.Height > result.Value.Item2 * result.Value.Item3)
					{
						result = (ArenaBuilder.Pixels(item), item.Width, item.Height);
					}
				}
			}
			catch (Exception)
			{
			}
		}
		return result;
	}
}
