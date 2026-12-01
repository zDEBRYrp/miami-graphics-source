using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Services.Billboards;
using MiamiGraphics.Core.Services.Clothing;
using MiamiGraphics.Core.Services.Mapping;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Overlays;

public static class OverlayWorks
{
	public const string MergedRpfName = "miami_overlays.rpf";

	public const string OrigFile = "orig.ytd";

	public const string TexFile = "tex.png";

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public const int ThumbSize = 256;

	public static string? RootOverride { get; set; }

	public static string Root => RootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "overlay_works");

	public static string CacheDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "cache", "overlays");

	private static string BuiltPath => Path.Combine(Root, "built.txt");

	public static string WorkDir(string id)
	{
		return Path.Combine(Root, "works", id);
	}

	public static List<OverlayWork> List()
	{
		string path = Path.Combine(Root, "works");
		if (!Directory.Exists(path))
		{
			return new List<OverlayWork>();
		}
		List<OverlayWork> list = new List<OverlayWork>();
		foreach (string item in Directory.EnumerateDirectories(path))
		{
			OverlayWork overlayWork = Load(Path.GetFileName(item));
			if (overlayWork != null)
			{
				list.Add(overlayWork);
			}
		}
		return list.OrderByDescending((OverlayWork w) => w.CreatedAt).ToList();
	}

	public static OverlayWork? Load(string id)
	{
		if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains(".."))
		{
			return null;
		}
		string path = Path.Combine(WorkDir(id), "work.json");
		try
		{
			return File.Exists(path) ? JsonSerializer.Deserialize<OverlayWork>(File.ReadAllText(path)) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Save(OverlayWork w)
	{
		w.UpdatedAt = DateTime.UtcNow;
		w.Version++;
		Directory.CreateDirectory(WorkDir(w.Id));
		string text = Path.Combine(WorkDir(w.Id), "work.json.tmp");
		File.WriteAllText(text, JsonSerializer.Serialize(w, JsonOpts));
		File.Move(text, Path.Combine(WorkDir(w.Id), "work.json"), overwrite: true);
	}

	public static void Delete(string id)
	{
		string path = WorkDir(id);
		if (Load(id) != null && Directory.Exists(path))
		{
			Directory.Delete(path, recursive: true);
		}
	}

	public static string Signature(IEnumerable<OverlayWork> works)
	{
		return string.Join(";", works.Where((OverlayWork w) => w.Installed).OrderBy((OverlayWork w) => w.Id, StringComparer.Ordinal).Select((OverlayWork w) =>
		{
			if (w.Source == null)
			{
				string path = Path.Combine(WorkDir(w.Id), "tex.png");
				return $"{w.Id}:{(File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0)}{(OwnTxd(w) ? ":own" : "")}";
			}
			return $"{w.Id}:{w.SourceGender}|{w.Source}";
		}));
	}

	public static string? ReadBuilt()
	{
		try
		{
			return File.Exists(BuiltPath) ? File.ReadAllText(BuiltPath) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void WriteBuilt(string signature)
	{
		try
		{
			Directory.CreateDirectory(Root);
			File.WriteAllText(BuiltPath, signature);
		}
		catch
		{
		}
	}

	public static byte[]? ReadOriginal(string gtaRoot, OverlayItem item)
	{
		string path = OriginalCachePath(item);
		if (File.Exists(path))
		{
			return File.ReadAllBytes(path);
		}
		if (item.R2Folder != null)
		{
			return null;
		}
		byte[] array = ReadFromGame(gtaRoot, item.Src, item.File);
		if (array == null)
		{
			return null;
		}
		WriteCache(path, array);
		return array;
	}

	public static string OriginalCachePath(OverlayItem item)
	{
		return Path.Combine(CacheDir, item.File);
	}

	public static void WriteCache(string path, byte[] bytes)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
		File.WriteAllBytes(text, bytes);
		try
		{
			File.Move(text, path, overwrite: false);
		}
		catch (IOException) when (File.Exists(path))
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static void DropCache(OverlayItem item)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item.File);
		string[] array = new string[3]
		{
			OriginalCachePath(item),
			Path.Combine(CacheDir, fileNameWithoutExtension + ".png"),
			Path.Combine(CacheDir, "thumb", fileNameWithoutExtension + ".webp")
		};
		foreach (string path in array)
		{
			try
			{
				File.Delete(path);
			}
			catch
			{
			}
		}
	}

	public static byte[]? OriginalPng(string gtaRoot, OverlayItem item)
	{
		string path = Path.Combine(CacheDir, Path.GetFileNameWithoutExtension(item.File) + ".png");
		if (File.Exists(path))
		{
			return File.ReadAllBytes(path);
		}
		byte[] array = ReadOriginal(gtaRoot, item);
		if (array == null)
		{
			return null;
		}
		byte[] array2 = TexturePng(array, item.Txt);
		WriteCache(path, array2);
		return array2;
	}

	public static byte[]? OriginalThumb(string gtaRoot, OverlayItem item)
	{
		string path = Path.Combine(CacheDir, "thumb", Path.GetFileNameWithoutExtension(item.File) + ".webp");
		if (File.Exists(path))
		{
			return File.ReadAllBytes(path);
		}
		byte[] array = OriginalPng(gtaRoot, item);
		if (array == null)
		{
			return null;
		}
		using MagickImage magickImage = new MagickImage(array);
		if (magickImage.Width > 256 || magickImage.Height > 256)
		{
			magickImage.Resize(new MagickGeometry(256u, 256u));
		}
		magickImage.Quality = 85u;
		byte[] array2 = magickImage.ToByteArray(MagickFormat.WebP);
		WriteCache(path, array2);
		return array2;
	}

	public static byte[]? ReadFromGame(string gtaRoot, string src, string file)
	{
		string[] array = src.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		int num = Array.FindIndex(array, (string p) => p.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
		if (num < 0 || array.Any((string p) => p == ".."))
		{
			return null;
		}
		string text = Path.Combine(new string[1] { gtaRoot }.Concat(array.Take(num + 1)).ToArray());
		if (!File.Exists(text))
		{
			return null;
		}
		VanillaGameIndex.EnsureKeys();
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text);
		string[] inner = array.Skip(num + 1).Append(file).ToArray();
		return BillboardArchiveNav.Read(rageArchiveWrapper.Root, inner, null);
	}

	public static OverlayWork Create(string gtaRoot, OverlayItem item, string? name)
	{
		byte[] array = ReadOriginal(gtaRoot, item) ?? throw new FileNotFoundException((item.R2Folder != null) ? ("Картинка Majestic не скачалась (" + item.File + ") - проверь интернет и попробуй ещё раз.") : ("В игре нет " + item.File + " - проверь целостность файлов игры."));
		OverlayWork overlayWork = new OverlayWork
		{
			Id = DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6),
			Name = (string.IsNullOrWhiteSpace(name) ? (item.Name ?? item.Id) : name.Trim()),
			Kind = item.Kind,
			ItemId = item.Id,
			Gender = item.Gender,
			Txd = item.Txd,
			Txt = item.Txt,
			File = item.File,
			CreatedAt = DateTime.UtcNow
		};
		Directory.CreateDirectory(WorkDir(overlayWork.Id));
		File.WriteAllBytes(Path.Combine(WorkDir(overlayWork.Id), "orig.ytd"), array);
		File.WriteAllBytes(Path.Combine(WorkDir(overlayWork.Id), "tex.png"), TexturePng(array, item.Txt));
		Save(overlayWork);
		return overlayWork;
	}

	public static OverlayWork SetSwap(OverlayWork? w, OverlayItem item, OverlayItem source, string? name)
	{
		if (w == null)
		{
			w = new OverlayWork
			{
				Id = DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6),
				Kind = item.Kind,
				ItemId = item.Id,
				Gender = item.Gender,
				Txd = item.Txd,
				Txt = item.Txt,
				File = item.File,
				CreatedAt = DateTime.UtcNow
			};
		}
		w.Name = (string.IsNullOrWhiteSpace(name) ? (source.Name ?? source.Id) : name.Trim());
		w.Source = source.Id;
		w.SourceGender = source.Gender;
		Save(w);
		return w;
	}

	public static void EnsureOriginal(string gtaRoot, OverlayWork w, OverlayItem item)
	{
		string path = Path.Combine(WorkDir(w.Id), "orig.ytd");
		if (!File.Exists(path))
		{
			byte[] bytes = ReadOriginal(gtaRoot, item) ?? throw new FileNotFoundException((item.R2Folder != null) ? ("Картинка Majestic не скачалась (" + item.File + ") - проверь интернет и попробуй ещё раз.") : ("В игре нет " + item.File + " - проверь целостность файлов игры."));
			Directory.CreateDirectory(WorkDir(w.Id));
			File.WriteAllBytes(path, bytes);
		}
	}

	public static void SetTexture(OverlayWork w, byte[] image)
	{
		w.Source = null;
		w.SourceGender = null;
		var (num, num2) = TextureSize(File.ReadAllBytes(Path.Combine(WorkDir(w.Id), "orig.ytd")), w.Txt);
		using MagickImage magickImage = new MagickImage(image);
		bool flag = magickImage.Width > num && magickImage.Width <= 2048 && magickImage.Width * num2 == magickImage.Height * num;
		if ((magickImage.Width != num || magickImage.Height != num2) && !flag)
		{
			magickImage.Resize(new MagickGeometry((uint)num, (uint)num2)
			{
				IgnoreAspectRatio = true
			});
		}
		File.WriteAllBytes(Path.Combine(WorkDir(w.Id), "tex.png"), magickImage.ToByteArray(MagickFormat.Png32));
		Save(w);
	}

	public static bool HasPicture(OverlayWork w)
	{
		if (w.Source == null && File.Exists(Path.Combine(WorkDir(w.Id), "orig.ytd")))
		{
			return File.Exists(Path.Combine(WorkDir(w.Id), "tex.png"));
		}
		return false;
	}

	public static bool OwnTxd(OverlayWork w)
	{
		if (w.Source == null && w.Kind == "tattoo")
		{
			return OverlayCatalog.Find(w.ItemId, w.Gender)?.Coll != null;
		}
		return false;
	}

	public static string OwnTxdName(OverlayWork w)
	{
		return "miami_tat_" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(w.Id))).Substring(0, 8).ToLowerInvariant();
	}

	public static byte[]? BuildRpf(IEnumerable<OverlayWork> works)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (OverlayWork item in from w in works
			where w.Installed && HasPicture(w)
			orderby w.UpdatedAt
			select w)
		{
			string path = WorkDir(item.Id);
			byte[] array = File.ReadAllBytes(Path.Combine(path, "orig.ytd"));
			byte[] png = File.ReadAllBytes(Path.Combine(path, "tex.png"));
			if (OwnTxd(item))
			{
				string text = OwnTxdName(item);
				dictionary[text + ".ytd"] = ClothingSlim.Slim(text + ".ytd", OwnYtd(array, item.Txt, png, text));
			}
			else
			{
				dictionary[item.File] = ClothingSlim.Slim(item.File, ReplaceNamed(array, item.Txt, png));
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		string text2 = Path.Combine(Path.GetTempPath(), "mg_overlays_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			SyntheticArmorRpfBuilder.BuildRoot(text2, dictionary.Select((KeyValuePair<string, byte[]> kv) => new SyntheticArmorRpfBuilder.FileEntry
			{
				FileName = kv.Key,
				FileBytes = kv.Value,
				IsResource = true
			}).ToList());
			return File.ReadAllBytes(text2);
		}
		finally
		{
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
		}
	}

	public static byte[] TexturePng(byte[] ytdBytes, string txt)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture texture = Pick(ytdFile, txt);
		if (texture.Format == TextureFormat.D3DFMT_A8)
		{
			byte[] array = texture.Data?.FullData;
			if (array != null)
			{
				int num = texture.Width * texture.Height;
				byte[] array2 = new byte[num * 4];
				for (int i = 0; i < num && i < array.Length; i++)
				{
					array2[i * 4 + 3] = array[i];
				}
				using MagickImage magickImage = new MagickImage(array2, new PixelReadSettings(texture.Width, texture.Height, StorageType.Char, PixelMapping.RGBA));
				return magickImage.ToByteArray(MagickFormat.Png32);
			}
		}
		return GunSkinTextures.ToPng(texture);
	}

	public static (int W, int H) TextureSize(byte[] ytdBytes, string txt)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture texture = Pick(ytdFile, txt);
		return (W: texture.Width, H: texture.Height);
	}

	public static byte[] ReplaceNamed(byte[] ytdBytes, string txt, byte[] png)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		SetPixels(Pick(ytdFile, txt), png);
		return ytdFile.Save();
	}

	public static byte[] OwnYtd(byte[] origYtd, string txt, byte[] png, string name)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(origYtd);
		Texture texture = Pick(ytdFile, txt);
		SetPixels(texture, png);
		texture.Name = name;
		texture.NameHash = JenkHash.GenHash(name.ToLowerInvariant());
		ytdFile.TextureDict.BuildFromTextureList(new List<Texture> { texture });
		return ytdFile.Save();
	}

	private static void SetPixels(Texture tex, byte[] png)
	{
		(byte[] Bgra, int Width, int Height) tuple = GunSkinTextures.PngToBgra(png);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		tex.Width = (ushort)item2;
		tex.Height = (ushort)item3;
		tex.Depth = 1;
		tex.Stride = (ushort)(item2 * 4);
		tex.Format = TextureFormat.D3DFMT_A8R8G8B8;
		tex.Levels = 1;
		tex.Data = new TextureData
		{
			FullData = item
		};
	}

	private static Texture Pick(YtdFile ytd, string txt)
	{
		Texture[] source = ytd.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
		return source.FirstOrDefault((Texture t) => string.Equals(t.Name, txt, StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault() ?? throw new InvalidDataException("в ytd нет текстур");
	}
}
