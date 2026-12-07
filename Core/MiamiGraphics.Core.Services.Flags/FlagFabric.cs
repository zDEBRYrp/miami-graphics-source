using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace MiamiGraphics.Core.Services.Flags;

public static class FlagFabric
{
	public sealed record Donor(string Sheet, int K, bool OnlyLargest, string Note);

	public readonly record struct Stats(double Masked, double Std, double SeamRatio, int Regions, int Unmixed);

	private static readonly ConcurrentDictionary<string, byte[]> Cache = new ConcurrentDictionary<string, byte[]>();

	public static IReadOnlyDictionary<string, Donor> Donors { get; } = new Dictionary<string, Donor>(StringComparer.OrdinalIgnoreCase)
	{
		["russia"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "свой: три полосы, складки чистые"),
		["germany"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "чёрная полоса слишком тёмная (по шву светлая линия) - донор Россия, та же роспись малого флага"),
		["france"] = new Donor("prop_flag_france", 3, OnlyLargest: false, "свой: три вертикальные полосы, большой флаг"),
		["ireland"] = new Donor("prop_flag_ireland", 3, OnlyLargest: false, "свой: три вертикальные полосы, большой флаг"),
		["japan"] = new Donor("prop_flag_japan", 2, OnlyLargest: false, "свой: белое поле и диск, каждый по своей основе (залитый диск давал гладкое пятно)"),
		["us"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "звёзды и 13 полос просвечивают - донор Россия"),
		["sa"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "эмблема штата - донор Россия"),
		["ls"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "герб города - донор Россия"),
		["lsservices"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "эмблема и надпись - донор Россия"),
		["lsfd"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "эмблема и надпись - донор Россия"),
		["sapd"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "эмблема и надпись - донор Россия"),
		["sheriff"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "звезда и надпись - донор Россия"),
		["canada"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "кленовый лист - донор Россия"),
		["uk"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "тонкие кресты - донор Россия"),
		["scotland"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "косой крест, лист 512×256 - донор Россия ×2"),
		["mexico"] = new Donor("prop_flag_france", 3, OnlyLargest: false, "герб - донор Франция (тот же большой флаг)"),
		["eu"] = new Donor("prop_flag_russia", 3, OnlyLargest: false, "круг звёзд - донор Россия")
	};

	public static byte[] FoldMap(FlagGame game, string kindId)
	{
		FlagSheetInfo kind = game.Sheet("kind:" + kindId) ?? throw new FlagException("bad_input", "вида " + kindId + " нет в игре");
		Donor donor = (Donors.TryGetValue(kindId, out Donor value) ? value : new Donor(kind.Sheet, 3, OnlyLargest: false, "свой лист"));
		FlagSheetInfo src = game.Sheet(donor.Sheet) ?? kind;
		string key = Convert.ToHexString(SHA256.HashData(src.Dxt)).Substring(0, 24) + $"|{donor.K}|{donor.OnlyLargest}|{kind.Width}x{kind.Height}";
		return (byte[])Cache.GetOrAdd(key, (string __) =>
		{
			float[] array = Compute(FlagCodec.Decode(src.Dxt, src.Width, src.Height, 0), src.Width, src.Height, donor.K, donor.OnlyLargest, out var _);
			if (src.Width != kind.Width || src.Height != kind.Height)
			{
				array = Resize(array, src.Width, src.Height, kind.Width, kind.Height);
			}
			return ToBytes(array, kind.Width, kind.Height);
		}).Clone();
	}

