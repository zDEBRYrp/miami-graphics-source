using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.Resources.GTA5;

namespace MiamiGraphics.Core.Services;

public static class OversizedResourceShrinker
{
	public sealed record Outcome(byte[] Bytes, bool Changed, long BeforeBytes, long AfterBytes, IReadOnlyList<string> Steps);

	private const uint Rsc7Magic = 927159122u;

	public const long DefaultTargetBytes = 100663296L;

	private const int MinSide = 512;

	public static long PayloadSizeFromHeader(byte[] bytes)
	{
		if (bytes == null || bytes.Length < 16)
		{
			return -1L;
		}
		if (BitConverter.ToUInt32(bytes, 0) != 927159122)
		{
			return -1L;
		}
		uint systemFlags = BitConverter.ToUInt32(bytes, 8);
		uint graphicsFlags = BitConverter.ToUInt32(bytes, 12);
		return ResourceFile_GTA5_pc.PayloadSizeFromFlags(systemFlags, graphicsFlags);
	}

	public static bool IsShrinkable(string fileName)
	{
		if (!fileName.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) && !fileName.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
		{
			return fileName.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static Outcome ShrinkIfNeeded(string fileName, byte[] bytes, long targetBytes = 100663296L, bool batch = false)
	{
		if (TexCoreShadow.TryShrinkCore(fileName, bytes, targetBytes, batch, out Outcome outcome) && (object)outcome != null)
		{
			return outcome;
		}
		byte[] array = TexCoreShadow.ShrinkInput(fileName, bytes, targetBytes);
		Stopwatch stopwatch = Stopwatch.StartNew();
		Outcome outcome2 = ShrinkIfNeededMg(fileName, bytes, targetBytes, batch);
		if (array != null)
		{
			TexCoreShadow.Shrink(fileName, array, targetBytes, batch, outcome2, stopwatch.ElapsedMilliseconds);
		}
		return outcome2;
	}

	private static Outcome ShrinkIfNeededMg(string fileName, byte[] bytes, long targetBytes, bool batch)
	{
		List<string> list = new List<string>();
		long num = PayloadSizeFromHeader(bytes);
		if (num < 0 || num <= targetBytes || !IsShrinkable(fileName))
		{
			return new Outcome(bytes, Changed: false, num, num, list);
		}
		try
		{
			bool flag = fileName.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase);
			bool flag2 = fileName.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase);
			YdrFile ydrFile = null;
			YddFile yddFile = null;
			YtdFile ytdFile = null;
			List<TextureDictionary> list2 = new List<TextureDictionary>();
			if (flag)
			{
				ydrFile = new YdrFile();
				ydrFile.Load(bytes);
				list2.Add(ydrFile.Drawable?.ShaderGroup?.TextureDictionary);
			}
			else if (flag2)
			{
				yddFile = new YddFile();
				yddFile.Load(bytes);
				Drawable[] array = yddFile.DrawableDict?.Drawables?.data_items ?? Array.Empty<Drawable>();
				for (int i = 0; i < array.Length; i++)
				{
					list2.Add(array[i]?.ShaderGroup?.TextureDictionary);
				}
			}
			else
			{
				ytdFile = new YtdFile();
				ytdFile.Load(bytes);
				list2.Add(ytdFile.TextureDict);
			}
			List<Texture> list3 = list2.SelectMany((TextureDictionary d) => d?.Textures?.data_items ?? Array.Empty<Texture>()).Where((Texture t) =>
			{
				byte[] array2 = t?.Data?.FullData;
				return array2 != null && array2.Length > 0;
			}).ToList();
			if (list3 == null || list3.Count == 0)
			{
				list.Add(fileName + ": текстур нет, ужимать нечего");
				return new Outcome(bytes, Changed: false, num, num, list);
			}
			byte[] bytes2 = bytes;
			long num2 = num;
			for (int num3 = 0; num3 < 24; num3++)
			{
				if (num2 <= targetBytes)
				{
					break;
				}
				if (batch)
				{
					long num4 = num2 - targetBytes;
					long num5 = 0L;
					int num6 = 0;
					while (num5 < num4 + num4 / 8)
					{
						Texture texture = list3.Where((Texture x) => Math.Max(x.Width, x.Height) > 512).OrderByDescending((Func<Texture, long>)((Texture x) => x.Data.FullData.Length)).FirstOrDefault();
						if (texture == null)
						{
							break;
						}
						long num7 = texture.Data.FullData.Length;
						string value = $"{texture.Width}x{texture.Height} {texture.Format}";
						var (w, h) = NextSize(texture);
						if (!Recode(texture, w, h, out string why))
						{
							list.Add($"{fileName}: {texture.Name} {value} не ужалась ({why})");
							list3.Remove(texture);
						}
						else
						{
							num5 += num7 - texture.Data.FullData.Length;
							num6++;
						}
					}
					if (num6 == 0)
					{
						break;
					}
					if (flag)
					{
						bytes2 = ydrFile.Save();
					}
					else
					{
						bytes2 = (flag2 ? yddFile.Save() : ytdFile.Save());
					}
					long num8 = PayloadSizeFromHeader(bytes2);
					list.Add($"{fileName}: ужато текстур {num6}, {Mb(num2)} -> {Mb(num8)}");
					num2 = num8;
					continue;
				}
				Texture texture2 = list3.Where((Texture t) => Math.Max(t.Width, t.Height) > 512).OrderByDescending((Func<Texture, long>)((Texture t) => t.Data.FullData.Length)).FirstOrDefault();
				if (texture2 == null)
				{
					break;
				}
				bool flag3 = IsUncompressed(texture2.Format);
				bool flag4 = !flag3;
				if (flag4)
				{
					TextureFormat format = texture2.Format;
					bool flag5 = ((format == TextureFormat.D3DFMT_DXT3 || format == TextureFormat.D3DFMT_DXT5) ? true : false);
					flag4 = flag5;
				}
				bool flag6 = flag4 && IsOpaque(texture2);
				bool num9 = flag3 | flag6;
				int w2 = (num9 ? texture2.Width : Math.Max(1, texture2.Width / 2));
				int h2 = (num9 ? texture2.Height : Math.Max(1, texture2.Height / 2));
				string value2 = $"{texture2.Width}x{texture2.Height} {texture2.Format}";
				if (!Recode(texture2, w2, h2, out string why2))
				{
					list.Add($"{fileName}: {texture2.Name} {value2} не ужалась ({why2})");
					list3.Remove(texture2);
				}
				else
				{
					if (flag)
					{
						bytes2 = ydrFile.Save();
					}
					else
					{
						bytes2 = (flag2 ? yddFile.Save() : ytdFile.Save());
					}
					long num10 = PayloadSizeFromHeader(bytes2);
					list.Add($"{fileName}: {texture2.Name} {value2} -> {texture2.Width}x{texture2.Height} {texture2.Format}, {Mb(num2)} -> {Mb(num10)}");
					num2 = num10;
				}
			}
			if (num2 > targetBytes)
			{
				list.Add($"{fileName}: осталось {Mb(num2)} при потолке {Mb(targetBytes)} - отдаём как есть");
				return new Outcome(bytes, Changed: false, num, num, list);
			}
			return new Outcome(bytes2, Changed: true, num, num2, list);
		}
		catch (Exception ex)
		{
			list.Add($"{fileName}: ужать не удалось - {ex.GetType().Name}: {ex.Message}");
			return new Outcome(bytes, Changed: false, num, num, list);
		}
	}

