using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapLogoService
{
	public const string LogoName = "mgLogoMC";

	public const string LogoBigName = "mgLogoBigMC";

	private const string ContainerExport = "HEALTH_ARMOUR_ABILITY_SMALL";

	private const string ContainerExportBig = "HEALTH_ARMOUR_ABILITY_BIG";

	private const double RadRight = 185.0;

	private const double RadBottom = 122.0;

	private const double CornerGap = 2.0;

	private const double BigRight = 153.25;

	private const double BigBottom = 129.5;

	public const int MaxTimelineFrames = 300;

	public static (double X, double Y) DefaultPlacement(double w, double h)
	{
		return (X: 183.0 - w, Y: 120.0 - h);
	}

	public static (double X, double Y) DefaultPlacementBig(double w, double h)
	{
		return (X: 151.25 - w, Y: 127.5 - h);
	}

	public static byte[]? AddLogo(byte[] gfxBytes, MinimapLogoSpec logo, out string? error)
	{
		return AddLogo(gfxBytes, logo, big: false, out error);
	}

	public static byte[]? AddLogo(byte[] gfxBytes, MinimapLogoSpec logo, bool big, out string? error)
	{
		error = null;
		string text = (big ? "HEALTH_ARMOUR_ABILITY_BIG" : "HEALTH_ARMOUR_ABILITY_SMALL");
		string logoName = (big ? "mgLogoBigMC" : "mgLogoMC");
		if (gfxBytes == null || gfxBytes.Length < 32)
		{
			error = Loc.T("error.gfxEmpty");
			return null;
		}
		if (gfxBytes[0] != 71 || gfxBytes[1] != 70 || gfxBytes[2] != 88)
		{
			error = Loc.T("error.gfxExpectedUncompressed");
			return null;
		}
		List<(int, int, byte[])> list = logo.Frames.Where(((int Width, int Height, byte[] Rgba) f) => f.Width > 0 && f.Height > 0 && f.Rgba != null && f.Rgba.Length == f.Width * f.Height * 4).ToList();
		if (list.Count == 0)
		{
			error = Loc.T("error.imagePixelsInvalid");
			return null;
		}
		try
		{
			byte[] d = gfxBytes;
			List<MgSwf.Tag> list2 = MgSwf.WalkTop(d, out var tagStart);
			if (list2.Count == 0)
			{
				error = Loc.T("error.tagStreamEmpty");
				return null;
			}
			int containerId = FindExport(d, list2, text);
			if (containerId < 0)
			{
				error = Loc.T("error.gfxExportMissing", ("name", text));
				return gfxBytes;
			}
			MgSwf.Tag container = list2.FirstOrDefault((MgSwf.Tag t) => t.Code == 39 && t.BodyEnd - t.BodyStart >= 4 && t.SpriteId(d) == containerId);
			if (container.End == 0)
			{
				error = Loc.T("error.gfxSpriteMissing", ("name", text));
				return gfxBytes;
			}
			int num = 0;
			foreach (MgSwf.Tag item3 in list2)
			{
				bool flag = item3.Code == 39 || MgSwf.IsDefineWithId(item3.Code);
				if (!flag)
				{
					tagStart = item3.Code;
					bool flag2 = ((tagStart == 1001 || tagStart == 1005 || (uint)(tagStart - 1008) <= 1u) ? true : false);
					flag = flag2;
				}
				if (flag && item3.BodyEnd - item3.BodyStart >= 2)
				{
					int num2 = MgSwf.U16(d, item3.BodyStart);
					if (num2 < 65535 && num2 > num)
					{
						num = num2;
					}
				}
			}
			(int, int, byte[]) tuple = list[0];
			double num3 = Math.Clamp(logo.W, 2.0, 400.0);
			double num4 = num3 * (double)tuple.Item2 / (double)tuple.Item1;
			double num5;
			double num6;
			if (big)
			{
				(num5, num6) = DefaultPlacementBig(num3, num4);
			}
			else
			{
				(num5, num6) = DefaultPlacement(num3, num4);
			}
			double x = logo.X ?? num5;
			double y = logo.Y ?? num6;
			int item = Math.Max(20, (int)Math.Round(num3 * 20.0));
			int item2 = Math.Max(20, (int)Math.Round(num4 * 20.0));
			MemoryStream memoryStream = new MemoryStream();
			int[] array = new int[list.Count];
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			int num7 = num + 1;
			for (int num8 = 0; num8 < list.Count; num8++)
			{
				(int, int, byte[]) tuple4 = list[num8];
				string key = tuple4.Item1 + "x" + tuple4.Item2 + ":" + Convert.ToHexString(SHA1.HashData(tuple4.Item3));
				if (dictionary.TryGetValue(key, out var value))
				{
					array[num8] = value;
					continue;
				}
				int num9 = num7++;
				int num10 = num7++;
				byte[] array2 = MinimapHitBitmapService.BuildDefineBitsLossless2(num9, tuple4.Item1, tuple4.Item2, tuple4.Item3);
				byte[] array3 = MinimapHitBitmapService.BuildBitmapRectShape(num10, num9, (X0: 0, Y0: 0, X1: item, Y1: item2), tuple4.Item1, tuple4.Item2);
				memoryStream.Write(array2, 0, array2.Length);
				memoryStream.Write(array3, 0, array3.Length);
				dictionary[key] = num10;
				array[num8] = num10;
			}
			int num11 = num7++;
			if (num7 >= 65535)
			{
				error = Loc.T("error.minimapNoFreeIds");
				return gfxBytes;
			}
			int[] holds = Holds(list.Count, logo.DelaysSec, FrameRate(d));
			byte[] array4 = BuildLogoSprite(num11, array, holds);
			memoryStream.Write(array4, 0, array4.Length);
			byte[] array5 = RebuildContainer(d, container, num11, x, y, num3, num4, logo.RotDeg, logo.AlphaPct, logoName);
			using MemoryStream memoryStream2 = new MemoryStream(d.Length + (int)memoryStream.Length + 64);
			memoryStream2.Write(d, 0, container.Start);
			memoryStream.Position = 0L;
			memoryStream.CopyTo(memoryStream2);
			memoryStream2.Write(array5, 0, array5.Length);
			memoryStream2.Write(d, container.End, d.Length - container.End);
			byte[] array6 = memoryStream2.ToArray();
			BitConverter.GetBytes((uint)array6.Length).CopyTo(array6, 4);
			return array6;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}

	public static bool HasLogo(byte[] gfxBytes)
	{
		try
		{
			int tagStart;
			foreach (MgSwf.Tag item in MgSwf.WalkTop(gfxBytes, out tagStart))
			{
				if (item.Code != 39 || item.BodyEnd - item.BodyStart < 4)
				{
					continue;
				}
				foreach (MgSwf.Tag item2 in MgSwf.Walk(gfxBytes, item.BodyStart + 4, item.BodyEnd))
				{
					bool flag = item2.Code == 26;
					if (flag)
					{
						string text = MgSwf.ParsePlaceObject2(gfxBytes, item2)?.Name;
						bool flag2 = ((text == "mgLogoMC" || text == "mgLogoBigMC") ? true : false);
						flag = flag2;
					}
					if (flag)
					{
						return true;
					}
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static int FindExport(byte[] d, List<MgSwf.Tag> top, string name)
	{
		foreach (MgSwf.Tag item in top)
		{
			if (item.Code != 56)
			{
				continue;
			}
			int bodyStart = item.BodyStart;
			int num = MgSwf.U16(d, bodyStart);
			bodyStart += 2;
			for (int i = 0; i < num; i++)
			{
				if (bodyStart >= item.BodyEnd)
				{
					break;
				}
				int result = MgSwf.U16(d, bodyStart);
				bodyStart += 2;
				int num2 = bodyStart;
				for (; bodyStart < item.BodyEnd && d[bodyStart] != 0; bodyStart++)
				{
				}
				string text = Encoding.ASCII.GetString(d, num2, bodyStart - num2);
				bodyStart++;
				if (text.Equals(name, StringComparison.OrdinalIgnoreCase))
				{
					return result;
				}
			}
		}
		return -1;
	}

	internal static double FrameRate(byte[] d)
	{
		try
		{
			int num = d[8] >> 3;
			int num2 = 8 + (5 + num * 4 + 7) / 8;
			double num3 = (double)(int)d[num2 + 1] + (double)(int)d[num2] / 256.0;
			return (num3 > 1.0 && num3 < 240.0) ? num3 : 30.0;
		}
		catch
		{
			return 30.0;
		}
	}

	internal static int[] Holds(int frameCount, IReadOnlyList<double> delaysSec, double fps)
	{
		int[] array = new int[frameCount];
		int num = 0;
		for (int i = 0; i < frameCount; i++)
		{
			double num2 = ((i < delaysSec.Count) ? delaysSec[i] : 0.1);
			if (!(num2 > 0.005))
			{
				num2 = 0.1;
			}
			int num3 = Math.Max(1, (int)Math.Round(num2 * fps));
			if (frameCount == 1)
			{
				num3 = 1;
			}
			if (num + num3 > 300)
			{
				num3 = Math.Max(0, 300 - num);
			}
			array[i] = num3;
			num += num3;
		}
		if (num == 0)
		{
			array[0] = 1;
		}
		return array;
	}

	internal static byte[] BuildLogoSprite(int spriteId, int[] shapeOfFrame, int[] holds)
	{
		using MemoryStream memoryStream = new MemoryStream();
		int num = Math.Max(1, holds.Sum());
		memoryStream.Write(BitConverter.GetBytes((ushort)spriteId));
		memoryStream.Write(BitConverter.GetBytes((ushort)num));
		int num2 = -1;
		for (int i = 0; i < shapeOfFrame.Length; i++)
		{
			for (int j = 0; j < holds[i]; j++)
			{
				if (shapeOfFrame[i] != num2)
				{
					using MemoryStream memoryStream2 = new MemoryStream();
					if (num2 < 0)
					{
						memoryStream2.WriteByte(6);
						memoryStream2.Write(BitConverter.GetBytes((ushort)1));
						memoryStream2.Write(BitConverter.GetBytes((ushort)shapeOfFrame[i]));
						memoryStream2.WriteByte(0);
					}
					else
					{
						memoryStream2.WriteByte(3);
						memoryStream2.Write(BitConverter.GetBytes((ushort)1));
						memoryStream2.Write(BitConverter.GetBytes((ushort)shapeOfFrame[i]));
					}
					byte[] array = memoryStream2.ToArray();
					memoryStream.Write(MgSwf.TagHeader(26, array.Length));
					memoryStream.Write(array, 0, array.Length);
					num2 = shapeOfFrame[i];
				}
				memoryStream.Write("@\0"u8);
			}
		}
		if (num2 < 0)
		{
			using MemoryStream memoryStream3 = new MemoryStream();
			memoryStream3.WriteByte(6);
			memoryStream3.Write(BitConverter.GetBytes((ushort)1));
			memoryStream3.Write(BitConverter.GetBytes((ushort)shapeOfFrame[0]));
			memoryStream3.WriteByte(0);
			byte[] array2 = memoryStream3.ToArray();
			memoryStream.Write(MgSwf.TagHeader(26, array2.Length));
			memoryStream.Write(array2, 0, array2.Length);
			memoryStream.Write("@\0"u8);
		}
		memoryStream.Write(new byte[2] { 0, 0 });
		byte[] array3 = memoryStream.ToArray();
		using MemoryStream memoryStream4 = new MemoryStream();
		memoryStream4.Write(MgSwf.TagHeader(39, array3.Length));
		memoryStream4.Write(array3, 0, array3.Length);
		return memoryStream4.ToArray();
	}

	private static byte[] RebuildContainer(byte[] d, MgSwf.Tag container, int logoSpriteId, double x, double y, double w, double h, double rotDeg, int alphaPct, string logoName)
	{
		List<MgSwf.Tag> list = MgSwf.Walk(d, container.BodyStart + 4, container.BodyEnd);
		int num = 0;
		foreach (MgSwf.Tag item in list)
		{
			int code = item.Code;
			bool flag = ((code == 4 || code == 26 || code == 70) ? true : false);
			if (flag && item.BodyEnd - item.BodyStart >= 3)
			{
				int val = item.Code switch
				{
					4 => (int)MgSwf.U16(d, item.BodyStart + 2), 
					70 => MgSwf.U16(d, item.BodyStart + 2), 
					_ => MgSwf.U16(d, item.BodyStart + 1), 
				};
				if (item.Code != 26 || !(MgSwf.ParsePlaceObject2(d, item)?.Name == logoName))
				{
					num = Math.Max(num, val);
				}
			}
		}
		int depth = Math.Min(65535, num + 1);
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(d, container.BodyStart, 4);
		bool flag2 = false;
		foreach (MgSwf.Tag item2 in list)
		{
			if (item2.Code != 26 || !(MgSwf.ParsePlaceObject2(d, item2)?.Name == logoName))
			{
				if (!flag2 && (item2.Code == 1 || item2.Code == 0))
				{
					byte[] array = BuildPlacement(depth, logoSpriteId, x, y, w, h, rotDeg, alphaPct, logoName);
					memoryStream.Write(array, 0, array.Length);
					flag2 = true;
				}
				memoryStream.Write(d, item2.Start, item2.End - item2.Start);
			}
		}
		if (!flag2)
		{
			byte[] array2 = BuildPlacement(depth, logoSpriteId, x, y, w, h, rotDeg, alphaPct, logoName);
			memoryStream.Write(array2, 0, array2.Length);
			memoryStream.Write(new byte[4] { 64, 0, 0, 0 });
		}
		byte[] array3 = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(39, array3.Length));
		memoryStream2.Write(array3, 0, array3.Length);
		return memoryStream2.ToArray();
	}

	private static byte[] BuildPlacement(int depth, int charId, double x, double y, double w, double h, double rotDeg, int alphaPct, string logoName)
	{
		bool flag = alphaPct > 0 && alphaPct < 100;
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		bitWriter.WriteByte((byte)(0x20 | (flag ? 8 : 0) | 4 | 2));
		bitWriter.WriteUInt16((ushort)depth);
		bitWriter.WriteUInt16((ushort)charId);
		double num = Math.IEEERemainder(rotDeg, 360.0);
		bool flag2 = Math.Abs(num) > 0.01;
		double num2 = num * Math.PI / 180.0;
		double num3 = Math.Cos(num2);
		double num4 = Math.Sin(num2);
		double num5 = (flag2 ? (x + w / 2.0 - (num3 * w / 2.0 - num4 * h / 2.0)) : x);
		double num6 = (flag2 ? (y + h / 2.0 - (num4 * w / 2.0 + num3 * h / 2.0)) : y);
		int num7 = (int)Math.Round(num5 * 20.0);
		int num8 = (int)Math.Round(num6 * 20.0);
		if (flag2)
		{
			int num9 = Fx(num3);
			int num10 = Fx(num4);
			int num11 = Fx(0.0 - num4);
			int num12 = MgSwf.SignedBits(num9);
			int num13 = Math.Max(MgSwf.SignedBits(num10), MgSwf.SignedBits(num11));
			bitWriter.WriteBits(1, 1);
			bitWriter.WriteBits(num12, 5);
			bitWriter.WriteBits(num9, num12);
			bitWriter.WriteBits(num9, num12);
			bitWriter.WriteBits(1, 1);
			bitWriter.WriteBits(num13, 5);
			bitWriter.WriteBits(num10, num13);
			bitWriter.WriteBits(num11, num13);
		}
		else
		{
			bitWriter.WriteBits(0, 1);
			bitWriter.WriteBits(0, 1);
		}
		int num14 = Math.Max(MgSwf.SignedBits(num7), MgSwf.SignedBits(num8));
		bitWriter.WriteBits(num14, 5);
		bitWriter.WriteBits(num7, num14);
		bitWriter.WriteBits(num8, num14);
		bitWriter.Align();
		if (flag)
		{
			int num15 = (int)Math.Round((double)(256 * alphaPct) / 100.0);
			int num16 = Math.Max(MgSwf.SignedBits(256), MgSwf.SignedBits(num15));
			bitWriter.WriteBits(0, 1);
			bitWriter.WriteBits(1, 1);
			bitWriter.WriteBits(num16, 4);
			bitWriter.WriteBits(256, num16);
			bitWriter.WriteBits(256, num16);
			bitWriter.WriteBits(256, num16);
			bitWriter.WriteBits(num15, num16);
			bitWriter.Align();
		}
		byte[] bytes = Encoding.ASCII.GetBytes(logoName);
		byte[] array = bitWriter.ToArray();
		byte[] array2 = new byte[array.Length + bytes.Length + 1];
		array.CopyTo(array2, 0);
		bytes.CopyTo(array2, array.Length);
		using (MemoryStream memoryStream = new MemoryStream())
		{
			memoryStream.Write(MgSwf.TagHeader(26, array2.Length));
			memoryStream.Write(array2, 0, array2.Length);
			return memoryStream.ToArray();
		}
		static int Fx(double v)
		{
			return (int)Math.Round(v * 65536.0, MidpointRounding.AwayFromZero);
		}
	}
}