	public static float[] Compute(byte[] rgba, int w, int h, int k, bool onlyLargest, out Stats stats)
	{
		int num = FlagCodec.SleeveWidth(w);
		int num2 = w * h;
		float[] array = new float[num2];
		float[] array2 = new float[num2 * 3];
		for (int i = 0; i < num2; i++)
		{
			float num3 = FlagCodec.ToLinear(rgba[i * 4]);
			float num4 = FlagCodec.ToLinear(rgba[i * 4 + 1]);
			float num5 = FlagCodec.ToLinear(rgba[i * 4 + 2]);
			array[i] = 0.2126f * num3 + 0.7152f * num4 + 0.0722f * num5;
			ToLab(num3, num4, num5, out array2[i * 3], out array2[i * 3 + 1], out array2[i * 3 + 2]);
		}
		List<int> list = new List<int>(num2);
		for (int j = 0; j < h; j++)
		{
			for (int l = num; l < w; l++)
			{
				list.Add(j * w + l);
			}
		}
		int[] label = KMeans(array2, list, Math.Max(1, k), num2);
		int[] comp = new int[num2];
		Array.Fill(comp, -1);
		List<int> list2 = new List<int>();
		Stack<int> stack = new Stack<int>();
		foreach (int item3 in list)
		{
			if (comp[item3] >= 0)
			{
				continue;
			}
			int id = list2.Count;
			int num6 = 0;
			comp[item3] = id;
			stack.Push(item3);
			while (stack.Count > 0)
			{
				int p = stack.Pop();
				num6++;
				int num7 = p % w;
				int num8 = p / w;
				if (num7 > num)
				{
					Try(p - 1);
				}
				if (num7 < w - 1)
				{
					Try(p + 1);
				}
				if (num8 > 0)
				{
					Try(p - w);
				}
				if (num8 < h - 1)
				{
					Try(p + w);
				}
				void Try(int q)
				{
					if (comp[q] < 0 && label[q] == label[p])
					{
						comp[q] = id;
						stack.Push(q);
					}
				}
			}
			list2.Add(num6);
		}
		int num9 = Math.Max(1, (int)((double)list.Count * 0.005));
		int num10 = ((list2.Count == 0) ? (-1) : list2.IndexOf(list2.Max()));
		bool[] known = new bool[num2];
		bool[] array3 = new bool[num2];
		foreach (int item4 in list)
		{
			int num11 = item4 % w;
			int num12 = item4 / w;
			bool flag = false;
			for (int m = -2; m <= 2; m++)
			{
				if (flag)
				{
					break;
				}
				for (int n = -2; n <= 2; n++)
				{
					int num13 = num11 + n;
					int num14 = num12 + m;
					if (num13 >= num && num13 < w && num14 >= 0 && num14 < h && label[num14 * w + num13] != label[item4])
					{
						flag = true;
						break;
					}
				}
			}
			bool flag2 = (num11 > num && label[item4 - 1] != label[item4]) || (num12 > 0 && label[item4 - w] != label[item4]);
			array3[item4] = flag2;
			bool flag3 = list2[comp[item4]] < num9;
			bool flag4 = onlyLargest && comp[item4] != num10;
			known[item4] = !flag && !flag3 && !flag4;
		}
		float[] array4 = new float[num2];
		Array.Fill(array4, 1f);
		Dictionary<int, List<float>> byComp = new Dictionary<int, List<float>>();
		foreach (int item5 in list)
		{
			if (known[item5])
			{
				if (!byComp.TryGetValue(comp[item5], out List<float> value))
				{
					value = (byComp[comp[item5]] = new List<float>());
				}
				value.Add(array[item5]);
			}
		}
		Dictionary<int, float> dictionary = byComp.ToDictionary((KeyValuePair<int, List<float>> kv) => kv.Key, (KeyValuePair<int, List<float>> kv) =>
		{
			kv.Value.Sort();
			return Math.Max(0.0001f, kv.Value[kv.Value.Count / 2]);
		});
		Dictionary<(int, int), List<float>> dictionary2 = new Dictionary<(int, int), List<float>>();
		int key;
		foreach (int item6 in list)
		{
			if (!known[item6] || array[item6] <= 0.0001f)
			{
				continue;
			}
			int num15 = item6 % w;
			int num16 = item6 / w;
			(int, int)[] array5 = new (int, int)[2]
			{
				(6, 0),
				(0, 6)
			};
			for (key = 0; key < array5.Length; key++)
			{
				(int, int) tuple = array5[key];
				int item = tuple.Item1;
				int item2 = tuple.Item2;
				int num17 = num15 + item;
				int num18 = num16 + item2;
				if (num17 >= w || num18 >= h)
				{
					continue;
				}
				int num19 = num18 * w + num17;
				if (known[num19] && comp[num19] != comp[item6] && !(array[num19] <= 0.0001f))
				{
					int num20 = comp[item6];
					int num21 = comp[num19];
					float num22 = MathF.Log(array[num19] / array[item6]);
					if (num20 > num21)
					{
						int num23 = num21;
						num21 = num20;
						num20 = num23;
						num22 = 0f - num22;
					}
					if (!dictionary2.TryGetValue((num20, num21), out var value2))
					{
						value2 = (dictionary2[(num20, num21)] = new List<float>());
					}
					value2.Add(num22);
				}
			}
		}
		Dictionary<int, float> baseY = new Dictionary<int, float>();
		if (dictionary.Count > 0)
		{
			int key2 = (from c in dictionary.Keys
				orderby byComp[c].Count descending, c
				select c).First();
			baseY[key2] = dictionary[key2];
			while (true)
			{
				KeyValuePair<(int, int), List<float>> keyValuePair = dictionary2.Where((KeyValuePair<(int A, int B), List<float>> e) => e.Value.Count >= 20 && (baseY.ContainsKey(e.Key.A) ^ baseY.ContainsKey(e.Key.B))).OrderByDescending((KeyValuePair<(int A, int B), List<float>> e) => e.Value.Count).ThenBy((KeyValuePair<(int A, int B), List<float>> e) => e.Key.A)
					.ThenBy((KeyValuePair<(int A, int B), List<float>> e) => e.Key.B)
					.FirstOrDefault();
				if (keyValuePair.Value == null)
				{
					break;
				}
				keyValuePair.Value.Sort();
				float num24 = keyValuePair.Value[keyValuePair.Value.Count / 2];
				if (baseY.TryGetValue(keyValuePair.Key.Item1, out var value3))
				{
					baseY[keyValuePair.Key.Item2] = value3 * MathF.Exp(num24);
				}
				else
				{
					baseY[keyValuePair.Key.Item1] = baseY[keyValuePair.Key.Item2] * MathF.Exp(0f - num24);
				}
			}
			foreach (int key4 in dictionary.Keys)
			{
				if (!baseY.ContainsKey(key4))
				{
					baseY[key4] = dictionary[key4];
				}
			}
		}
		foreach (int item7 in list)
		{
			if (known[item7])
			{
				array4[item7] = array[item7] / baseY[comp[item7]];
			}
		}
		float[] srgb = new float[num2 * 3];
		for (int num25 = 0; num25 < num2; num25++)
		{
			for (int num26 = 0; num26 < 3; num26++)
			{
				srgb[num25 * 3 + num26] = (float)(int)rgba[num25 * 4 + num26] / 255f;
			}
		}
		Dictionary<int, float[]> dictionary3 = new Dictionary<int, float[]>();
		Dictionary<int, List<int>> dictionary4 = new Dictionary<int, List<int>>();
		foreach (int item8 in list)
		{
			if (known[item8])
			{
				if (!dictionary4.TryGetValue(comp[item8], out var value4))
				{
					value4 = (dictionary4[comp[item8]] = new List<int>());
				}
				value4.Add(item8);
			}
		}
		foreach (KeyValuePair<int, List<int>> item9 in dictionary4)
		{
			item9.Deconstruct(out key, out var value5);
			int key3 = key;
			List<int> source = value5;
			float num27 = MathF.Pow(baseY[key3] / dictionary[key3], 0.45454544f);
			float[] array6 = new float[3];
			int ch = 0;
			while (ch < 3)
			{
				List<float> list6 = (from num90 in source
					select srgb[num90 * 3 + ch] into x
					orderby x
					select x).ToList();
				array6[ch] = list6[list6.Count / 2] * num27;
				key = ch++;
			}
			dictionary3[key3] = array6;
		}
		int num28 = 0;
		foreach (int item10 in list)
		{
			if (known[item10] || !dictionary3.TryGetValue(comp[item10], out var value6) || (onlyLargest && comp[item10] != num10))
			{
				continue;
			}
			int num29 = item10 % w;
			int num30 = item10 / w;
			Dictionary<int, int> dictionary5 = new Dictionary<int, int>();
			for (int num31 = -2; num31 <= 2; num31++)
			{
				for (int num32 = -2; num32 <= 2; num32++)
				{
					int num33 = num29 + num32;
					int num34 = num30 + num31;
					if (num33 >= num && num33 < w && num34 >= 0 && num34 < h)
					{
						int num35 = comp[num34 * w + num33];
						if (num35 != comp[item10] && dictionary3.ContainsKey(num35) && (!onlyLargest || num35 == num10))
						{
							dictionary5[num35] = dictionary5.GetValueOrDefault(num35) + 1;
						}
					}
				}
			}
			if (dictionary5.Count == 0)
			{
				continue;
			}
			float[] array7 = dictionary3[(from v in dictionary5
				orderby v.Value descending, v.Key
				select v).First().Key];
			double num36 = 0.0;
			double num37 = 0.0;
			double num38 = 0.0;
			double num39 = 0.0;
			double num40 = 0.0;
			double num41 = 0.0;
			for (int num42 = 0; num42 < 3; num42++)
			{
				double num43 = srgb[item10 * 3 + num42];
				num36 += (double)(value6[num42] * value6[num42]);
				num37 += (double)(value6[num42] * array7[num42]);
				num38 += (double)(array7[num42] * array7[num42]);
				num39 += (double)value6[num42] * num43;
				num40 += (double)array7[num42] * num43;
				num41 += num43 * num43;
			}
			double num44 = num36 * num38 - num37 * num37;
			if (num44 < 0.001 * num36 * num38)
			{
				continue;
			}
			double num45 = (num39 * num38 - num40 * num37) / num44;
			double num46 = (num40 * num36 - num39 * num37) / num44;
			double num47 = num45 + num46;
			if (!(num47 < 0.6) && !(num47 > 1.3) && !(num45 < -0.05 * num47) && !(num46 < -0.05 * num47))
			{
				double num48 = 0.0;
				for (int num49 = 0; num49 < 3; num49++)
				{
					double num50 = (double)srgb[item10 * 3 + num49] - num45 * (double)value6[num49] - num46 * (double)array7[num49];
					num48 += num50 * num50;
				}
				if (!(num48 > 0.0036 * Math.Max(num41, 1E-06)))
				{
					array4[item10] = (float)Math.Pow(num47, 2.2);
					known[item10] = true;
					num28++;
				}
			}
		}
		int num51 = Enumerable.Count(list, (int num90) => !known[num90]);
		for (int num52 = 0; num52 < 300; num52++)
		{
			foreach (int item11 in list)
			{
				if (!known[item11])
				{
					int num53 = item11 % w;
					int num54 = item11 / w;
					float num55 = 0f;
					int num56 = 0;
					if (num53 > num)
					{
						num55 += array4[item11 - 1];
						num56++;
					}
					if (num53 < w - 1)
					{
						num55 += array4[item11 + 1];
						num56++;
					}
					if (num54 > 0)
					{
						num55 += array4[item11 - w];
						num56++;
					}
					if (num54 < h - 1)
					{
						num55 += array4[item11 + w];
						num56++;
					}
					if (num56 > 0)
					{
						array4[item11] = num55 / (float)num56;
					}
				}
			}
		}
		List<int> list7 = new List<int>();
		foreach (int item12 in list)
		{
			int num57 = item12 % w;
			int num58 = item12 / w;
			bool flag5 = false;
			for (int num59 = -2; num59 <= 2; num59++)
			{
				if (flag5)
				{
					break;
				}
				for (int num60 = -2; num60 <= 2; num60++)
				{
					int num61 = num57 + num60;
					int num62 = num58 + num59;
					if (num61 >= num && num61 < w && num62 >= 0 && num62 < h && label[num62 * w + num61] != label[item12])
					{
						flag5 = true;
						break;
					}
				}
			}
			if (flag5)
			{
				list7.Add(item12);
			}
		}
		List<float> list8 = new List<float>(25);
		for (int num63 = 0; num63 < 2; num63++)
		{
			float[] array8 = new float[list7.Count];
			for (int num64 = 0; num64 < list7.Count; num64++)
			{
				int num65 = list7[num64];
				int num66 = num65 % w;
				int num67 = num65 / w;
				list8.Clear();
				for (int num68 = -2; num68 <= 2; num68++)
				{
					for (int num69 = -2; num69 <= 2; num69++)
					{
						int num70 = num66 + num69;
						int num71 = num67 + num68;
						if (num70 >= num && num70 < w && num71 >= 0 && num71 < h)
						{
							list8.Add(array4[num71 * w + num70]);
						}
					}
				}
				list8.Sort();
				array8[num64] = list8[list8.Count / 2];
			}
			for (int num72 = 0; num72 < list7.Count; num72++)
			{
				array4[list7[num72]] = array8[num72];
			}
		}
		double num73 = 0.0;
		foreach (int item13 in list)
		{
			num73 += Math.Log(Math.Max(0.001f, array4[item13]));
		}
		float num74 = (float)Math.Exp(num73 / (double)Math.Max(1, list.Count));
		foreach (int item14 in list)
		{
			float num75 = array4[item14] / num74;
			array4[item14] = ((num75 >= 1f) ? (1f + 0.4f * MathF.Tanh((num75 - 1f) / 0.4f)) : (1f - 0.4f * MathF.Tanh((1f - num75) / 0.4f)));
		}
		for (int num76 = 0; num76 < 2; num76++)
		{
			double num77 = 0.0;
			foreach (int item15 in list)
			{
				num77 += (double)array4[item15];
			}
			float num78 = (float)(num77 / (double)Math.Max(1, list.Count));
			if (!(num78 > 0.0001f))
			{
				continue;
			}
			foreach (int item16 in list)
			{
				array4[item16] = Math.Clamp(array4[item16] / num78, 0.6f, 1.4f);
			}
		}
		for (int num79 = 0; num79 < h; num79++)
		{
			for (int num80 = 0; num80 < num; num80++)
			{
				array4[num79 * w + num80] = 1f;
			}
		}
		double num81 = 0.0;
		double num82 = 0.0;
		foreach (int item17 in list)
		{
			num81 += (double)array4[item17];
			num82 += (double)(array4[item17] * array4[item17]);
		}
		num81 /= (double)list.Count;
		double value7 = Math.Sqrt(Math.Max(0.0, num82 / (double)list.Count - num81 * num81));
		double num83 = 0.0;
		double num84 = 0.0;
		int num85 = 0;
		int num86 = 0;
		foreach (int item18 in list)
		{
			int num87 = item18 % w;
			int num88 = item18 / w;
			if (num87 > num && num88 != 0)
			{
				double num89 = Math.Abs(array4[item18] - array4[item18 - 1]) + Math.Abs(array4[item18] - array4[item18 - w]);
				if (array3[item18])
				{
					num83 += num89;
					num85++;
				}
				else
				{
					num84 += num89;
					num86++;
				}
			}
		}
		double value8 = ((num85 == 0 || num84 == 0.0) ? 1.0 : (num83 / (double)num85 / (num84 / (double)num86)));
		stats = new Stats(Math.Round((double)num51 / (double)list.Count, 4), Math.Round(value7, 4), Math.Round(value8, 3), list2.Count, num28);
		return array4;
	}