	private static (int w, int h) NextSize(Texture t)
	{
		bool flag = IsUncompressed(t.Format);
		if (!flag)
		{
			TextureFormat format = t.Format;
			bool flag2 = ((format == TextureFormat.D3DFMT_DXT3 || format == TextureFormat.D3DFMT_DXT5) ? true : false);
			flag = flag2 && IsOpaque(t);
		}
		if (!flag)
		{
			return (w: Math.Max(1, t.Width / 2), h: Math.Max(1, t.Height / 2));
		}
		return (w: t.Width, h: t.Height);
	}

	private static bool IsUncompressed(TextureFormat f)
	{
		if (f == TextureFormat.D3DFMT_A8R8G8B8 || f == TextureFormat.D3DFMT_A8B8G8R8)
		{
			return true;
		}
		return false;
	}

	private static bool Recode(Texture tex, int w, int h, out string why)
	{
		why = "";
		byte[] dDSFile;
		try
		{
			dDSFile = DDSIO.GetDDSFile(tex);
		}
		catch (Exception ex)
		{
			why = "экспорт DDS: " + ex.Message;
			return false;
		}
		byte[] ddsfile;
		try
		{
			using MagickImage magickImage = new MagickImage(dDSFile);
			bool isOpaque = magickImage.IsOpaque;
			if (w != tex.Width || h != tex.Height)
			{
				magickImage.Resize((uint)w, (uint)h);
			}
			magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", isOpaque ? "dxt1" : PickCompression(tex.Format));
			magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", MipCount(w, h).ToString());
			magickImage.Format = MagickFormat.Dds;
			ddsfile = magickImage.ToByteArray();
		}
		catch (Exception ex2)
		{
			why = "ImageMagick: " + ex2.Message;
			return false;
		}
		Texture texture;
		try
		{
			texture = DDSIO.GetTexture(ddsfile);
		}
		catch (Exception ex3)
		{
			why = "импорт DDS: " + ex3.Message;
			return false;
		}
		byte[] array = texture?.Data?.FullData;
		if (array == null || array.Length <= 0)
		{
			why = "пустая текстура после импорта";
			return false;
		}
		tex.Width = texture.Width;
		tex.Height = texture.Height;
		tex.Depth = texture.Depth;
		tex.Stride = texture.Stride;
		tex.Format = texture.Format;
		tex.Levels = texture.Levels;
		tex.Data = texture.Data;
		return true;
	}

