using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapBarKitService
{
	private static readonly string[] Troughs = new string[2] { "healthTrough", "armourTrough" };

	private static readonly ConditionalWeakTable<MinimapBarKit, string?[]> Tints = new ConditionalWeakTable<MinimapBarKit, string[]>();

	public static MinimapBarKit Tint(MinimapBarKit kit, string? hp, string? ar, string? hpTr, string? arTr, string? bg)
	{
		Dictionary<string, (double H, double S, double L)> want = new Dictionary<string, (double, double, double)>(StringComparer.Ordinal);
		Add("healthBar", hp);
		Add("armourBar", ar);
		Add("healthTrough", hpTr);
		Add("armourTrough", arTr);
		Add("bar_bg", bg);
		if (want.Count == 0)
		{
			return kit;
		}
		List<MinimapBarKitPart> list = new List<MinimapBarKitPart>(kit.Parts.Count);
		foreach (MinimapBarKitPart part in kit.Parts)
		{
			string key = (part.Bg ? "bar_bg" : (part.Name ?? ""));
			if (!want.TryGetValue(key, out (double, double, double) value))
			{
				list.Add(part);
				continue;
			}
			Dictionary<byte[], byte[]> dictionary = new Dictionary<byte[], byte[]>(ReferenceEqualityComparer.Instance);
			foreach (MinimapBarKitFrame frame in part.Frames)
			{
				if (!dictionary.ContainsKey(frame.Rgba))
				{
					dictionary[frame.Rgba] = BakeCx(frame.Rgba, part.Cx);
				}
			}
			double mean = ((kit.Lum != null && kit.Lum.TryGetValue(key, out var value2)) ? value2 : MeanLightness(dictionary.Values));
			Dictionary<byte[], byte[]> done = new Dictionary<byte[], byte[]>(ReferenceEqualityComparer.Instance);
			foreach (KeyValuePair<byte[], byte[]> item in dictionary)
			{
				done[item.Key] = Recolor(item.Value, value, mean);
			}
			list.Add(part with
			{
				Cx = null,
				Frames = part.Frames.Select((MinimapBarKitFrame f) => f with
				{
					Rgba = done[f.Rgba]
				}).ToList()
			});
		}
		MinimapBarKit minimapBarKit = kit with
		{
			Parts = list
		};
		Tints.AddOrUpdate(minimapBarKit, new string[5] { hp, ar, hpTr, arTr, bg });
		return minimapBarKit;
		void Add(string key2, string? hex)
		{
			(byte, byte, byte)? tuple = ParseHex(hex);
			if (tuple.HasValue)
			{
				(byte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
				want[key2] = RgbToHsl(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
			}
		}
	}

	internal static string?[]? TintOf(MinimapBarKit kit)
	{
		if (!Tints.TryGetValue(kit, out string[] value))
		{
			return null;
		}
		return value;
	}

	private static (byte R, byte G, byte B)? ParseHex(string? hex)
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return null;
		}
		string text = hex.Trim().TrimStart('#');
		if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, null, out var result))
		{
			return null;
		}
		return ((byte)(result >> 16), (byte)(result >> 8), (byte)result);
	}

	internal static byte[] BakeCx(byte[] rgba, int[]? cx)
	{
		byte[] array = (byte[])rgba.Clone();
		if (cx == null || cx.Length < 8)
		{
			return array;
		}
		for (int i = 0; i < array.Length; i += 4)
		{
			for (int j = 0; j < 4; j++)
			{
				array[i + j] = (byte)Math.Clamp((int)Math.Round((double)(int)rgba[i + j] * ((double)cx[j] / 256.0) + (double)cx[4 + j]), 0, 255);
			}
		}
		return array;
	}

	internal static double MeanLightness(IEnumerable<byte[]> frames)
	{
		double num = 0.0;
		double num2 = 0.0;
		foreach (byte[] frame in frames)
		{
			for (int i = 0; i < frame.Length; i += 4)
			{
				double num3 = (double)(int)frame[i + 3] / 255.0;
				if (!(num3 <= 0.0))
				{
					int num4 = Math.Max(frame[i], Math.Max(frame[i + 1], frame[i + 2]));
					int num5 = Math.Min(frame[i], Math.Min(frame[i + 1], frame[i + 2]));
					num += (double)(num4 + num5) / 510.0 * num3;
					num2 += num3;
				}
			}
		}
		if (!(num2 > 0.0))
		{
			return 0.5;
		}
		return num / num2;
	}

	internal static byte[] Recolor(byte[] rgba, (double H, double S, double L) t, double mean)
	{
		byte[] array = (byte[])rgba.Clone();
		double num = t.L - mean;
		for (int i = 0; i < array.Length; i += 4)
		{
			if (array[i + 3] != 0)
			{
				byte b = Math.Max(array[i], Math.Max(array[i + 1], array[i + 2]));
				int num2 = Math.Min(array[i], Math.Min(array[i + 1], array[i + 2]));
				double l = Math.Clamp((double)(b + num2) / 510.0 + num, 0.0, 1.0);
				var (b2, b3, b4) = HslToRgb(t.H, t.S, l);
				array[i] = b2;
				array[i + 1] = b3;
				array[i + 2] = b4;
			}
		}
		return array;
	}

	internal static (double H, double S, double L) RgbToHsl(byte r8, byte g8, byte b8)
	{
		double num = (double)(int)r8 / 255.0;
		double num2 = (double)(int)g8 / 255.0;
		double num3 = (double)(int)b8 / 255.0;
		double num4 = Math.Max(num, Math.Max(num2, num3));
		double num5 = Math.Min(num, Math.Min(num2, num3));
		double num6 = (num4 + num5) / 2.0;
		double num7 = num4 - num5;
		if (num7 < 1E-09)
		{
			return (H: 0.0, S: 0.0, L: num6);
		}
		double item = ((num6 > 0.5) ? (num7 / (2.0 - num4 - num5)) : (num7 / (num4 + num5)));
		return (H: ((num4 == num) ? ((num2 - num3) / num7 + (double)((num2 < num3) ? 6 : 0)) : ((num4 == num2) ? ((num3 - num) / num7 + 2.0) : ((num - num2) / num7 + 4.0))) / 6.0, S: item, L: num6);
	}

	internal static (byte R, byte G, byte B) HslToRgb(double h, double s, double l)
	{
		if (s < 1E-09)
		{
			return (R: B(l), G: B(l), B: B(l));
		}
		double num = ((l < 0.5) ? (l * (1.0 + s)) : (l + s - l * s));
		double p = 2.0 * l - num;
		return (R: B(Hue(p, num, h + 1.0 / 3.0)), G: B(Hue(p, num, h)), B: B(Hue(p, num, h - 1.0 / 3.0)));
		static byte B(double v)
		{
			return (byte)Math.Clamp((int)Math.Round(v * 255.0), 0, 255);
		}
		static double Hue(double num2, double q, double t)
		{
			if (t < 0.0)
			{
				t++;
			}
			if (t > 1.0)
			{
				t--;
			}
			if (t < 1.0 / 6.0)
			{
				return num2 + (q - num2) * 6.0 * t;
			}
			if (t < 0.5)
			{
				return q;
			}
			if (t < 2.0 / 3.0)
			{
				return num2 + (q - num2) * (2.0 / 3.0 - t) * 6.0;
			}
			return num2;
		}
	}

	public static byte[]? Apply(byte[] gfxBytes, MinimapBarKit? kit, bool noBg, bool bigSeparate, MinimapBarKit? bigKit, out string? error)
	{
		return Apply(gfxBytes, kit, noBg, bigSeparate, bigKit, noBg, out error);
	}

	public static byte[]? Apply(byte[] gfxBytes, MinimapBarKit? kit, bool noBg, bool bigSeparate, MinimapBarKit? bigKit, bool bigNoBg, out string? error)
	{
		if (!bigSeparate || (string.Equals(kit?.Id, bigKit?.Id, StringComparison.Ordinal) && noBg == bigNoBg))
		{
			return Apply(gfxBytes, kit, noBg, out error);
		}
		return ApplySplit(gfxBytes, kit, bigKit, noBg, bigNoBg, out error);
	}

	public static byte[]? Apply(byte[] gfxBytes, MinimapBarKit? kit, bool noBg, out string? error)
	{
		error = null;
		if ((object)kit == null && !noBg)
		{
			return gfxBytes;
		}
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
		try
		{
			byte[] d = gfxBytes;
			List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var tagStart);
			Dictionary<int, MgSwf.Tag> dictionary = MgSwf.IndexSprites(d, list);
			int num = FindExport(d, list, "HEALTH_ARMOUR_ABILITY_SMALL");
			int num2 = FindExport(d, list, "HEALTH_ARMOUR_ABILITY_BIG");
			if (num < 0 || !dictionary.TryGetValue(num, out var value))
			{
				error = Loc.T("error.gfxExportMissing", ("name", "HEALTH_ARMOUR_ABILITY_SMALL"));
				return gfxBytes;
			}
			dictionary.TryGetValue(num2, out var _);
			MgSwf.Po2Info? po2Info = FindPlacement(d, value, "healthArmourMC");
			if (!po2Info.HasValue)
			{
				error = Loc.T("error.gfxExportMissing", ("name", "healthArmourMC"));
				return gfxBytes;
			}
			int charId = po2Info.Value.CharId;
			int num3 = FindPlacement(d, value, "bar_bg")?.CharId ?? (-1);
			int num4 = 0;
			foreach (MgSwf.Tag item in list)
			{
				bool flag = item.Code == 39 || MgSwf.IsDefineWithId(item.Code);
				if (!flag)
				{
					tagStart = item.Code;
					bool flag2 = ((tagStart == 1001 || tagStart == 1005 || (uint)(tagStart - 1008) <= 1u) ? true : false);
					flag = flag2;
				}
				if (flag && item.BodyEnd - item.BodyStart >= 2)
				{
					int num5 = MgSwf.U16(d, item.BodyStart);
					if (num5 < 65535 && num5 > num4)
					{
						num4 = num5;
					}
				}
			}
			int nextId = num4 + 1;
			MemoryStream memoryStream = new MemoryStream();
			byte[] array = null;
			byte[] array2 = null;
			if ((object)kit != null)
			{
				List<byte[]> list2 = new List<byte[]>();
				foreach (MinimapBarKitPart item2 in from p in kit.Parts
					where !p.Bg
					orderby p.Depth
					select p)
				{
					bool empty = noBg && item2.Name != null && Enumerable.Contains(Troughs, item2.Name);
					int charId2 = BuildPartSprite(memoryStream, item2, empty, ref nextId);
					list2.Add(Po2(item2.Depth, charId2, item2.M, item2.Cx, item2.Name, item2.Clip));
				}
				array = SpriteTag(charId, 1, list2, null);
				MinimapBarKitPart minimapBarKitPart = kit.Parts.FirstOrDefault((MinimapBarKitPart p) => p.Bg);
				if (num3 >= 0)
				{
					array2 = (((object)minimapBarKitPart != null && !noBg) ? PartSpriteTag(memoryStream, minimapBarKitPart, num3, ref nextId) : EmptySpriteTag(num3));
				}
			}
			else
			{
				if (!dictionary.TryGetValue(charId, out var value3))
				{
					error = Loc.T("error.gfxSpriteNotFound", ("name", "healthArmourMC"));
					return gfxBytes;
				}
				int emptyId = nextId++;
				byte[] array3 = EmptySpriteTag(emptyId);
				memoryStream.Write(array3, 0, array3.Length);
				array = RewriteSpriteBody(d, value3, (MgSwf.Tag st) =>
				{
					if (st.Code != 26)
					{
						return (byte[]?)null;
					}
					MgSwf.Po2Info? po2Info2 = MgSwf.ParsePlaceObject2(d, st);
					return (!po2Info2.HasValue || po2Info2.Value.Name == null || !Enumerable.Contains(Troughs, po2Info2.Value.Name) || (po2Info2.Value.Flags & 2) == 0) ? null : Po2WithChar(d, st, emptyId);
				});
				if (num3 >= 0)
				{
					array2 = EmptySpriteTag(num3);
				}
			}
			if (nextId >= 65535)
			{
				error = Loc.T("error.minimapNoFreeIds");
				return gfxBytes;
			}
			int num6 = int.MaxValue;
			foreach (MgSwf.Tag item3 in list)
			{
				if (item3.Code >= 0 && item3.BodyEnd - item3.BodyStart >= 2 && (item3.Code == 39 || MgSwf.IsDefineWithId(item3.Code)))
				{
					int num7 = MgSwf.U16(d, item3.BodyStart);
					if ((num7 == charId && array != null) || (num7 == num3 && array2 != null))
					{
						num6 = Math.Min(num6, item3.Start);
					}
				}
			}
			if (num6 == int.MaxValue)
			{
				error = Loc.T("error.minimapBarDefsNotFound");
				return gfxBytes;
			}
			using MemoryStream memoryStream2 = new MemoryStream(d.Length + (int)memoryStream.Length + 256);
			bool flag3 = false;
			foreach (MgSwf.Tag item4 in list)
			{
				if (!flag3 && item4.Start >= num6)
				{
					memoryStream.Position = 0L;
					memoryStream.CopyTo(memoryStream2);
					flag3 = true;
				}
				bool flag4 = item4.Code == 39 || MgSwf.IsDefineWithId(item4.Code);
				int num8 = ((flag4 && item4.BodyEnd - item4.BodyStart >= 2) ? MgSwf.U16(d, item4.BodyStart) : (-1));
				if (flag4 && num8 == charId && array != null)
				{
					memoryStream2.Write(array);
				}
				else if (flag4 && num8 == num3 && array2 != null)
				{
					memoryStream2.Write(array2);
				}
				else if ((object)kit != null && item4.Code == 39 && (num8 == num || num8 == num2))
				{
					bool flag5 = num8 == num;
					SwfMatrix? gM = (flag5 ? new SwfMatrix?(kit.GroupSmall) : kit.GroupBig);
					SwfMatrix? bM = (flag5 ? kit.BgSmall : kit.BgBig);
					byte[] array4 = RewriteSpriteBody(d, item4, (MgSwf.Tag st) =>
					{
						if (st.Code != 26)
						{
							return (byte[]?)null;
						}
						MgSwf.Po2Info? po2Info2 = MgSwf.ParsePlaceObject2(d, st);
						if (!po2Info2.HasValue)
						{
							return (byte[]?)null;
						}
						if (po2Info2.Value.Name == "healthArmourMC" && gM.HasValue)
						{
							SwfMatrix valueOrDefault = gM.GetValueOrDefault();
							return Po2WithMatrix(d, st, valueOrDefault);
						}
						if (po2Info2.Value.Name == "bar_bg" && bM.HasValue)
						{
							SwfMatrix valueOrDefault2 = bM.GetValueOrDefault();
							return Po2WithMatrix(d, st, valueOrDefault2);
						}
						return (byte[]?)null;
					});
					memoryStream2.Write(array4);
				}
				else
				{
					memoryStream2.Write(d, item4.Start, item4.End - item4.Start);
				}
			}
			int num9;
			if (list.Count <= 0)
			{
				num9 = d.Length;
			}
			else
			{
				num9 = list[list.Count - 1].End;
			}
			int num10 = num9;
			if (num10 < d.Length)
			{
				memoryStream2.Write(d, num10, d.Length - num10);
			}
			MgSwf.WalkTop(d, out var tagStart2);
			byte[] array5 = memoryStream2.ToArray();
			byte[] array6 = new byte[tagStart2 + array5.Length];
			Array.Copy(d, 0, array6, 0, tagStart2);
			Array.Copy(array5, 0, array6, tagStart2, array5.Length);
			BitConverter.GetBytes((uint)array6.Length).CopyTo(array6, 4);
			return array6;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}

	private static byte[]? ApplySplit(byte[] gfxBytes, MinimapBarKit? kit, MinimapBarKit? bigKit, bool noBg, bool bigNoBg, out string? error)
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
		try
		{
			byte[] d = gfxBytes;
			List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var tagStart);
			Dictionary<int, MgSwf.Tag> dictionary = MgSwf.IndexSprites(d, list);
			int num = FindExport(d, list, "HEALTH_ARMOUR_ABILITY_SMALL");
			int num2 = FindExport(d, list, "HEALTH_ARMOUR_ABILITY_BIG");
			if (num < 0 || !dictionary.TryGetValue(num, out var value))
			{
				error = Loc.T("error.gfxExportMissing", ("name", "HEALTH_ARMOUR_ABILITY_SMALL"));
				return gfxBytes;
			}
			if (num2 < 0 || !dictionary.TryGetValue(num2, out var value2))
			{
				error = Loc.T("error.gfxExportMissing", ("name", "HEALTH_ARMOUR_ABILITY_BIG"));
				return gfxBytes;
			}
			MgSwf.Po2Info? po2Info = FindPlacement(d, value, "healthArmourMC");
			MgSwf.Po2Info? po2Info2 = FindPlacement(d, value2, "healthArmourMC");
			if (!po2Info.HasValue || !po2Info2.HasValue)
			{
				error = Loc.T("error.gfxExportMissing", ("name", "healthArmourMC"));
				return gfxBytes;
			}
			int charId = po2Info.Value.CharId;
			int num3 = FindPlacement(d, value, "bar_bg")?.CharId ?? (-1);
			int charId2 = po2Info2.Value.CharId;
			int num4 = FindPlacement(d, value2, "bar_bg")?.CharId ?? (-1);
			int num5 = 0;
			foreach (MgSwf.Tag item in list)
			{
				bool flag = item.Code == 39 || MgSwf.IsDefineWithId(item.Code);
				if (!flag)
				{
					tagStart = item.Code;
					bool flag2 = ((tagStart == 1001 || tagStart == 1005 || (uint)(tagStart - 1008) <= 1u) ? true : false);
					flag = flag2;
				}
				if (flag && item.BodyEnd - item.BodyStart >= 2)
				{
					int num6 = MgSwf.U16(d, item.BodyStart);
					if (num6 < 65535 && num6 > num5)
					{
						num5 = num6;
					}
				}
			}
			int nextId = num5 + 1;
			MemoryStream memoryStream = new MemoryStream();
			MemoryStream memoryStream2 = new MemoryStream();
			byte[] array = null;
			byte[] array2 = null;
			if ((object)kit != null)
			{
				List<byte[]> list2 = new List<byte[]>();
				foreach (MinimapBarKitPart item2 in from p in kit.Parts
					where !p.Bg
					orderby p.Depth
					select p)
				{
					bool empty = noBg && item2.Name != null && Enumerable.Contains(Troughs, item2.Name);
					int charId3 = BuildPartSprite(memoryStream, item2, empty, ref nextId);
					list2.Add(Po2(item2.Depth, charId3, item2.M, item2.Cx, item2.Name, item2.Clip));
				}
				array = SpriteTag(charId, 1, list2, null);
				MinimapBarKitPart minimapBarKitPart = kit.Parts.FirstOrDefault((MinimapBarKitPart p) => p.Bg);
				if (num3 >= 0)
				{
					array2 = (((object)minimapBarKitPart != null && !noBg) ? PartSpriteTag(memoryStream, minimapBarKitPart, num3, ref nextId) : EmptySpriteTag(num3));
				}
			}
			else if (noBg)
			{
				if (!dictionary.TryGetValue(charId, out var value3))
				{
					error = Loc.T("error.gfxSpriteNotFound", ("name", "healthArmourMC"));
					return gfxBytes;
				}
				int emptyId = nextId++;
				byte[] array3 = EmptySpriteTag(emptyId);
				memoryStream.Write(array3, 0, array3.Length);
				array = RewriteSpriteBody(d, value3, (MgSwf.Tag st) => TroughToEmpty(d, st, emptyId));
				if (num3 >= 0)
				{
					array2 = EmptySpriteTag(num3);
				}
			}
			int gB = nextId++;
			int bgB = ((num4 >= 0 && ((((object)bigKit != null) | bigNoBg) || dictionary.ContainsKey(num4))) ? nextId++ : (-1));
			SwfMatrix? gMB = null;
			SwfMatrix? bMB = null;
			if ((object)bigKit != null)
			{
				List<byte[]> list3 = new List<byte[]>();
				foreach (MinimapBarKitPart item3 in from p in bigKit.Parts
					where !p.Bg
					orderby p.Depth
					select p)
				{
					bool empty2 = bigNoBg && item3.Name != null && Enumerable.Contains(Troughs, item3.Name);
					int charId4 = BuildPartSprite(memoryStream2, item3, empty2, ref nextId);
					list3.Add(Po2(item3.Depth, charId4, item3.M, item3.Cx, item3.Name, item3.Clip));
				}
				memoryStream2.Write(SpriteTag(gB, 1, list3, null));
				if (bgB >= 0)
				{
					MinimapBarKitPart minimapBarKitPart2 = bigKit.Parts.FirstOrDefault((MinimapBarKitPart p) => p.Bg);
					memoryStream2.Write(((object)minimapBarKitPart2 != null && !bigNoBg) ? PartSpriteTag(memoryStream2, minimapBarKitPart2, bgB, ref nextId) : EmptySpriteTag(bgB));
				}
				gMB = bigKit.GroupBig;
				bMB = bigKit.BgBig;
			}
			else
			{
				if (!dictionary.TryGetValue(charId2, out var value4))
				{
					error = Loc.T("error.gfxSpriteNotFound", ("name", "healthArmourMC"));
					return gfxBytes;
				}
				int emptyB = -1;
				if (bigNoBg)
				{
					emptyB = nextId++;
					memoryStream2.Write(EmptySpriteTag(emptyB));
				}
				memoryStream2.Write(RewriteSpriteBody(d, value4, (MgSwf.Tag st) => (!bigNoBg) ? null : TroughToEmpty(d, st, emptyB), gB));
				if (bgB >= 0)
				{
					memoryStream2.Write((!bigNoBg && dictionary.TryGetValue(num4, out var value5)) ? RewriteSpriteBody(d, value5, (MgSwf.Tag _) => (byte[]?)null, bgB) : EmptySpriteTag(bgB));
				}
			}
			if (nextId >= 65535)
			{
				error = Loc.T("error.minimapNoFreeIds");
				return gfxBytes;
			}
			int num7 = int.MaxValue;
			foreach (MgSwf.Tag item4 in list)
			{
				if (item4.Code >= 0 && item4.BodyEnd - item4.BodyStart >= 2 && (item4.Code == 39 || MgSwf.IsDefineWithId(item4.Code)))
				{
					int num8 = MgSwf.U16(d, item4.BodyStart);
					if ((num8 == charId && array != null) || (num8 == num3 && array2 != null))
					{
						num7 = Math.Min(num7, item4.Start);
					}
				}
			}
			if (memoryStream.Length > 0 && num7 == int.MaxValue)
			{
				error = Loc.T("error.minimapBarDefsNotFound");
				return gfxBytes;
			}
			using MemoryStream memoryStream3 = new MemoryStream(d.Length + (int)memoryStream.Length + (int)memoryStream2.Length + 256);
			bool flag3 = memoryStream.Length == 0;
			bool flag4 = false;
			foreach (MgSwf.Tag item5 in list)
			{
				if (!flag3 && item5.Start >= num7)
				{
					memoryStream.Position = 0L;
					memoryStream.CopyTo(memoryStream3);
					flag3 = true;
				}
				bool flag5 = item5.Code == 39 || MgSwf.IsDefineWithId(item5.Code);
				int num9 = ((flag5 && item5.BodyEnd - item5.BodyStart >= 2) ? MgSwf.U16(d, item5.BodyStart) : (-1));
				if (flag5 && num9 == charId && array != null)
				{
					memoryStream3.Write(array);
				}
				else if (flag5 && num9 == num3 && array2 != null)
				{
					memoryStream3.Write(array2);
				}
				else if (item5.Code == 39 && num9 == num && (object)kit != null)
				{
					memoryStream3.Write(RewriteSpriteBody(d, item5, (MgSwf.Tag st) =>
					{
						if (st.Code != 26)
						{
							return (byte[]?)null;
						}
						MgSwf.Po2Info? po2Info3 = MgSwf.ParsePlaceObject2(d, st);
						if (!po2Info3.HasValue)
						{
							return (byte[]?)null;
						}
						if (po2Info3.Value.Name == "healthArmourMC")
						{
							return Po2WithMatrix(d, st, kit.GroupSmall);
						}
						if (po2Info3.Value.Name == "bar_bg")
						{
							SwfMatrix? bgSmall = kit.BgSmall;
							if (bgSmall.HasValue)
							{
								SwfMatrix valueOrDefault = bgSmall.GetValueOrDefault();
								return Po2WithMatrix(d, st, valueOrDefault);
							}
						}
						return (byte[]?)null;
					}));
				}
				else if (item5.Code == 39 && num9 == num2)
				{
					memoryStream2.Position = 0L;
					memoryStream2.CopyTo(memoryStream3);
					flag4 = true;
					memoryStream3.Write(RewriteSpriteBody(d, item5, (MgSwf.Tag st) =>
					{
						if (st.Code != 26)
						{
							return (byte[]?)null;
						}
						MgSwf.Po2Info? po2Info3 = MgSwf.ParsePlaceObject2(d, st);
						if (!po2Info3.HasValue || (po2Info3.Value.Flags & 2) == 0)
						{
							return (byte[]?)null;
						}
						if (po2Info3.Value.Name == "healthArmourMC")
						{
							return Po2Rebind(d, st, gB, gMB);
						}
						return (po2Info3.Value.Name == "bar_bg" && bgB >= 0) ? Po2Rebind(d, st, bgB, bMB) : null;
					}));
				}
				else
				{
					memoryStream3.Write(d, item5.Start, item5.End - item5.Start);
				}
			}
			if (!flag4)
			{
				error = Loc.T("error.minimapBigSpriteNotFound");
				return gfxBytes;
			}
			int num10;
			if (list.Count <= 0)
			{
				num10 = d.Length;
			}
			else
			{
				num10 = list[list.Count - 1].End;
			}
			int num11 = num10;
			if (num11 < d.Length)
			{
				memoryStream3.Write(d, num11, d.Length - num11);
			}
			MgSwf.WalkTop(d, out var tagStart2);
			byte[] array4 = memoryStream3.ToArray();
			byte[] array5 = new byte[tagStart2 + array4.Length];
			Array.Copy(d, 0, array5, 0, tagStart2);
			Array.Copy(array4, 0, array5, tagStart2, array4.Length);
			BitConverter.GetBytes((uint)array5.Length).CopyTo(array5, 4);
			return array5;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}

	private static byte[]? TroughToEmpty(byte[] d, MgSwf.Tag st, int emptyId)
	{
		if (st.Code != 26)
		{
			return null;
		}
		MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, st);
		if (!po2Info.HasValue || po2Info.Value.Name == null || !Enumerable.Contains(Troughs, po2Info.Value.Name) || (po2Info.Value.Flags & 2) == 0)
		{
			return null;
		}
		return Po2WithChar(d, st, emptyId);
	}

	private static int BuildPartSprite(MemoryStream defs, MinimapBarKitPart part, bool empty, ref int nextId)
	{
		int num = nextId++;
		byte[] array = (empty ? EmptySpriteTag(num) : PartSpriteTag(defs, part, num, ref nextId));
		defs.Write(array, 0, array.Length);
		return num;
	}

	private static byte[] PartSpriteTag(MemoryStream defs, MinimapBarKitPart part, int spriteId, ref int nextId)
	{
		int[] array = new int[part.Frames.Count];
		for (int i = 0; i < part.Frames.Count; i++)
		{
			MinimapBarKitFrame minimapBarKitFrame = part.Frames[i];
			int num = nextId++;
			int num2 = nextId++;
			byte[] array2 = MinimapHitBitmapService.BuildDefineBitsLossless2(num, minimapBarKitFrame.Width, minimapBarKitFrame.Height, minimapBarKitFrame.Rgba);
			byte[] array3 = MinimapHitBitmapService.BuildBitmapRectShape(num2, num, (X0: minimapBarKitFrame.X0, Y0: minimapBarKitFrame.Y0, X1: minimapBarKitFrame.X1, Y1: minimapBarKitFrame.Y1), minimapBarKitFrame.Width, minimapBarKitFrame.Height);
			defs.Write(array2, 0, array2.Length);
			defs.Write(array3, 0, array3.Length);
			array[i] = num2;
		}
		IReadOnlyList<int> readOnlyList2;
		if (part.Seq.Count <= 0)
		{
			IReadOnlyList<int> readOnlyList = new int[1] { (part.Frames.Count <= 0) ? (-1) : 0 };
			readOnlyList2 = readOnlyList;
		}
		else
		{
			readOnlyList2 = part.Seq;
		}
		List<List<byte[]>> list = new List<List<byte[]>>();
		int num3 = -1;
		foreach (int item in readOnlyList2)
		{
			List<byte[]> list2 = new List<byte[]>();
			int num4 = ((item >= 0 && item < array.Length) ? array[item] : (-1));
			if (num4 != num3)
			{
				if (num4 < 0)
				{
					list2.Add(RemoveObject2(1));
				}
				else if (num3 < 0)
				{
					list2.Add(Po2(1, num4, SwfMatrix.Identity, null, null, 0));
				}
				else
				{
					list2.Add(Po2Replace(1, num4));
				}
				num3 = num4;
			}
			list.Add(list2);
		}
		return SpriteTag(spriteId, list.Count, null, list);
	}

	private static byte[] EmptySpriteTag(int id)
	{
		return SpriteTag(id, 1, new List<byte[]>(), null);
	}

	private static byte[] SpriteTag(int id, int frameCount, List<byte[]>? placements, List<List<byte[]>>? frames)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes((ushort)id));
		memoryStream.Write(BitConverter.GetBytes((ushort)Math.Max(1, frameCount)));
		if (frames == null)
		{
			foreach (byte[] item in placements ?? new List<byte[]>())
			{
				memoryStream.Write(item);
			}
			memoryStream.Write("@\0"u8);
		}
		else
		{
			foreach (List<byte[]> frame in frames)
			{
				foreach (byte[] item2 in frame)
				{
					memoryStream.Write(item2);
				}
				memoryStream.Write("@\0"u8);
			}
		}
		memoryStream.Write(new byte[2] { 0, 0 });
		byte[] array = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(39, array.Length));
		memoryStream2.Write(array);
		return memoryStream2.ToArray();
	}

	private static byte[] Po2(int depth, int charId, SwfMatrix m, int[]? cx, string? name, int clip)
	{
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		int num = 6 | ((cx != null && cx.Length == 8) ? 8 : 0) | ((name != null) ? 32 : 0) | ((clip > 0) ? 64 : 0);
		bitWriter.WriteByte((byte)num);
		bitWriter.WriteUInt16((ushort)depth);
		bitWriter.WriteUInt16((ushort)charId);
		WriteMatrix(bitWriter, m);
		if (cx != null && cx.Length == 8)
		{
			WriteCx(bitWriter, cx);
		}
		byte[] array = bitWriter.ToArray();
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(array);
		if (name != null)
		{
			memoryStream.Write(Encoding.ASCII.GetBytes(name));
			memoryStream.WriteByte(0);
		}
		if (clip > 0)
		{
			memoryStream.Write(BitConverter.GetBytes((ushort)clip));
		}
		return Tag(26, memoryStream.ToArray());
	}

	private static byte[] Po2Replace(int depth, int charId)
	{
		byte[] array = new byte[5] { 3, 0, 0, 0, 0 };
		BitConverter.GetBytes((ushort)depth).CopyTo(array, 1);
		BitConverter.GetBytes((ushort)charId).CopyTo(array, 3);
		return Tag(26, array);
	}

	private static byte[] RemoveObject2(int depth)
	{
		return Tag(28, BitConverter.GetBytes((ushort)depth));
	}

	private static byte[] Tag(int code, byte[] body)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(MgSwf.TagHeader(code, body.Length));
		memoryStream.Write(body);
		return memoryStream.ToArray();
	}

	private static int Fx(double v)
	{
		return (int)Math.Round(v * 65536.0, MidpointRounding.AwayFromZero);
	}

	internal static void WriteMatrix(MgSwf.BitWriter bw, SwfMatrix m)
	{
		bool flag = Math.Abs(m.A - 1.0) > 1E-09 || Math.Abs(m.D - 1.0) > 1E-09;
		bool flag2 = Math.Abs(m.B) > 1E-09 || Math.Abs(m.C) > 1E-09;
		bw.WriteBits(flag ? 1 : 0, 1);
		if (flag)
		{
			int num = Fx(m.A);
			int num2 = Fx(m.D);
			int num3 = Math.Max(MgSwf.SignedBits(num), MgSwf.SignedBits(num2));
			bw.WriteBits(num3, 5);
			bw.WriteBits(num, num3);
			bw.WriteBits(num2, num3);
		}
		bw.WriteBits(flag2 ? 1 : 0, 1);
		if (flag2)
		{
			int num4 = Fx(m.B);
			int num5 = Fx(m.C);
			int num6 = Math.Max(MgSwf.SignedBits(num4), MgSwf.SignedBits(num5));
			bw.WriteBits(num6, 5);
			bw.WriteBits(num4, num6);
			bw.WriteBits(num5, num6);
		}
		int num7 = (int)Math.Round(m.Tx);
		int num8 = (int)Math.Round(m.Ty);
		int num9 = Math.Max(MgSwf.SignedBits(num7), MgSwf.SignedBits(num8));
		bw.WriteBits(num9, 5);
		bw.WriteBits(num7, num9);
		bw.WriteBits(num8, num9);
		bw.Align();
	}

	private static void WriteCx(MgSwf.BitWriter bw, int[] cx)
	{
		int num = cx.Select(MgSwf.SignedBits).Max();
		bw.WriteBits(1, 1);
		bw.WriteBits(1, 1);
		bw.WriteBits(num, 4);
		for (int i = 0; i < 4; i++)
		{
			bw.WriteBits(cx[i], num);
		}
		for (int j = 4; j < 8; j++)
		{
			bw.WriteBits(cx[j], num);
		}
		bw.Align();
	}

	private static (int MStart, int MEnd) MatrixSpan(byte[] d, MgSwf.Tag t)
	{
		int num = d[t.BodyStart];
		int num2 = t.BodyStart + 3 + (((num & 2) != 0) ? 2 : 0);
		if ((num & 4) == 0)
		{
			return (MStart: num2, MEnd: num2);
		}
		MgSwf.BitReader bitReader = new MgSwf.BitReader(d, num2);
		if (bitReader.ReadUB(1) == 1)
		{
			int n = bitReader.ReadUB(5);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
		}
		if (bitReader.ReadUB(1) == 1)
		{
			int n2 = bitReader.ReadUB(5);
			bitReader.ReadSB(n2);
			bitReader.ReadSB(n2);
		}
		int n3 = bitReader.ReadUB(5);
		bitReader.ReadSB(n3);
		bitReader.ReadSB(n3);
		return (MStart: num2, MEnd: bitReader.AlignedPos);
	}

	private static byte[] Po2WithMatrix(byte[] d, MgSwf.Tag t, SwfMatrix m)
	{
		(int MStart, int MEnd) tuple = MatrixSpan(d, t);
		int item = tuple.MStart;
		int item2 = tuple.MEnd;
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		WriteMatrix(bitWriter, m);
		byte[] array = bitWriter.ToArray();
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.WriteByte((byte)(d[t.BodyStart] | 4));
		memoryStream.Write(d, t.BodyStart + 1, item - (t.BodyStart + 1));
		memoryStream.Write(array);
		memoryStream.Write(d, item2, t.BodyEnd - item2);
		return Tag(26, memoryStream.ToArray());
	}

	private static byte[] Po2WithChar(byte[] d, MgSwf.Tag t, int charId)
	{
		byte[] array = new byte[t.BodyEnd - t.BodyStart];
		Array.Copy(d, t.BodyStart, array, 0, array.Length);
		BitConverter.GetBytes((ushort)charId).CopyTo(array, 3);
		return Tag(26, array);
	}

	private static byte[] Po2Rebind(byte[] d, MgSwf.Tag t, int charId, SwfMatrix? m)
	{
		byte[] array = new byte[t.BodyEnd - t.BodyStart];
		Array.Copy(d, t.BodyStart, array, 0, array.Length);
		BitConverter.GetBytes((ushort)charId).CopyTo(array, 3);
		if (m.HasValue)
		{
			SwfMatrix valueOrDefault = m.GetValueOrDefault();
			(int MStart, int MEnd) tuple = MatrixSpan(d, t);
			int item = tuple.MStart;
			int item2 = tuple.MEnd;
			int num = item - t.BodyStart;
			int num2 = item2 - t.BodyStart;
			MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
			WriteMatrix(bitWriter, valueOrDefault);
			byte[] array2 = bitWriter.ToArray();
			using MemoryStream memoryStream = new MemoryStream();
			memoryStream.WriteByte((byte)(array[0] | 4));
			memoryStream.Write(array, 1, num - 1);
			memoryStream.Write(array2);
			memoryStream.Write(array, num2, array.Length - num2);
			return Tag(26, memoryStream.ToArray());
		}
		return Tag(26, array);
	}

	private static byte[] RewriteSpriteBody(byte[] d, MgSwf.Tag sprite, Func<MgSwf.Tag, byte[]?> rewrite, int? newId = null)
	{
		using MemoryStream memoryStream = new MemoryStream();
		if (newId.HasValue)
		{
			int valueOrDefault = newId.GetValueOrDefault();
			memoryStream.Write(BitConverter.GetBytes((ushort)valueOrDefault));
			memoryStream.Write(d, sprite.BodyStart + 2, 2);
		}
		else
		{
			memoryStream.Write(d, sprite.BodyStart, 4);
		}
		foreach (MgSwf.Tag item in MgSwf.Walk(d, sprite.BodyStart + 4, sprite.BodyEnd))
		{
			byte[] array = rewrite(item);
			if (array != null)
			{
				memoryStream.Write(array);
			}
			else
			{
				memoryStream.Write(d, item.Start, item.End - item.Start);
			}
		}
		byte[] body = memoryStream.ToArray();
		return Tag(39, body);
	}

	private static MgSwf.Po2Info? FindPlacement(byte[] d, MgSwf.Tag sprite, string name)
	{
		foreach (MgSwf.Tag item in MgSwf.Walk(d, sprite.BodyStart + 4, sprite.BodyEnd))
		{
			if (item.Code == 1)
			{
				break;
			}
			if (item.Code == 26)
			{
				MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item);
				if (po2Info?.Name == name && po2Info.Value.CharId > 0)
				{
					return po2Info;
				}
			}
		}
		return null;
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
}
