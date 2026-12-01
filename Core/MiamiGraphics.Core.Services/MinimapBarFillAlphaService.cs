using System;
using System.Collections.Generic;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapBarFillAlphaService
{
	public static byte[]? RaiseFillAlpha(byte[] gfxBytes, bool hpBar, bool armourBar, out string? error, out int patched)
	{
		return RaiseFillAlpha(gfxBytes, hpBar, armourBar, hpBar, armourBar, out error, out patched);
	}

	public static byte[]? RaiseFillAlpha(byte[] gfxBytes, bool hpFill, bool armourFill, bool hpTrough, bool armourTrough, out string? error, out int patched)
	{
		error = null;
		patched = 0;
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
		if (!hpFill && !armourFill && !hpTrough && !armourTrough)
		{
			return gfxBytes;
		}
		try
		{
			byte[] d = (byte[])gfxBytes.Clone();
			List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var tagStart);
			if (list.Count == 0)
			{
				error = Loc.T("error.tagStreamEmpty");
				return null;
			}
			Dictionary<int, MgSwf.Tag> dictionary = new Dictionary<int, MgSwf.Tag>();
			foreach (MgSwf.Tag item in list)
			{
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
				if (flag && item.BodyEnd - item.BodyStart >= 3)
				{
					dictionary[MgSwf.U16(d, item.BodyStart)] = item;
				}
			}
			Dictionary<int, MgSwf.Tag> dictionary2 = MgSwf.IndexSprites(d, list);
			HashSet<string> wanted = new HashSet<string>(StringComparer.Ordinal);
			if (hpFill)
			{
				wanted.Add("healthBar");
			}
			if (hpTrough)
			{
				wanted.Add("healthTrough");
			}
			if (armourFill)
			{
				wanted.Add("armourBar");
			}
			if (armourTrough)
			{
				wanted.Add("armourTrough");
			}
			HashSet<int> roots = new HashSet<int>();
			Scan(list);
			foreach (MgSwf.Tag item2 in list)
			{
				if (item2.Code == 39 && item2.BodyEnd - item2.BodyStart >= 4)
				{
					Scan(MgSwf.Walk(d, item2.BodyStart + 4, item2.BodyEnd));
				}
			}
			if (roots.Count == 0)
			{
				error = Loc.T("error.barClipsNotFound");
				return d;
			}
			HashSet<int> hashSet = new HashSet<int>();
			Queue<(int, int)> queue = new Queue<(int, int)>();
			foreach (int item3 in roots)
			{
				queue.Enqueue((item3, 0));
			}
			HashSet<int> hashSet2 = new HashSet<int>();
			while (queue.Count > 0)
			{
				var (num, num2) = queue.Dequeue();
				if (!hashSet2.Add(num) || num2 > 4)
				{
					continue;
				}
				if (dictionary.ContainsKey(num))
				{
					hashSet.Add(num);
				}
				else
				{
					if (!dictionary2.TryGetValue(num, out var value))
					{
						continue;
					}
					foreach (MgSwf.Tag item4 in MgSwf.Walk(d, value.BodyStart + 4, value.BodyEnd))
					{
						if (item4.Code != 26)
						{
							continue;
						}
						MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item4);
						if (po2Info.HasValue)
						{
							MgSwf.Po2Info valueOrDefault = po2Info.GetValueOrDefault();
							if (valueOrDefault.CharId > 0)
							{
								queue.Enqueue((valueOrDefault.CharId, num2 + 1));
							}
						}
					}
				}
			}
			if (hashSet.Count == 0)
			{
				error = Loc.T("error.barClipsNoDefineShape");
				return d;
			}
			foreach (int item5 in hashSet)
			{
				MgSwf.Tag t = dictionary[item5];
				tagStart = t.Code;
				bool flag = ((tagStart == 2 || tagStart == 22) ? true : false);
				if (!flag && !PatchFillAlphas(d, t, ref patched))
				{
					error = Loc.T("error.defineShapeNonStandard", ("id", item5));
				}
			}
			return d;
			void Scan(IEnumerable<MgSwf.Tag> tags)
			{
				foreach (MgSwf.Tag tag in tags)
				{
					if (tag.Code == 26)
					{
						MgSwf.Po2Info? po2Info2 = MgSwf.ParsePlaceObject2(d, tag);
						if (po2Info2.HasValue)
						{
							MgSwf.Po2Info valueOrDefault2 = po2Info2.GetValueOrDefault();
							if (valueOrDefault2.Name != null && valueOrDefault2.CharId > 0 && wanted.Contains(valueOrDefault2.Name))
							{
								roots.Add(valueOrDefault2.CharId);
							}
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}

	private static bool PatchFillAlphas(byte[] d, MgSwf.Tag t, ref int patched)
	{
		try
		{
			int pos = t.BodyStart + 2;
			MgSwf.BitReader bitReader = new MgSwf.BitReader(d, pos);
			int n = bitReader.ReadUB(5);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
			pos = bitReader.AlignedPos;
			if (t.Code == 83)
			{
				MgSwf.BitReader bitReader2 = new MgSwf.BitReader(d, pos);
				n = bitReader2.ReadUB(5);
				bitReader2.ReadSB(n);
				bitReader2.ReadSB(n);
				bitReader2.ReadSB(n);
				bitReader2.ReadSB(n);
				pos = bitReader2.AlignedPos + 1;
			}
			if (pos >= t.BodyEnd)
			{
				return false;
			}
			int num = d[pos++];
			if (num == 255)
			{
				num = MgSwf.U16(d, pos);
				pos += 2;
			}
			List<int> list = new List<int>();
			for (int i = 0; i < num; i++)
			{
				if (pos >= t.BodyEnd)
				{
					return false;
				}
				int num2 = d[pos++];
				if (num2 == 0)
				{
					if (pos + 4 > t.BodyEnd)
					{
						return false;
					}
					list.Add(pos + 3);
					pos += 4;
				}
				else if ((num2 == 16 || (uint)(num2 - 18) <= 1u) ? true : false)
				{
					pos = SkipMatrix(d, pos);
					if (pos >= t.BodyEnd)
					{
						return false;
					}
					int num3 = d[pos++] & 0xF;
					for (int j = 0; j < num3; j++)
					{
						if (pos + 5 > t.BodyEnd)
						{
							return false;
						}
						list.Add(pos + 4);
						pos += 5;
					}
					if (num2 == 19)
					{
						pos += 2;
					}
				}
				else
				{
					if ((uint)(num2 - 64) > 3u)
					{
						return false;
					}
					pos = SkipMatrix(d, pos + 2);
				}
				if (pos > t.BodyEnd)
				{
					return false;
				}
			}
			foreach (int item in list)
			{
				if (d[item] > 0 && d[item] < byte.MaxValue)
				{
					d[item] = byte.MaxValue;
					patched++;
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static int SkipMatrix(byte[] d, int p)
	{
		MgSwf.BitReader bitReader = new MgSwf.BitReader(d, p);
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
		return bitReader.AlignedPos;
	}
}
