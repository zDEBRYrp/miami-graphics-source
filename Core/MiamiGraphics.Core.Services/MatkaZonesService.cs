using System;
using System.Globalization;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class MatkaZonesService
{
	public const string FolderName = "matka_zones";

	public const string FileName = "matka_zones.rpf";

	public const string DefaultColor = "#3ADB19";

	public const double DefaultGlow = 10.0;

	public static void Apply(string updateRpfPath, byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			throw new ArgumentException("matka rpf bytes empty", "bytes");
		}
		OverlayPackService.Set(updateRpfPath, "matka_zones", "matka_zones.rpf", bytes);
	}

	public static bool TryParseColor(string? hex, out byte r, out byte g, out byte b)
	{
		r = (g = (b = 0));
		string text = (hex ?? "").Trim().TrimStart('#');
		if (text.Length != 6)
		{
			return false;
		}
		if (byte.TryParse(text.AsSpan(0, 2), NumberStyles.HexNumber, null, out r) && byte.TryParse(text.AsSpan(2, 2), NumberStyles.HexNumber, null, out g))
		{
			return byte.TryParse(text.AsSpan(4, 2), NumberStyles.HexNumber, null, out b);
		}
		return false;
	}

	internal static byte[] SolidDxt5(byte r, byte g, byte b, byte alpha = byte.MaxValue)
	{
		ushort num = (ushort)(((r * 31 + 127) / 255 << 11) | ((g * 63 + 127) / 255 << 5) | ((b * 31 + 127) / 255));
		return new byte[16]
		{
			alpha,
			alpha,
			0,
			0,
			0,
			0,
			0,
			0,
			(byte)num,
			(byte)(num >> 8),
			(byte)num,
			(byte)(num >> 8),
			0,
			0,
			0,
			0
		};
	}

	public static byte[] Recolor(byte[] pack, string? hex, double? opacity = null, double? glow = null)
	{
		if (pack == null || pack.Length == 0)
		{
			throw new ArgumentException("matka rpf bytes empty", "pack");
		}
		opacity = ZoneLookMath.NormOpacity(opacity);
		glow = ZoneLookMath.NormGlow(glow, 10.0);
		bool flag = string.IsNullOrWhiteSpace(hex) || string.Equals(hex.Trim().TrimStart('#'), "#3ADB19".TrimStart('#'), StringComparison.OrdinalIgnoreCase);
		if (flag && !opacity.HasValue && !glow.HasValue)
		{
			return pack;
		}
		byte r = 58;
		byte g = 219;
		byte b = 25;
		if (!flag && !TryParseColor(hex, out r, out g, out b))
		{
			throw new ArgumentException("bad color: " + hex, "hex");
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_matka_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "matka_zones.rpf");
		try
		{
			File.WriteAllBytes(text2, pack);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				IArchiveResourceFile archiveResourceFile = rageArchiveWrapper.Root.GetFiles().OfType<IArchiveResourceFile>().FirstOrDefault((IArchiveResourceFile f) => f.Name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("matka_zones.rpf has no .ydr");
				byte[] data;
				using (MemoryStream memoryStream = new MemoryStream())
				{
					archiveResourceFile.Export(memoryStream);
					data = memoryStream.ToArray();
				}
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(data);
				Texture[] array = ydrFile.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
				if (array == null || array.Length == 0)
				{
					throw new InvalidDataException("matka_zones .ydr has no texture");
				}
				byte[] fullData = SolidDxt5(r, g, b, ZoneLookMath.AlphaOf(opacity));
				if (glow.HasValue)
				{
					double valueOrDefault = glow.GetValueOrDefault();
					if (!ZoneLookMath.SetGlow(ydrFile, (float)valueOrDefault))
					{
						throw new InvalidDataException("matka_zones .ydr has no emissivemultiplier");
					}
				}
				Texture[] array2 = array;
				foreach (Texture texture in array2)
				{
					if (texture != null)
					{
						texture.Width = 4;
						texture.Height = 4;
						texture.Depth = 1;
						texture.Stride = 4;
						texture.Levels = 1;
						texture.Format = TextureFormat.D3DFMT_DXT5;
						texture.Data = new TextureData
						{
							FullData = fullData
						};
					}
				}
				archiveResourceFile.Import(new MemoryStream(ydrFile.Save()));
				rageArchiveWrapper.Flush();
			}
			return File.ReadAllBytes(text2);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static void Remove(string updateRpfPath)
	{
		OverlayPackService.Set(updateRpfPath, "matka_zones", "matka_zones.rpf", null);
	}

	public static bool IsApplied(string updateRpfPath)
	{
		return OverlayPackService.IsApplied(updateRpfPath, "matka_zones", "matka_zones.rpf");
	}
}