	public static byte[] ToBytes(float[] fold, int w, int h)
	{
		byte[] array = new byte[w * h];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (byte)Math.Clamp((int)Math.Round(fold[i] * 128f, MidpointRounding.AwayFromZero), 0, 255);
		}
		return array;
	}

	internal static float[] Resize(float[] src, int sw, int sh, int dw, int dh)
	{
		float[] array = new float[dw * dh];
		for (int i = 0; i < dh; i++)
		{
			float num = Math.Clamp(((float)i + 0.5f) * (float)sh / (float)dh - 0.5f, 0f, sh - 1);
			int num2 = (int)num;
			int num3 = Math.Min(sh - 1, num2 + 1);
			float num4 = num - (float)num2;
			for (int j = 0; j < dw; j++)
			{
				float num5 = Math.Clamp(((float)j + 0.5f) * (float)sw / (float)dw - 0.5f, 0f, sw - 1);
				int num6 = (int)num5;
				int num7 = Math.Min(sw - 1, num6 + 1);
				float num8 = num5 - (float)num6;
				float num9 = src[num2 * sw + num6] * (1f - num8) + src[num2 * sw + num7] * num8;
				float num10 = src[num3 * sw + num6] * (1f - num8) + src[num3 * sw + num7] * num8;
				array[i * dw + j] = num9 * (1f - num4) + num10 * num4;
			}
		}
		int num11 = FlagCodec.SleeveWidth(dw);
		for (int k = 0; k < dh; k++)
		{
			for (int l = 0; l < num11; l++)
			{
				array[k * dw + l] = 1f;
			}
		}
		return array;
	}

	private static void ToLab(float r, float g, float b, out float L, out float A, out float B)
	{
		double t = (0.4124 * (double)r + 0.3576 * (double)g + 0.1805 * (double)b) / 0.95047;
		double t2 = 0.2126 * (double)r + 0.7152 * (double)g + 0.0722 * (double)b;
		double t3 = (0.0193 * (double)r + 0.1192 * (double)g + 0.9505 * (double)b) / 1.08883;
		double num = F(t);
		double num2 = F(t2);
		double num3 = F(t3);
		L = (float)(116.0 * num2 - 16.0);
		A = (float)(500.0 * (num - num2));
		B = (float)(200.0 * (num2 - num3));
		static double F(double num4)
		{
			if (!(num4 > 0.008856))
			{
				return 7.787 * num4 + 0.13793103448275862;
			}
			return Math.Cbrt(num4);
		}
	}

	private static int[] KMeans(float[] lab, List<int> pts, int k, int n)
	{
		int[] array = new int[n];
		Array.Fill(array, -1);
		if (pts.Count == 0)
		{
			return array;
		}
		Random random = new Random(20261015);
		List<float[]> list = new List<float[]>();
		int num = pts[random.Next(pts.Count)];
		list.Add(new float[3]
		{
			lab[num * 3],
			lab[num * 3 + 1],
			lab[num * 3 + 2]
		});
		double[] array2 = new double[pts.Count];
		while (list.Count < k)
		{
			double num2 = 0.0;
			for (int i = 0; i < pts.Count; i++)
			{
				int num3 = pts[i];
				double num4 = double.MaxValue;
				foreach (float[] item in list)
				{
					double num5 = lab[num3 * 3] - item[0];
					double num6 = lab[num3 * 3 + 1] - item[1];
					double num7 = lab[num3 * 3 + 2] - item[2];
					num4 = Math.Min(num4, num5 * num5 + num6 * num6 + num7 * num7);
				}
				array2[i] = num4;
				num2 += num4;
			}
			if (num2 <= 0.0)
			{
				break;
			}
			double num8 = random.NextDouble() * num2;
			int num9 = pts[pts.Count - 1];
			for (int j = 0; j < pts.Count; j++)
			{
				num8 -= array2[j];
				if (num8 <= 0.0)
				{
					num9 = pts[j];
					break;
				}
			}
			list.Add(new float[3]
			{
				lab[num9 * 3],
				lab[num9 * 3 + 1],
				lab[num9 * 3 + 2]
			});
		}
		for (int l = 0; l < 30; l++)
		{
			bool flag = false;
			foreach (int pt in pts)
			{
				int num10 = 0;
				double num11 = double.MaxValue;
				for (int m = 0; m < list.Count; m++)
				{
					double num12 = lab[pt * 3] - list[m][0];
					double num13 = lab[pt * 3 + 1] - list[m][1];
					double num14 = lab[pt * 3 + 2] - list[m][2];
					double num15 = num12 * num12 + num13 * num13 + num14 * num14;
					if (num15 < num11)
					{
						num11 = num15;
						num10 = m;
					}
				}
				if (array[pt] != num10)
				{
					array[pt] = num10;
					flag = true;
				}
			}
			if (!flag)
			{
				break;
			}
			double[,] array3 = new double[list.Count, 3];
			int[] array4 = new int[list.Count];
			foreach (int pt2 in pts)
			{
				int num16 = array[pt2];
				array3[num16, 0] += lab[pt2 * 3];
				array3[num16, 1] += lab[pt2 * 3 + 1];
				array3[num16, 2] += lab[pt2 * 3 + 2];
				array4[num16]++;
			}
			for (int num17 = 0; num17 < list.Count; num17++)
			{
				if (array4[num17] > 0)
				{
					list[num17] = new float[3]
					{
						(float)(array3[num17, 0] / (double)array4[num17]),
						(float)(array3[num17, 1] / (double)array4[num17]),
						(float)(array3[num17, 2] / (double)array4[num17])
					};
				}
			}
		}
		return array;
	}
}
