using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapHitBitmapService
{
	private readonly record struct HitUnit(MgSwf.Tag Tag, FieldHit? Field, (int X0, int Y0, int X1, int Y1) Rect);

	private sealed record FieldHit(MgSwf.Tag Container, HashSet<int> PlaceStarts, HashSet<int> CharIds, bool Big);

	private const double RadX = 6.0;

	private const double RadY = 8.0;

	private const double RadW = 179.0;

	private const double RadH = 114.0;

	private const double RadCx = 95.5;

	private const double RadCy = 65.0;

	private const string BigLayerExport = "HEALTH_ARMOUR_ABILITY_BIG";

	public static byte[]? ReplaceHitArt(byte[] gfxBytes, IReadOnlyCollection<int> hitSpriteIds, int newBitmapId, int newShapeId, int width, int height, byte[] rgba, out string? error, double scalePct = 100.0, double? centerX = null, double? centerY = null, MinimapHitFrames? anim = null)
	{
		error = null;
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
		if (hitSpriteIds == null || hitSpriteIds.Count == 0)
		{
			error = Loc.T("error.healthHitMcNotFound");
			return null;
		}
		if (width <= 0 || height <= 0 || rgba == null || rgba.Length != width * height * 4)
		{
			error = Loc.T("error.imagePixelsInvalid");
			return null;
		}
		if (width > 1024 || height > 1024)
		{
			error = Loc.T("error.imageTooBig1024");
			return null;
		}
		List<MgSwf.Tag> list = MgSwf.WalkTop(gfxBytes, out var _);
		if (list.Count == 0)
		{
			error = Loc.T("error.tagStreamEmpty");
			return null;
		}
		Dictionary<int, (int, int, int, int)> shapeBounds = MgSwf.IndexShapeBounds(gfxBytes, list);
		Dictionary<int, MgSwf.Tag> sprites = MgSwf.IndexSprites(gfxBytes, list);
		List<MgSwf.Tag> list2 = (from t in list
			where t.Code == 39 && t.BodyEnd - t.BodyStart >= 4 && hitSpriteIds.Contains(MgSwf.U16(gfxBytes, t.BodyStart))
			orderby t.Start
			select t).ToList();
		HashSet<int> targetStarts = list2.Select((MgSwf.Tag t) => t.Start).ToHashSet();
		List<FieldHit> list3 = (from f in FindFieldHits(gfxBytes, list, hitSpriteIds)
			where !targetStarts.Contains(f.Container.Start)
			select f).ToList();
		if (list2.Count == 0 && list3.Count == 0)
		{
			error = Loc.T("error.hitDefineSpriteNotFound");
			return null;
		}
		double num = Math.Clamp(scalePct, 10.0, 400.0) / 100.0;
		double num2 = 179.0 * num;
		double num3 = 114.0 * num;
		double num4 = Math.Min(num2 / (double)width, num3 / (double)height);
		double num5 = (double)width * num4;
		double num6 = (double)height * num4;
		double num7 = centerX ?? 95.5;
		double num8 = centerY ?? 65.0;
		double num9 = num7 - num5 / 2.0;
		double num10 = num8 - num6 / 2.0;
		double num11 = Math.Max(num9, 6.0);
		double num12 = Math.Max(num10, 8.0);
		double num13 = Math.Min(num9 + num5, 185.0);
		double num14 = Math.Min(num10 + num6, 122.0);
		if (num13 - num11 < 0.5 || num14 - num12 < 0.5)
		{
			error = Loc.T("error.hitImageOffMap");
			return null;
		}
		int num15 = Clamp((int)Math.Round((num11 - num9) / num5 * (double)width), 0, width - 1);
		int num16 = Clamp((int)Math.Round((num13 - num9) / num5 * (double)width), num15 + 1, width);
		int num17 = Clamp((int)Math.Round((num12 - num10) / num6 * (double)height), 0, height - 1);
		int num18 = Clamp((int)Math.Round((num14 - num10) / num6 * (double)height), num17 + 1, height);
		int num19 = num16 - num15;
		int num20 = num18 - num17;
		byte[] array;
		if (num19 == width && num20 == height)
		{
			array = rgba;
		}
		else
		{
			array = new byte[num19 * num20 * 4];
			for (int num21 = 0; num21 < num20; num21++)
			{
				Array.Copy(rgba, ((num17 + num21) * width + num15) * 4, array, num21 * num19 * 4, num19 * 4);
			}
		}
		Dictionary<int, (double, double)> dictionary = IndexHitPlacementScales(gfxBytes, list, hitSpriteIds);
		List<HitUnit> list4 = new List<HitUnit>();
		Dictionary<int, (int, int, int, int)?> memo = new Dictionary<int, (int, int, int, int)?>();
		foreach (MgSwf.Tag item in list2)
		{
			(int, int, int, int) tuple = MgSwf.SpriteContentRect(gfxBytes, item, shapeBounds, sprites, memo, 0) ?? (0, 0, 1280, 1280);
			double num23;
			double num24;
			if (!dictionary.TryGetValue(item.SpriteId(gfxBytes), out var value))
			{
				double num22 = 1.8;
				num23 = num22;
				num24 = 2.8;
			}
			else
			{
				(num24, num23) = value;
			}
			double num25 = (double)(tuple.Item1 + tuple.Item3) / 2.0;
			double num26 = (double)(tuple.Item2 + tuple.Item4) / 2.0;
			double num27 = 20.0 / num24;
			double num28 = 20.0 / num23;
			list4.Add(new HitUnit(item, null, (X0: (int)Math.Round(num25 + (num11 - 95.5) * num27), Y0: (int)Math.Round(num26 + (num12 - 65.0) * num28), X1: (int)Math.Round(num25 + (num13 - 95.5) * num27), Y1: (int)Math.Round(num26 + (num14 - 65.0) * num28))));
		}
		foreach (FieldHit item2 in list3)
		{
			list4.Add(new HitUnit(item2.Container, item2, FieldRect(num11, num12, num13, num14, item2.Big)));
		}
		object obj;
		if ((object)anim != null)
		{
			IReadOnlyList<(int, int, byte[])> frames = anim.Frames;
			if (frames != null && frames.Count > 1 && anim.Frames.All(((int Width, int Height, byte[] Rgba) f) => f.Width == width && f.Height == height && f.Rgba?.Length == width * height * 4))
			{
				obj = anim;
				goto IL_0662;
			}
		}
		obj = null;
		goto IL_0662;
		IL_0662:
		MinimapHitFrames minimapHitFrames = (MinimapHitFrames)obj;
		if ((object)minimapHitFrames != null)
		{
			return SpliceAnimated(gfxBytes, list4, newBitmapId, width, height, num15, num17, num19, num20, minimapHitFrames, out error);
		}
		width = num19;
		height = num20;
		byte[] prefix = BuildDefineBitsLossless2(newBitmapId, width, height, array);
		int nextId = newShapeId;
		List<(int, int, byte[])> list5 = new List<(int, int, byte[])>();
		foreach (HitUnit item3 in list4)
		{
			using MemoryStream memoryStream = new MemoryStream();
			int num29 = nextId++;
			byte[] array2 = BuildBitmapRectShape(num29, newBitmapId, item3.Rect, width, height);
			memoryStream.Write(array2, 0, array2.Length);
			WriteHolder(memoryStream, gfxBytes, item3, num29, ref nextId);
			list5.Add((item3.Tag.Start, item3.Tag.End, memoryStream.ToArray()));
		}
		if (nextId >= 65535)
		{
			error = Loc.T("error.minimapNoFreeIds");
			return null;
		}
		return Assemble(gfxBytes, prefix, list5);
	}

	private static List<FieldHit> FindFieldHits(byte[] d, List<MgSwf.Tag> top, IReadOnlyCollection<int>? onlyIds)
	{
		Dictionary<int, MgSwf.Tag> dictionary = MgSwf.IndexSprites(d, top);
		HashSet<int> hashSet = new HashSet<int>();
		foreach (MgSwf.Tag item in top)
		{
			bool flag = MgSwf.IsDefineWithId(item.Code);
			if (!flag)
			{
				int code = item.Code;
				bool flag2 = ((code == 11 || code == 33) ? true : false);
				flag = flag2;
			}
			if (flag && item.BodyEnd - item.BodyStart >= 2)
			{
				hashSet.Add(MgSwf.U16(d, item.BodyStart));
			}
		}
		int num = MgSwf.ExportId(d, top, "HEALTH_ARMOUR_ABILITY_BIG") ?? (-1);
		List<FieldHit> list = new List<FieldHit>();
		foreach (MgSwf.Tag item2 in top)
		{
			if (item2.Code != 39 || item2.BodyEnd - item2.BodyStart < 4)
			{
				continue;
			}
			FieldHit fieldHit = null;
			foreach (MgSwf.Tag item3 in MgSwf.Walk(d, item2.BodyStart + 4, item2.BodyEnd))
			{
				if (item3.Code != 26)
				{
					continue;
				}
				MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item3);
				if (!po2Info.HasValue)
				{
					continue;
				}
				MgSwf.Po2Info valueOrDefault = po2Info.GetValueOrDefault();
				if (!(valueOrDefault.Name != "healthHitMC") && valueOrDefault.CharId > 0 && !dictionary.ContainsKey(valueOrDefault.CharId) && hashSet.Contains(valueOrDefault.CharId) && (valueOrDefault.Flags & 0xC0) == 0 && (onlyIds == null || onlyIds.Contains(valueOrDefault.CharId)))
				{
					if ((object)fieldHit == null)
					{
						fieldHit = new FieldHit(item2, new HashSet<int>(), new HashSet<int>(), MgSwf.U16(d, item2.BodyStart) == num);
					}
					fieldHit.PlaceStarts.Add(item3.Start);
					fieldHit.CharIds.Add(valueOrDefault.CharId);
				}
			}
			if ((object)fieldHit != null)
			{
				list.Add(fieldHit);
			}
		}
		return list;
	}

	public static IReadOnlyList<int> FieldHitIds(byte[] gfxBytes)
	{
		if (gfxBytes == null || gfxBytes.Length < 32)
		{
			return Array.Empty<int>();
		}
		bool num = gfxBytes[0] == 71 && gfxBytes[1] == 70 && gfxBytes[2] == 88;
		bool flag = gfxBytes[0] == 70 && gfxBytes[1] == 87 && gfxBytes[2] == 83;
		if (!num && !flag)
		{
			return Array.Empty<int>();
		}
		try
		{
			List<MgSwf.Tag> top = MgSwf.WalkTop(gfxBytes, out var _);
			return (from i in FindFieldHits(gfxBytes, top, null).SelectMany((FieldHit f) => f.CharIds).Distinct()
				orderby i
				select i).ToList();
		}
		catch
		{
			return Array.Empty<int>();
		}
	}

	public static (int Width, int Height, byte[] Rgba) StockFlashImage()
	{
		byte[] array = new byte[81624];
		double num = 89.5;
		double num2 = 57.0;
		double num3 = 0.7 * Math.Sqrt(num * num + num2 * num2);
		for (int i = 0; i < 114; i++)
		{
			for (int j = 0; j < 179; j++)
			{
				double num4 = (double)j + 0.5 - num;
				double num5 = (double)i + 0.5 - num2;
				double num6 = Math.Max(0.0, 1.0 - Math.Sqrt(num4 * num4 + num5 * num5) / num3) * 0.85;
				int num7 = (i * 179 + j) * 4;
				array[num7] = byte.MaxValue;
				array[num7 + 1] = 40;
				array[num7 + 2] = 40;
				array[num7 + 3] = (byte)Math.Round(num6 * 255.0);
			}
		}
		return (Width: 179, Height: 114, Rgba: array);
	}

	private static (int, int, int, int) FieldRect(double x0, double y0, double x1, double y1, bool big)
	{
		if (big)
		{
			(double X, double Y, double W, double H) bigAnchor = MinimapBorderService.BigAnchor;
			double item = bigAnchor.X;
			double item2 = bigAnchor.Y;
			double item3 = bigAnchor.W;
			double item4 = bigAnchor.H;
			double num = item3 / 179.0;
			double num2 = item4 / 114.0;
			x0 = item + (x0 - 6.0) * num;
			x1 = item + (x1 - 6.0) * num;
			y0 = item2 + (y0 - 8.0) * num2;
			y1 = item2 + (y1 - 8.0) * num2;
		}
		return ((int)Math.Round(x0 * 20.0), (int)Math.Round(y0 * 20.0), (int)Math.Round(x1 * 20.0), (int)Math.Round(y1 * 20.0));
	}

	private static void WriteHolder(MemoryStream e, byte[] d, HitUnit u, int contentId, ref int nextId)
	{
		if ((object)u.Field == null)
		{
			byte[] array = BuildHitSprite(u.Tag.SpriteId(d), contentId);
			e.Write(array, 0, array.Length);
			return;
		}
		int num = nextId++;
		byte[] array2 = BuildHitSprite(num, contentId);
		e.Write(array2, 0, array2.Length);
		byte[] array3 = RebuildFieldContainer(d, u.Field, num);
		e.Write(array3, 0, array3.Length);
	}

	private static byte[] RebuildFieldContainer(byte[] d, FieldHit f, int holderId)
	{
		MgSwf.Tag container = f.Container;
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(d, container.BodyStart, 4);
		int num = container.BodyStart + 4;
		foreach (MgSwf.Tag item in MgSwf.Walk(d, container.BodyStart + 4, container.BodyEnd))
		{
			num = item.End;
			if (!f.PlaceStarts.Contains(item.Start))
			{
				memoryStream.Write(d, item.Start, item.End - item.Start);
				continue;
			}
			MgSwf.Po2Info value = MgSwf.ParsePlaceObject2(d, item).Value;
			byte[] bytes = Encoding.ASCII.GetBytes(value.Name);
			using MemoryStream memoryStream2 = new MemoryStream();
			memoryStream2.WriteByte((byte)(0x26 | (value.Flags & 1)));
			memoryStream2.Write(BitConverter.GetBytes((ushort)value.Depth));
			memoryStream2.Write(BitConverter.GetBytes((ushort)holderId));
			memoryStream2.WriteByte(0);
			memoryStream2.Write(bytes, 0, bytes.Length);
			memoryStream2.WriteByte(0);
			byte[] array = memoryStream2.ToArray();
			memoryStream.Write(MgSwf.TagHeader(26, array.Length));
			memoryStream.Write(array, 0, array.Length);
		}
		if (num < container.BodyEnd)
		{
			memoryStream.Write(d, num, container.BodyEnd - num);
		}
		byte[] array2 = memoryStream.ToArray();
		using MemoryStream memoryStream3 = new MemoryStream();
		memoryStream3.Write(MgSwf.TagHeader(39, array2.Length));
		memoryStream3.Write(array2, 0, array2.Length);
		return memoryStream3.ToArray();
	}

	private static byte[] Assemble(byte[] d, byte[] prefix, List<(int Start, int End, byte[] Bytes)> edits)
	{
		edits.Sort(((int Start, int End, byte[] Bytes) a, (int Start, int End, byte[] Bytes) b) => a.Start.CompareTo(b.Start));
		using MemoryStream memoryStream = new MemoryStream();
		int num = 0;
		for (int num2 = 0; num2 < edits.Count; num2++)
		{
			memoryStream.Write(d, num, edits[num2].Start - num);
			if (num2 == 0)
			{
				memoryStream.Write(prefix, 0, prefix.Length);
			}
			memoryStream.Write(edits[num2].Bytes, 0, edits[num2].Bytes.Length);
			num = edits[num2].End;
		}
		memoryStream.Write(d, num, d.Length - num);
		byte[] array = memoryStream.ToArray();
		BitConverter.GetBytes((uint)array.Length).CopyTo(array, 4);
		return array;
	}

	private static byte[]? SpliceAnimated(byte[] gfxBytes, List<HitUnit> units, int firstId, int width, int height, int px0, int py0, int cw, int ch, MinimapHitFrames anim, out string? error)
	{
		error = null;
		int count = anim.Frames.Count;
		List<int> list = new List<int>();
		int[] array = new int[count];
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		for (int i = 0; i < count; i++)
		{
			string key = Convert.ToHexString(SHA1.HashData(anim.Frames[i].Rgba));
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = list.Count;
				list.Add(i);
				dictionary[key] = value;
			}
			array[i] = value;
		}
		int nextId = firstId;
		MemoryStream memoryStream = new MemoryStream();
		int[] array2 = new int[list.Count];
		for (int j = 0; j < list.Count; j++)
		{
			byte[] item = anim.Frames[list[j]].Rgba;
			byte[] array3;
			if (cw == width && ch == height)
			{
				array3 = item;
			}
			else
			{
				array3 = new byte[cw * ch * 4];
				for (int k = 0; k < ch; k++)
				{
					Array.Copy(item, ((py0 + k) * width + px0) * 4, array3, k * cw * 4, cw * 4);
				}
			}
			array2[j] = nextId++;
			byte[] array4 = BuildDefineBitsLossless2(array2[j], cw, ch, array3);
			memoryStream.Write(array4, 0, array4.Length);
		}
		int[] holds = MinimapLogoService.Holds(count, anim.DelaysSec, MinimapLogoService.FrameRate(gfxBytes));
		List<(int, int, byte[])> list2 = new List<(int, int, byte[])>();
		foreach (HitUnit unit in units)
		{
			using MemoryStream memoryStream2 = new MemoryStream();
			int[] shapeOfUnique = new int[list.Count];
			for (int l = 0; l < list.Count; l++)
			{
				shapeOfUnique[l] = nextId++;
				byte[] array5 = BuildBitmapRectShape(shapeOfUnique[l], array2[l], unit.Rect, cw, ch);
				memoryStream2.Write(array5, 0, array5.Length);
			}
			int num = nextId++;
			byte[] array6 = MinimapLogoService.BuildLogoSprite(num, array.Select((int u) => shapeOfUnique[u]).ToArray(), holds);
			memoryStream2.Write(array6, 0, array6.Length);
			WriteHolder(memoryStream2, gfxBytes, unit, num, ref nextId);
			list2.Add((unit.Tag.Start, unit.Tag.End, memoryStream2.ToArray()));
		}
		if (nextId >= 65535)
		{
			error = Loc.T("error.minimapNoFreeIds");
			return null;
		}
		return Assemble(gfxBytes, memoryStream.ToArray(), list2);
	}

	private static int Clamp(int v, int lo, int hi)
	{
		if (v >= lo)
		{
			if (v <= hi)
			{
				return v;
			}
			return hi;
		}
		return lo;
	}

	private static Dictionary<int, (double Kx, double Ky)> IndexHitPlacementScales(byte[] d, List<MgSwf.Tag> top, IReadOnlyCollection<int> hitSpriteIds)
	{
		Dictionary<int, (double, double)> map = new Dictionary<int, (double, double)>();
		Scan(top);
		foreach (MgSwf.Tag item in top)
		{
			if (item.Code == 39 && item.BodyEnd - item.BodyStart >= 4)
			{
				Scan(MgSwf.Walk(d, item.BodyStart + 4, item.BodyEnd));
			}
		}
		return map;
		void Scan(IEnumerable<MgSwf.Tag> tags)
		{
			foreach (MgSwf.Tag tag in tags)
			{
				if (tag.Code == 26)
				{
					MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, tag);
					if (po2Info.HasValue)
					{
						MgSwf.Po2Info value = po2Info.Value;
						if (!(value.Name != "healthHitMC") && value.CharId > 0 && hitSpriteIds.Contains(value.CharId) && !(Math.Abs(value.Matrix.R0) > 0.01) && !(Math.Abs(value.Matrix.R1) > 0.01))
						{
							double num = Math.Abs(value.Matrix.A);
							double num2 = Math.Abs(value.Matrix.D);
							if (num > 0.01 && num2 > 0.01 && !map.ContainsKey(value.CharId))
							{
								map[value.CharId] = (num, num2);
							}
						}
					}
				}
			}
		}
	}

	internal static byte[] BuildDefineBitsLossless2(int id, int w, int h, byte[] rgba)
	{
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < w * h; i++)
		{
			byte b = rgba[i * 4];
			byte b2 = rgba[i * 4 + 1];
			byte b3 = rgba[i * 4 + 2];
			byte b4 = (array[i * 4] = rgba[i * 4 + 3]);
			array[i * 4 + 1] = (byte)(b * b4 / 255);
			array[i * 4 + 2] = (byte)(b2 * b4 / 255);
			array[i * 4 + 3] = (byte)(b3 * b4 / 255);
		}
		using MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			zLibStream.Write(array, 0, array.Length);
		}
		byte[] array2 = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(BitConverter.GetBytes((ushort)id));
		memoryStream2.WriteByte(5);
		memoryStream2.Write(BitConverter.GetBytes((ushort)w));
		memoryStream2.Write(BitConverter.GetBytes((ushort)h));
		memoryStream2.Write(array2, 0, array2.Length);
		byte[] array3 = memoryStream2.ToArray();
		using MemoryStream memoryStream3 = new MemoryStream();
		memoryStream3.Write(MgSwf.TagHeader(36, array3.Length));
		memoryStream3.Write(array3, 0, array3.Length);
		return memoryStream3.ToArray();
	}

	internal static byte[] BuildBitmapRectShape(int shapeId, int bitmapId, (int X0, int Y0, int X1, int Y1) rect, int w, int h)
	{
		var (num, num2, num3, num4) = rect;
		if (num3 <= num)
		{
			num3 = num + 20;
		}
		if (num4 <= num2)
		{
			num4 = num2 + 20;
		}
		int num5 = num3 - num;
		int num6 = num4 - num2;
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		int num7 = new int[4] { num, num3, num2, num4 }.Select(MgSwf.SignedBits).Max();
		bitWriter.WriteBits(num7, 5);
		bitWriter.WriteBits(num, num7);
		bitWriter.WriteBits(num3, num7);
		bitWriter.WriteBits(num2, num7);
		bitWriter.WriteBits(num4, num7);
		bitWriter.Align();
		bitWriter.WriteByte(1);
		bitWriter.WriteByte(65);
		bitWriter.WriteUInt16((ushort)bitmapId);
		int num8 = (int)Math.Round((double)num5 * 65536.0 / (double)w, MidpointRounding.AwayFromZero);
		int num9 = (int)Math.Round((double)num6 * 65536.0 / (double)h, MidpointRounding.AwayFromZero);
		bitWriter.WriteBits(1, 1);
		int num10 = Math.Max(MgSwf.SignedBits(num8), MgSwf.SignedBits(num9));
		bitWriter.WriteBits(num10, 5);
		bitWriter.WriteBits(num8, num10);
		bitWriter.WriteBits(num9, num10);
		bitWriter.WriteBits(0, 1);
		int num11 = Math.Max(MgSwf.SignedBits(num), MgSwf.SignedBits(num2));
		bitWriter.WriteBits(num11, 5);
		bitWriter.WriteBits(num, num11);
		bitWriter.WriteBits(num2, num11);
		bitWriter.Align();
		bitWriter.WriteByte(0);
		bitWriter.WriteBits(1, 4);
		bitWriter.WriteBits(0, 4);
		bitWriter.WriteBits(0, 1);
		bitWriter.WriteBits(5, 5);
		int num12 = Math.Max(MgSwf.SignedBits(num), MgSwf.SignedBits(num2));
		bitWriter.WriteBits(num12, 5);
		bitWriter.WriteBits(num, num12);
		bitWriter.WriteBits(num2, num12);
		bitWriter.WriteBits(1, 1);
		WriteStraightEdge(bitWriter, num5, 0);
		WriteStraightEdge(bitWriter, 0, num6);
		WriteStraightEdge(bitWriter, -num5, 0);
		WriteStraightEdge(bitWriter, 0, -num6);
		bitWriter.WriteBits(0, 6);
		bitWriter.Align();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes((ushort)shapeId));
		byte[] array = bitWriter.ToArray();
		memoryStream.Write(array, 0, array.Length);
		byte[] array2 = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(2, array2.Length));
		memoryStream2.Write(array2, 0, array2.Length);
		return memoryStream2.ToArray();
	}

	internal static void WriteStraightEdge(MgSwf.BitWriter bw, int dx, int dy)
	{
		bw.WriteBits(1, 1);
		bw.WriteBits(1, 1);
		int num = Math.Max(MgSwf.SignedBits(dx), Math.Max(MgSwf.SignedBits(dy), 2));
		bw.WriteBits(num - 2, 4);
		bool flag = dx != 0 && dy != 0;
		bw.WriteBits(flag ? 1 : 0, 1);
		if (flag)
		{
			bw.WriteBits(dx, num);
			bw.WriteBits(dy, num);
		}
		else
		{
			bw.WriteBits((dx == 0) ? 1 : 0, 1);
			bw.WriteBits((dx == 0) ? dy : dx, num);
		}
	}

	internal static byte[] BuildHitSprite(int spriteId, int shapeId)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.WriteByte(6);
		memoryStream.Write(BitConverter.GetBytes((ushort)1));
		memoryStream.Write(BitConverter.GetBytes((ushort)shapeId));
		memoryStream.WriteByte(0);
		byte[] array = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(BitConverter.GetBytes((ushort)spriteId));
		memoryStream2.Write(BitConverter.GetBytes((ushort)1));
		memoryStream2.Write(MgSwf.TagHeader(26, array.Length));
		memoryStream2.Write(array, 0, array.Length);
		memoryStream2.Write("@\0"u8);
		memoryStream2.Write(new byte[2] { 0, 0 });
		byte[] array2 = memoryStream2.ToArray();
		using MemoryStream memoryStream3 = new MemoryStream();
		memoryStream3.Write(MgSwf.TagHeader(39, array2.Length));
		memoryStream3.Write(array2, 0, array2.Length);
		return memoryStream3.ToArray();
	}
}
