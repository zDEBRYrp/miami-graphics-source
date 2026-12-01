using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapBarShadowService
{
	private sealed record ShadowPlan(MgSwf.Tag Container, MgSwf.Tag Placement, int ShapeId, int WrapperId, bool Drop = false, int StripAlphaOffset = -1, MgSwf.SolidFill? Strip = null, int StripShapeId = -1, int GlassDepth = -1, int ShadowDepth = -1);

	public const string ShadowName = "mgShadowMC";

	private const string BigLayerExport = "HEALTH_ARMOUR_ABILITY_BIG";

	public static byte[]? WrapShadow(byte[] gfxBytes, out string? error, out int wrapped)
	{
		return WrapShadow(gfxBytes, out error, out wrapped, small: true, big: true, dropBigShadow: false);
	}

	public static byte[]? WrapShadow(byte[] gfxBytes, out string? error, out int wrapped, bool small, bool big, bool dropBigShadow, bool dropSmallShadow = false)
	{
		error = null;
		wrapped = 0;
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
		if (!small && !big)
		{
			return gfxBytes;
		}
		List<MgSwf.Tag> list = MgSwf.WalkTop(gfxBytes, out var _);
		if (list.Count == 0)
		{
			error = Loc.T("error.tagStreamEmpty");
			return null;
		}
		Dictionary<int, (int, int, int, int)> dictionary = MgSwf.IndexShapeBounds(gfxBytes, list);
		int num = MgSwf.ExportId(gfxBytes, list, "HEALTH_ARMOUR_ABILITY_BIG") ?? (-1);
		int num2 = 0;
		Dictionary<int, MgSwf.Tag> dictionary2 = new Dictionary<int, MgSwf.Tag>();
		foreach (MgSwf.Tag item in list)
		{
			if (item.Code == 39 || MgSwf.IsDefineWithId(item.Code))
			{
				int num3 = MgSwf.U16(gfxBytes, item.BodyStart);
				if (num3 < 65535 && num3 > num2)
				{
					num2 = num3;
				}
				bool flag;
				switch (item.Code)
				{
				case 2:
				case 22:
				case 32:
				case 83:
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					dictionary2[num3] = item;
				}
			}
		}
		Dictionary<int, int> refs = new Dictionary<int, int>();
		Count(list);
		foreach (MgSwf.Tag item2 in list)
		{
			if (item2.Code == 39 && item2.BodyEnd - item2.BodyStart >= 4)
			{
				Count(MgSwf.Walk(gfxBytes, item2.BodyStart + 4, item2.BodyEnd));
			}
		}
		int num4 = num2 + 1;
		List<ShadowPlan> list2 = new List<ShadowPlan>();
		foreach (MgSwf.Tag item3 in list)
		{
			if (item3.Code != 39)
			{
				continue;
			}
			bool flag2 = item3.SpriteId(gfxBytes) == num;
			if (flag2 ? (!big) : (!small))
			{
				continue;
			}
			List<MgSwf.Tag> list3 = MgSwf.Walk(gfxBytes, item3.BodyStart + 4, item3.BodyEnd);
			bool flag3 = false;
			double? barTy = null;
			HashSet<int> hashSet = new HashSet<int>();
			List<(MgSwf.Tag, MgSwf.Po2Info, int, (int, int, int, int))> list4 = new List<(MgSwf.Tag, MgSwf.Po2Info, int, (int, int, int, int))>();
			foreach (MgSwf.Tag item4 in list3)
			{
				int? num5 = MgSwf.DisplayDepth(gfxBytes, item4);
				if (num5.HasValue)
				{
					int valueOrDefault = num5.GetValueOrDefault();
					hashSet.Add(valueOrDefault);
				}
				if (item4.Code != 26)
				{
					continue;
				}
				MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(gfxBytes, item4);
				if (po2Info.HasValue)
				{
					MgSwf.Po2Info value = po2Info.Value;
					if (value.Name == "bar_bg")
					{
						barTy = value.Matrix.Ty;
					}
					if (value.Name == "mgShadowMC")
					{
						flag3 = true;
					}
					if (value.Name == null && value.CharId > 0 && (value.Flags & 0xC0) == 0 && dictionary.TryGetValue(value.CharId, out var value2))
					{
						list4.Add((item4, value, value.CharId, MgSwf.TransformRect(value2, value.Matrix)));
					}
				}
			}
			if ((!barTy.HasValue | flag3) || list4.Count == 0)
			{
				continue;
			}
			(MgSwf.Tag, MgSwf.Po2Info, int, (int, int, int, int))? tuple = list4.Where(((MgSwf.Tag Sub, MgSwf.Po2Info Po, int ShapeId, (int X0, int Y0, int X1, int Y1) R) x) => IsStrip(x.R)).OrderByDescending(((MgSwf.Tag Sub, MgSwf.Po2Info Po, int ShapeId, (int X0, int Y0, int X1, int Y1) R) x) => (long)(x.R.X1 - x.R.X0) * (long)(x.R.Y1 - x.R.Y0)).Cast<(MgSwf.Tag, MgSwf.Po2Info, int, (int, int, int, int))?>()
				.FirstOrDefault();
			if (tuple.HasValue)
			{
				list2.Add((flag2 ? dropBigShadow : dropSmallShadow) ? new ShadowPlan(item3, tuple.Value.Item1, tuple.Value.Item3, -1, Drop: true) : new ShadowPlan(item3, tuple.Value.Item1, tuple.Value.Item3, num4++));
			}
			else
			{
				if (!flag2)
				{
					continue;
				}
				foreach (var c in list4.OrderBy(((MgSwf.Tag Sub, MgSwf.Po2Info Po, int ShapeId, (int X0, int Y0, int X1, int Y1) R) x) => x.Po.Depth))
				{
					if (!dictionary2.TryGetValue(c.Item3, out var value3) || value3.Code != 32 || refs.GetValueOrDefault(c.Item3) != 1)
					{
						continue;
					}
					List<MgSwf.SolidFill> list5 = MgSwf.ShapeSolidFills(gfxBytes, value3);
					if (list5 == null)
					{
						continue;
					}
					MgSwf.SolidFill? solidFill = (from f in list5
						where f.A > 0 && f.R <= 60 && f.G <= 60 && f.B <= 60 && IsStrip(MgSwf.TransformRect(f.Rect, c.Item2.Matrix))
						orderby (long)(f.Rect.X1 - f.Rect.X0) * (long)(f.Rect.Y1 - f.Rect.Y0) descending
						select f).Cast<MgSwf.SolidFill?>().FirstOrDefault();
					if (!solidFill.HasValue)
					{
						continue;
					}
					if (dropBigShadow)
					{
						list2.Add(new ShadowPlan(item3, c.Item1, c.Item3, -1, Drop: false, solidFill.Value.AlphaOffset));
						break;
					}
					int depth = c.Item2.Depth;
					int glassDepth;
					int shadowDepth;
					if (depth > 1 && !hashSet.Contains(depth - 1))
					{
						glassDepth = depth - 1;
						shadowDepth = depth;
					}
					else
					{
						if (hashSet.Contains(depth + 1))
						{
							continue;
						}
						glassDepth = -1;
						shadowDepth = depth + 1;
					}
					int wrapperId = num4++;
					int stripShapeId = num4++;
					list2.Add(new ShadowPlan(item3, c.Item1, c.Item3, wrapperId, Drop: false, solidFill.Value.AlphaOffset, solidFill.Value, stripShapeId, glassDepth, shadowDepth));
					break;
				}
			}
			bool IsStrip((int X0, int Y0, int X1, int Y1) r)
			{
				double num7 = r.X1 - r.X0;
				double num8 = r.Y1 - r.Y0;
				double num9 = (double)(r.Y0 + r.Y1) / 2.0;
				if (num8 > 0.0 && num8 <= 400.0 && num7 >= 1000.0 && num7 >= 4.0 * num8)
				{
					return Math.Abs(num9 - barTy.Value) <= 400.0;
				}
				return false;
			}
		}
		if (list2.Count == 0)
		{
			return gfxBytes;
		}
		byte[] array = (byte[])gfxBytes.Clone();
		foreach (ShadowPlan item5 in list2)
		{
			if (item5.StripAlphaOffset >= 0)
			{
				array[item5.StripAlphaOffset] = 0;
			}
		}
		using (MemoryStream memoryStream = new MemoryStream())
		{
			int num6 = 0;
			foreach (ShadowPlan item6 in list2.OrderBy((ShadowPlan p) => p.Container.Start))
			{
				memoryStream.Write(array, num6, item6.Container.Start - num6);
				MgSwf.SolidFill? strip = item6.Strip;
				if (strip.HasValue)
				{
					MgSwf.SolidFill valueOrDefault2 = strip.GetValueOrDefault();
					(int, int, int, int) rect = valueOrDefault2.Rect;
					byte[] array2 = BuildSolidRectShape3(item6.StripShapeId, rect, valueOrDefault2.R, valueOrDefault2.G, valueOrDefault2.B, valueOrDefault2.A);
					memoryStream.Write(array2, 0, array2.Length);
				}
				if (item6.WrapperId > 0)
				{
					byte[] array3 = BuildWrapperSprite(item6.WrapperId, (!item6.Strip.HasValue) ? item6.ShapeId : item6.StripShapeId);
					memoryStream.Write(array3, 0, array3.Length);
				}
				byte[] array4 = RebuildContainerBody(array, item6);
				byte[] array5 = MgSwf.TagHeader(39, array4.Length);
				memoryStream.Write(array5, 0, array5.Length);
				memoryStream.Write(array4, 0, array4.Length);
				num6 = item6.Container.End;
			}
			memoryStream.Write(array, num6, array.Length - num6);
			byte[] array6 = memoryStream.ToArray();
			BitConverter.GetBytes((uint)array6.Length).CopyTo(array6, 4);
			wrapped = list2.Count;
			return array6;
		}
		void Count(IEnumerable<MgSwf.Tag> tags)
		{
			foreach (MgSwf.Tag tag in tags)
			{
				if (tag.Code == 26)
				{
					MgSwf.Po2Info? po2Info2 = MgSwf.ParsePlaceObject2(gfxBytes, tag);
					if (po2Info2.HasValue)
					{
						MgSwf.Po2Info valueOrDefault3 = po2Info2.GetValueOrDefault();
						if (valueOrDefault3.CharId > 0)
						{
							refs[valueOrDefault3.CharId] = refs.GetValueOrDefault(valueOrDefault3.CharId) + 1;
						}
					}
				}
			}
		}
	}

	private static byte[] BuildWrapperSprite(int spriteId, int shapeId)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.WriteByte(6);
		memoryStream.Write(BitConverter.GetBytes((ushort)1));
		memoryStream.Write(BitConverter.GetBytes((ushort)shapeId));
		memoryStream.WriteByte(0);
		byte[] array = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(BitConverter.GetBytes((ushort)spriteId));
		memoryStream2.Write(BitConverter.GetBytes((ushort)0));
		memoryStream2.Write(MgSwf.TagHeader(26, array.Length));
		memoryStream2.Write(array, 0, array.Length);
		byte[] array2 = memoryStream2.ToArray();
		using MemoryStream memoryStream3 = new MemoryStream();
		memoryStream3.Write(MgSwf.TagHeader(39, array2.Length));
		memoryStream3.Write(array2, 0, array2.Length);
		return memoryStream3.ToArray();
	}

	internal static byte[] BuildSolidRectShape3(int shapeId, (int X0, int Y0, int X1, int Y1) rect, byte r, byte g, byte b, byte a)
	{
		int item = rect.X0;
		int item2 = rect.Y0;
		int num = Math.Max(rect.X1, rect.X0 + 1);
		int num2 = Math.Max(rect.Y1, rect.Y0 + 1);
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		int num3 = new int[4] { item, num, item2, num2 }.Select(MgSwf.SignedBits).Max();
		bitWriter.WriteBits(num3, 5);
		bitWriter.WriteBits(item, num3);
		bitWriter.WriteBits(num, num3);
		bitWriter.WriteBits(item2, num3);
		bitWriter.WriteBits(num2, num3);
		bitWriter.Align();
		bitWriter.WriteByte(1);
		bitWriter.WriteByte(0);
		bitWriter.WriteByte(r);
		bitWriter.WriteByte(g);
		bitWriter.WriteByte(b);
		bitWriter.WriteByte(a);
		bitWriter.WriteByte(0);
		bitWriter.WriteBits(1, 4);
		bitWriter.WriteBits(0, 4);
		bitWriter.WriteBits(0, 1);
		bitWriter.WriteBits(5, 5);
		int num4 = Math.Max(MgSwf.SignedBits(item), MgSwf.SignedBits(item2));
		bitWriter.WriteBits(num4, 5);
		bitWriter.WriteBits(item, num4);
		bitWriter.WriteBits(item2, num4);
		bitWriter.WriteBits(1, 1);
		MinimapHitBitmapService.WriteStraightEdge(bitWriter, num - item, 0);
		MinimapHitBitmapService.WriteStraightEdge(bitWriter, 0, num2 - item2);
		MinimapHitBitmapService.WriteStraightEdge(bitWriter, item - num, 0);
		MinimapHitBitmapService.WriteStraightEdge(bitWriter, 0, item2 - num2);
		bitWriter.WriteBits(0, 6);
		bitWriter.Align();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes((ushort)shapeId));
		byte[] array = bitWriter.ToArray();
		memoryStream.Write(array, 0, array.Length);
		byte[] array2 = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(32, array2.Length));
		memoryStream2.Write(array2, 0, array2.Length);
		return memoryStream2.ToArray();
	}

	private static byte[] RebuildContainerBody(byte[] d, ShadowPlan plan)
	{
		MgSwf.Tag container = plan.Container;
		MgSwf.Tag placement = plan.Placement;
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(d, container.BodyStart, 4);
		List<MgSwf.Tag> list = MgSwf.Walk(d, container.BodyStart + 4, container.BodyEnd);
		byte[] bytes = Encoding.ASCII.GetBytes("mgShadowMC");
		foreach (MgSwf.Tag item in list)
		{
			if (item.Start != placement.Start)
			{
				memoryStream.Write(d, item.Start, item.End - item.Start);
				continue;
			}
			int num = d[item.BodyStart];
			if (plan.StripAlphaOffset < 0)
			{
				if (!plan.Drop)
				{
					using MemoryStream memoryStream2 = new MemoryStream();
					memoryStream2.WriteByte((byte)(num | 0x20));
					memoryStream2.Write(d, item.BodyStart + 1, 2);
					memoryStream2.Write(BitConverter.GetBytes((ushort)plan.WrapperId));
					int num2 = item.BodyStart + 5;
					memoryStream2.Write(d, num2, item.BodyEnd - num2);
					memoryStream2.Write(bytes, 0, bytes.Length);
					memoryStream2.WriteByte(0);
					byte[] array = memoryStream2.ToArray();
					memoryStream.Write(MgSwf.TagHeader(26, array.Length));
					memoryStream.Write(array, 0, array.Length);
				}
				continue;
			}
			byte[] array2 = new byte[item.BodyEnd - item.BodyStart];
			Array.Copy(d, item.BodyStart, array2, 0, array2.Length);
			if (plan.GlassDepth > 0)
			{
				BitConverter.GetBytes((ushort)plan.GlassDepth).CopyTo(array2, 1);
			}
			memoryStream.Write(MgSwf.TagHeader(26, array2.Length));
			memoryStream.Write(array2, 0, array2.Length);
			if (plan.WrapperId <= 0 || plan.ShadowDepth <= 0)
			{
				continue;
			}
			var (num3, num4) = MgSwf.Po2MatrixSpan(d, item);
			using MemoryStream memoryStream3 = new MemoryStream();
			memoryStream3.WriteByte((byte)(0x22 | ((num4 > num3) ? 4 : 0)));
			memoryStream3.Write(BitConverter.GetBytes((ushort)plan.ShadowDepth));
			memoryStream3.Write(BitConverter.GetBytes((ushort)plan.WrapperId));
			if (num4 > num3)
			{
				memoryStream3.Write(d, num3, num4 - num3);
			}
			memoryStream3.Write(bytes, 0, bytes.Length);
			memoryStream3.WriteByte(0);
			byte[] array3 = memoryStream3.ToArray();
			memoryStream.Write(MgSwf.TagHeader(26, array3.Length));
			memoryStream.Write(array3, 0, array3.Length);
		}
		return memoryStream.ToArray();
	}
}
