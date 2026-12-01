using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using ImageMagick;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Arena;

internal static class MagickDdsStrips
{
	private const int StripRows = 256;

	internal const long MinPixels = 1048576L;

	private static int _ok;

	private static readonly object _checkGate = new object();

	private static int Workers => HeavyWork.Workers;

	private static bool IsPow2(uint v)
	{
		if (v != 0)
		{
			return (v & (v - 1)) == 0;
		}
		return false;
	}

	public static byte[]? TryEncode(MagickImage img, bool dxt1, bool clusterFit, int mipmaps)
	{
		bool flag = (long)img.Width * (long)img.Height < 1048576 || !IsPow2(img.Width) || !IsPow2(img.Height);
		if (!flag)
		{
			ColorSpace colorSpace = img.ColorSpace;
			bool flag2 = ((colorSpace == ColorSpace.Gray || colorSpace == ColorSpace.sRGB) ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			return null;
		}
		if (clusterFit && !dxt1 && img.HasAlpha)
		{
			return null;
		}
		if (!Verified())
		{
			return null;
		}
		return EncodeAny(img, dxt1, clusterFit, mipmaps, 256);
	}

	private static byte[] EncodeAny(MagickImage img, bool dxt1, bool clusterFit, int mipmaps, int stripRows)
	{
		if (img.ColorSpace == ColorSpace.sRGB)
		{
			return Encode(img, dxt1, clusterFit, mipmaps, stripRows);
		}
		using MagickImage magickImage = (MagickImage)img.Clone();
		magickImage.ColorSpace = ColorSpace.sRGB;
		return Encode(magickImage, dxt1, clusterFit, mipmaps, stripRows);
	}

	private static bool Verified()
	{
		if (_ok != 0)
		{
			return _ok > 0;
		}
		lock (_checkGate)
		{
			if (_ok == 0)
			{
				bool flag;
				try
				{
					flag = SelfCheck();
				}
				catch
				{
					flag = false;
				}
				_ok = (flag ? 1 : (-1));
			}
			return _ok > 0;
		}
	}

	internal static bool SelfCheck()
	{
		return SelfCheckFailure() == null;
	}

	internal static string? SelfCheckFailure()
	{
		byte[] array = new byte[131072];
		uint num = 2654435769u;
		for (int i = 0; i < array.Length; i++)
		{
			num ^= num << 13;
			num ^= num >> 17;
			num ^= num << 5;
			int num2 = i / 4 % 256;
			int num3 = i / 4 / 256;
			array[i] = (byte)((uint)((num2 * 3 + num3 * 5 + (i & 3) * 60) & 0xFF) ^ (num & 0x1F));
		}
		(bool, bool, bool)[] array2 = new (bool, bool, bool)[5]
		{
			(false, false, false),
			(true, false, false),
			(true, true, false),
			(false, false, true),
			(true, false, true)
		};
		for (int j = 0; j < array2.Length; j++)
		{
			var (flag, flag2, flag3) = array2[j];
			using MagickImage magickImage = new MagickImage();
			magickImage.ReadPixels(array, new PixelReadSettings(256u, 128u, StorageType.Char, PixelMapping.BGRA));
			if (flag3)
			{
				magickImage.ColorSpace = ColorSpace.Gray;
			}
			if (flag)
			{
				magickImage.Alpha(AlphaOption.Off);
			}
			int mipmaps = 7;
			byte[] array3 = Whole(magickImage, flag, flag2, mipmaps);
			byte[] array4 = EncodeAny(magickImage, flag, flag2, mipmaps, 16);
			if (SameBlocks(array3, array4))
			{
				continue;
			}
			int value = -1;
			for (int k = 0; k < Math.Min(array3.Length, array4.Length); k++)
			{
				if (array3[k] != array4[k])
				{
					value = k;
					break;
				}
			}
			return $"dxt1={flag} cluster={flag2} gray={flag3}: {array3.Length}/{array4.Length} б, отличие с {value}";
		}
		return null;
	}

	internal static byte[] Whole(MagickImage src, bool dxt1, bool clusterFit, int mipmaps)
	{
		using MagickImage magickImage = (MagickImage)src.Clone();
		magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", dxt1 ? "dxt1" : "dxt5");
		magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", mipmaps.ToString(CultureInfo.InvariantCulture));
		if (clusterFit)
		{
			magickImage.Settings.SetDefine(MagickFormat.Dds, "cluster-fit", "true");
		}
		magickImage.Format = MagickFormat.Dds;
		return magickImage.ToByteArray();
	}

	internal static bool SameBlocks(byte[] a, byte[] b)
	{
		return a.AsSpan().SequenceEqual(b);
	}

	internal static byte[] Encode(MagickImage img, bool dxt1, bool clusterFit, int mipmaps, int stripRows)
	{
		int w = (int)img.Width;
		int h = (int)img.Height;
		bool d1 = dxt1 || !img.HasAlpha;
		int num = 0;
		int num2 = w;
		int num3 = h;
		while ((num2 != 1 || num3 != 1) && num < mipmaps)
		{
			num2 = Math.Max(1, num2 / 2);
			num3 = Math.Max(1, num3 / 2);
			num++;
		}
		int num4 = 1 + num;
		MagickImage[] lv = new MagickImage[num4];
		try
		{
			lv[0] = img;
			Parallel.For(1, num4, new ParallelOptions
			{
				MaxDegreeOfParallelism = Math.Min(Workers, 4)
			}, (int l) =>
			{
				MagickImage magickImage;
				lock (img)
				{
					magickImage = (MagickImage)img.Clone();
				}
				magickImage.FilterType = FilterType.Triangle;
				magickImage.Resize(new MagickGeometry((uint)Math.Max(1, w >> l), (uint)Math.Max(1, h >> l))
				{
					IgnoreAspectRatio = true
				});
				lv[l] = magickImage;
			});
			List<(int l, int y, int rows)> jobs = new List<(int, int, int)>();
			for (int num5 = 0; num5 < num4; num5++)
			{
				int height = (int)lv[num5].Height;
				if (height >= 2 * stripRows && height % 4 == 0)
				{
					for (int num6 = 0; num6 < height; num6 += stripRows)
					{
						jobs.Add((num5, num6, Math.Min(stripRows, height - num6)));
					}
				}
				else
				{
					jobs.Add((num5, 0, height));
				}
			}
			byte[][] parts = new byte[jobs.Count][];
			Parallel.For(0, jobs.Count, new ParallelOptions
			{
				MaxDegreeOfParallelism = Workers
			}, (int i) =>
			{
				(int l, int y, int rows) tuple = jobs[i];
				int item = tuple.l;
				int item2 = tuple.y;
				int item3 = tuple.rows;
				MagickImage magickImage = lv[item];
				int width = (int)magickImage.Width;
				MagickImage magickImage2;
				lock (magickImage)
				{
					if (item3 == (int)magickImage.Height)
					{
						magickImage2 = (MagickImage)magickImage.Clone();
					}
					else
					{
						magickImage2 = (MagickImage)magickImage.Clone(new MagickGeometry(0, item2, (uint)width, (uint)item3));
						magickImage2.ResetPage();
					}
				}
				using (magickImage2)
				{
					magickImage2.Settings.SetDefine(MagickFormat.Dds, "compression", d1 ? "dxt1" : "dxt5");
					magickImage2.Settings.SetDefine(MagickFormat.Dds, "mipmaps", "0");
					magickImage2.Settings.SetDefine(MagickFormat.Dds, "cluster-fit", (clusterFit && item == 0) ? "true" : "false");
					magickImage2.Format = MagickFormat.Dds;
					byte[] array = magickImage2.ToByteArray();
					int num8 = (width + 3) / 4 * ((item3 + 3) / 4) * (d1 ? 8 : 16);
					if (array.Length < 128 + num8)
					{
						throw new InvalidDataException($"DDS полосы {width}x{item3}: {array.Length} байт");
					}
					parts[i] = array.AsSpan(128, num8).ToArray();
				}
			});
			return Assemble(parts, w, h, num4, d1);
		}
		finally
		{
			for (int num7 = 1; num7 < lv.Length; num7++)
			{
				lv[num7]?.Dispose();
			}
		}
	}

	private static byte[] Assemble(byte[][] parts, int w, int h, int levels, bool d1)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.ASCII, leaveOpen: true))
		{
			binaryWriter.Write(542327876u);
			binaryWriter.Write(124u);
			binaryWriter.Write(659463u);
			binaryWriter.Write((uint)h);
			binaryWriter.Write((uint)w);
			binaryWriter.Write((uint)((w + 3) / 4 * ((h + 3) / 4) * (d1 ? 8 : 16)));
			binaryWriter.Write(0u);
			binaryWriter.Write((uint)levels);
			binaryWriter.Write(1195461961u);
			binaryWriter.Write(1195461957u);
			binaryWriter.Write(4932425u);
			for (int i = 0; i < 8; i++)
			{
				binaryWriter.Write(0u);
			}
			binaryWriter.Write(32u);
			binaryWriter.Write(4u);
			binaryWriter.Write(d1 ? 827611204u : 894720068u);
			for (int j = 0; j < 5; j++)
			{
				binaryWriter.Write(0u);
			}
			binaryWriter.Write(4198408u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			foreach (byte[] buffer in parts)
			{
				binaryWriter.Write(buffer);
			}
		}
		return memoryStream.ToArray();
	}
}