	private static bool IsOpaque(Texture tex)
	{
		try
		{
			byte[] pixels = DDSIO.GetPixels(tex, 0);
			if (pixels == null || pixels.Length < (long)tex.Width * (long)tex.Height * 4)
			{
				return false;
			}
			for (int i = 3; i < pixels.Length; i += 4)
			{
				if (pixels[i] != byte.MaxValue)
				{
					return false;
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string PickCompression(TextureFormat f)
	{
		if (f != TextureFormat.D3DFMT_DXT1)
		{
			return "dxt5";
		}
		return "dxt1";
	}

	private static int MipCount(int w, int h)
	{
		int num = 1;
		int num2 = Math.Max(w, h);
		while (num2 > 4)
		{
			num2 >>= 1;
			num++;
		}
		return num;
	}

	public static List<string> ShrinkIn(IArchiveDirectory root, long targetBytes = 100663296L)
	{
		List<(IArchiveDirectory dir, IArchiveFile file, Outcome r)> todo = new List<(IArchiveDirectory, IArchiveFile, Outcome)>();
		Walk(root);
		List<string> list = new List<string>();
		foreach (var item4 in todo)
		{
			IArchiveDirectory item = item4.dir;
			IArchiveFile item2 = item4.file;
			Outcome item3 = item4.r;
			string name = item2.Name;
			item.DeleteFile(item2);
			IArchiveResourceFile archiveResourceFile = item.CreateResourceFile();
			archiveResourceFile.Name = name;
			archiveResourceFile.Import(new MemoryStream(item3.Bytes));
			list.Add(Describe(name, item3));
		}
		return list;
		void Walk(IArchiveDirectory dir)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				Outcome outcome = ShrinkEntryIfOversized(archiveFile, targetBytes);
				if ((object)outcome != null)
				{
					todo.Add((dir, archiveFile, outcome));
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				Walk(directories[i]);
			}
		}
	}

	public static Outcome? ShrinkEntryIfOversized(IArchiveFile f, long targetBytes = 100663296L)
	{
		if (!IsOversizedEntry(f, targetBytes))
		{
			return null;
		}
		Outcome outcome;
		try
		{
			outcome = ShrinkIfNeeded(f.Name, PatchCustomizationSupport.GetRealFileBytes(f), targetBytes, batch: true);
		}
		catch
		{
			return null;
		}
		if (!outcome.Changed)
		{
			return null;
		}
		return outcome;
	}

	public static bool IsOversizedEntry(IArchiveFile f, long targetBytes = 100663296L)
	{
		if (f is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper && IsShrinkable(f.Name ?? ""))
		{
			return ResourceFile_GTA5_pc.PayloadSizeFromFlags(rageArchiveResourceFileWrapper.SystemFlags, rageArchiveResourceFileWrapper.GraphicsFlags) > targetBytes;
		}
		return false;
	}

	public static byte[] ReadEntryBytes(IArchiveFile f)
	{
		return PatchCustomizationSupport.GetRealFileBytes(f);
	}

	public static string Describe(string name, Outcome r)
	{
		return $"{name} {Mb(r.BeforeBytes)} -> {Mb(r.AfterBytes)}";
	}

	private static string Mb(long b)
	{
		return ((double)b / 1048576.0).ToString("0.0") + " МБ";
	}
}
