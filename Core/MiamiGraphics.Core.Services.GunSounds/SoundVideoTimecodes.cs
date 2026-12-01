using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class SoundVideoTimecodes
{
	private const int Fft = 1024;

	private const int Bands = 20;

	public static List<SoundVideoSegment> Suggest(float[] mono, int sampleRate, IReadOnlyList<SoundVideoReference>? refs = null, SoundVideoTimecodeOptions? options = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<SoundVideoSegment> list = SuggestInner(mono, sampleRate, refs, options);
		if (options == null && sampleRate >= 1000 && sampleRate <= 192000)
		{
			SoundWearShadow.Timecodes(mono, sampleRate, refs, list, stopwatch.ElapsedMilliseconds);
		}
		return list;
	}

	private static List<SoundVideoSegment> SuggestInner(float[] mono, int sampleRate, IReadOnlyList<SoundVideoReference>? refs, SoundVideoTimecodeOptions? options)
	{
		SoundVideoTimecodeOptions o = options ?? new SoundVideoTimecodeOptions();
		if (mono.Length == 0 || sampleRate <= 0)
		{
			return new List<SoundVideoSegment>();
		}
		float[] x = ((sampleRate == o.WorkRate) ? mono : WavPcm.ResampleFloat(mono, sampleRate, o.WorkRate));
		int rate = o.WorkRate;
		var (list, energy, num) = DetectOnsets(x, rate, o);
		if (list.Count == 0)
		{
			return new List<SoundVideoSegment>();
		}
		int hop = rate / 200;
		List<List<int>> list2 = new List<List<int>>();
		using (List<int>.Enumerator enumerator = list.GetEnumerator())
		{
			int current;
			for (; enumerator.MoveNext(); list2[list2.Count - 1].Add(current))
			{
				current = enumerator.Current;
				if (list2.Count != 0)
				{
					List<int> list3 = list2[list2.Count - 1];
					if (!((double)(current - list3[list3.Count - 1]) > o.BurstGapSec * (double)rate))
					{
						continue;
					}
				}
				list2.Add(new List<int>());
			}
		}
		list2.RemoveAll((List<int> b) => (double)(b[b.Count - 1] - b[0]) > o.MaxBurstSec * (double)rate);
		if (list2.Count == 0)
		{
			return new List<SoundVideoSegment>();
		}
		List<(List<List<int>>, float[])> list4 = new List<(List<List<int>>, float[])>();
		foreach (List<int> item4 in list2)
		{
			float[] array = MeanSignature(x, item4, rate);
			bool flag = false;
			if (list4.Count > 0)
			{
				int num2 = item4[0];
				List<List<int>> item = list4[list4.Count - 1].Item1;
				List<int> list5 = item[item.Count - 1];
				double num3 = (double)(num2 - list5[list5.Count - 1]) / (double)rate;
				double num4 = Cosine(array, list4[list4.Count - 1].Item2);
				flag = SameFireKind(list4[list4.Count - 1].Item1, item4, rate) && ((num3 < o.SwitchGapSec) ? (num4 >= o.OtherGunSimilarity) : (num4 >= o.SameGunSimilarity));
			}
			if (flag)
			{
				list4[list4.Count - 1].Item1.Add(item4);
				List<int> shots = list4[list4.Count - 1].Item1.SelectMany((List<int> z) => z).ToList();
				list4[list4.Count - 1] = (list4[list4.Count - 1].Item1, MeanSignature(x, shots, rate));
			}
			else
			{
				list4.Add((new List<List<int>> { item4 }, array));
			}
		}
		List<SoundVideoSegment> list6 = new List<SoundVideoSegment>();
		foreach (var item5 in list4)
		{
			List<List<int>> item2 = item5.Item1;
			float[] item3 = item5.Item2;
			List<int> list7 = item2.SelectMany((List<int> z) => z).ToList();
			double num5 = list7.Max((int s) => energy[Math.Min(energy.Length - 1, s / hop)]);
			if (list7.Count >= 2 || !(num5 < num - o.SingleShotMaxBelowLoudestDb))
			{
				SoundVideoSegment soundVideoSegment = new SoundVideoSegment
				{
					StartSec = Math.Round((double)list7[0] / (double)rate, 2)
				};
				soundVideoSegment.EndSec = Math.Round((double)list7[list7.Count - 1] / (double)rate, 2);
				soundVideoSegment.Shots = list7.Count;
				soundVideoSegment.MedianIntervalMs = MedianIntervalMs(item2, rate);
				soundVideoSegment.Signature = item3;
				soundVideoSegment.PeakDb = num5;
				SoundVideoSegment soundVideoSegment2 = soundVideoSegment;
				soundVideoSegment2.TimecodeSec = Math.Max(0.0, Math.Floor(soundVideoSegment2.StartSec - o.LeadSec));
				list6.Add(soundVideoSegment2);
			}
		}
		if (refs != null && refs.Count > 0)
		{
			Match(list6, refs, rate);
			list6.RemoveAll((SoundVideoSegment s) => s.Candidates.Count > 0 && s.Candidates[0].Score < o.MinMatchScore);
		}
		for (int num6 = list6.Count - 1; num6 > 0; num6--)
		{
			SoundVideoSegment soundVideoSegment3 = list6[num6 - 1];
			SoundVideoSegment soundVideoSegment4 = list6[num6];
			if (soundVideoSegment3.WeaponKey != null && !(soundVideoSegment3.WeaponKey != soundVideoSegment4.WeaponKey) && !(soundVideoSegment3.Mode != soundVideoSegment4.Mode))
			{
				soundVideoSegment3.EndSec = soundVideoSegment4.EndSec;
				soundVideoSegment3.Shots += soundVideoSegment4.Shots;
				soundVideoSegment3.Score = Math.Max(soundVideoSegment3.Score, soundVideoSegment4.Score);
				list6.RemoveAt(num6);
			}
		}
		if (list6.Count > o.MaxSegments)
		{
			list6 = (from s in list6.OrderByDescending((SoundVideoSegment s) => s.Shots).Take(o.MaxSegments)
				orderby s.StartSec
				select s).ToList();
		}
		return list6;
	}

	internal static (List<int> Onsets, float[] Energy, double Loudest) DetectOnsets(float[] x, int rate, SoundVideoTimecodeOptions o)
	{
		int num = rate / 200;
		int num2 = num * 2;
		int num3 = Math.Max(0, (x.Length - num2) / num + 1);
		float[] array = new float[num3];
		float num4 = 0f;
		for (int i = 0; i < num3; i++)
		{
			double num5 = 0.0;
			int num6 = i * num;
			for (int j = 0; j < num2; j++)
			{
				float num7 = x[num6 + j];
				float num8 = num7 - 0.95f * ((j == 0 && num6 > 0) ? x[num6 - 1] : num4);
				num4 = num7;
				num5 += (double)(num8 * num8);
			}
			array[i] = (float)(10.0 * Math.Log10(num5 / (double)num2 + 1E-12));
		}
		if (num3 == 0)
		{
			return (Onsets: new List<int>(), Energy: array, Loudest: -120.0);
		}
		float[] array2 = (float[])array.Clone();
		Array.Sort(array2);
		double num9 = array2[(int)Math.Min(array2.Length - 1, (double)array2.Length * 0.998)];
		double num10 = num9 - o.BelowLoudestDb;
		int num11 = (num3 + 100 - 1) / 100;
		float[] array3 = new float[num11];
		List<float> list = new List<float>(700);
		for (int k = 0; k < num11; k++)
		{
			list.Clear();
			for (int l = Math.Max(0, (k - 3) * 100); l < Math.Min(num3, (k + 4) * 100); l++)
			{
				list.Add(array[l]);
			}
			list.Sort();
			array3[k] = list[(int)((double)list.Count * 0.3)];
		}
		List<int> list2 = new List<int>();
		int num12 = (int)Math.Ceiling(o.MinIntervalMs / 5.0);
		int num13 = -num12;
		for (int m = 6; m < num3; m++)
		{
			if (!((double)array[m] < num10) && !((double)array[m] < (double)array3[m / 100] + o.AboveBackgroundDb))
			{
				float num14 = float.MaxValue;
				for (int n = m - 6; n < m; n++)
				{
					num14 = Math.Min(num14, array[n]);
				}
				if (!((double)(array[m] - num14) < o.RiseDb) && m - num13 >= num12)
				{
					list2.Add(m * num);
					num13 = m;
				}
			}
		}
		return (Onsets: list2, Energy: array, Loudest: num9);
	}

	private static bool SameFireKind(List<List<int>> segBursts, List<int> burst, int rate)
	{
		bool flag = segBursts.Any(Auto);
		bool flag2 = Auto(burst);
		bool flag3 = segBursts.All((List<int> b) => b.Count <= 2 || MedianGap(b, rate) > 350.0);
		bool flag4 = burst.Count <= 2 || MedianGap(burst, rate) > 350.0;
		if (!(flag & flag4) || burst.Count < 3)
		{
			if (flag2 & flag3)
			{
				return segBursts.Sum((List<int> z) => z.Count) < 3;
			}
			return true;
		}
		return false;
		bool Auto(List<int> b)
		{
			if (b.Count >= 4)
			{
				return MedianGap(b, rate) < 250.0;
			}
			return false;
		}
	}

	private static double MedianGap(List<int> b, int rate)
	{
		if (b.Count < 2)
		{
			return double.PositiveInfinity;
		}
		List<double> list = new List<double>(b.Count - 1);
		for (int i = 1; i < b.Count; i++)
		{
			list.Add((double)(b[i] - b[i - 1]) * 1000.0 / (double)rate);
		}
		list.Sort();
		return list[list.Count / 2];
	}

	private static int MedianIntervalMs(List<List<int>> bursts, int rate)
	{
		List<double> list = new List<double>();
		foreach (List<int> burst in bursts)
		{
			for (int i = 1; i < burst.Count; i++)
			{
				list.Add((double)(burst[i] - burst[i - 1]) * 1000.0 / (double)rate);
			}
		}
		if (list.Count == 0)
		{
			return 0;
		}
		list.Sort();
		return (int)Math.Round(list[list.Count / 2]);
	}

	private static void Match(List<SoundVideoSegment> segs, IReadOnlyList<SoundVideoReference> refs, int rate)
	{
		List<(SoundVideoReference, float[])> list = new List<(SoundVideoReference, float[])>();
		foreach (SoundVideoReference @ref in refs)
		{
			if (@ref.Wave.Length != 0)
			{
				float[] array = ((@ref.SampleRate == rate) ? @ref.Wave : WavPcm.ResampleFloat(@ref.Wave, @ref.SampleRate, rate));
				list.Add((@ref, Signature(array, FirstLoud(array), rate)));
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		foreach (SoundVideoSegment s in segs)
		{
			bool segAuto = s.MedianIntervalMs > 0 && s.MedianIntervalMs < 250 && s.Shots >= 4;
			s.Candidates = (from c in list.Select(((SoundVideoReference R, float[] Sig) rs) =>
				{
					double num = Cosine(s.Signature, rs.Sig);
					if (segAuto && !rs.R.IsAuto)
					{
						num -= 0.08;
					}
					if (!segAuto && s.Shots >= 4 && rs.R.IsAuto && rs.R.FireRateMs > 0 && rs.R.FireRateMs < 150)
					{
						num -= 0.03;
					}
					if (segAuto && rs.R.IsAuto && rs.R.FireRateMs > 0 && (double)Math.Abs(s.MedianIntervalMs - rs.R.FireRateMs) <= 0.2 * (double)rs.R.FireRateMs)
					{
						num += 0.04;
					}
					return new SoundVideoCandidate(rs.R.WeaponKey, rs.R.Mode, Math.Round(num, 3));
				})
				orderby c.Score descending
				select c).Take(3).ToList();
		}
		HashSet<(string, string)> used = new HashSet<(string, string)>();
		foreach (SoundVideoSegment item in from z in segs
			where z.Candidates.Count > 0
			orderby z.Candidates[0].Score descending
			select z)
		{
			SoundVideoCandidate best = item.Candidates[0];
			SoundVideoCandidate soundVideoCandidate = item.Candidates.FirstOrDefault((SoundVideoCandidate c) => c.Score >= best.Score - 0.03 && !used.Contains((c.WeaponKey, c.Mode))) ?? best;
			used.Add((soundVideoCandidate.WeaponKey, soundVideoCandidate.Mode));
			item.WeaponKey = soundVideoCandidate.WeaponKey;
			item.Mode = soundVideoCandidate.Mode;
			item.Score = soundVideoCandidate.Score;
		}
	}

	private static int FirstLoud(float[] w)
	{
		float num = 0f;
		foreach (float value in w)
		{
			num = Math.Max(num, Math.Abs(value));
		}
		float num2 = num * 0.03f;
		for (int j = 0; j < w.Length; j++)
		{
			if (Math.Abs(w[j]) >= num2)
			{
				return j;
			}
		}
		return 0;
	}

	private static float[] MeanSignature(float[] x, List<int> shots, int rate)
	{
		double[] array = new double[20];
		int num = 0;
		foreach (int item in shots.Take(16))
		{
			float[] array2 = Signature(x, item, rate);
			for (int i = 0; i < 20; i++)
			{
				array[i] += array2[i];
			}
			num++;
		}
		float[] array3 = new float[20];
		for (int j = 0; j < 20; j++)
		{
			array3[j] = (float)(array[j] / (double)Math.Max(1, num));
		}
		return array3;
	}

	internal static float[] Signature(float[] x, int at, int rate)
	{
		int num = Math.Max(0, at - rate / 200);
		double[] array = new double[1024];
		double[] array2 = new double[1024];
		for (int i = 0; i < 1024; i++)
		{
			int num2 = num + i;
			double num3 = 0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / 1023.0);
			array[i] = ((num2 < x.Length) ? ((double)x[num2] * num3) : 0.0);
		}
		FftInPlace(array, array2);
		float[] array3 = new float[20];
		double num4 = (double)rate / 1024.0;
		for (int j = 0; j < 20; j++)
		{
			double num5 = 150.0 * Math.Pow(50.0, (double)j / 20.0);
			double num6 = 150.0 * Math.Pow(50.0, (double)(j + 1) / 20.0);
			int num7 = Math.Max(1, (int)Math.Floor(num5 / num4));
			int num8 = Math.Max(num7 + 1, (int)Math.Ceiling(num6 / num4));
			double num9 = 0.0;
			for (int k = num7; k < num8 && k < 512; k++)
			{
				num9 += array[k] * array[k] + array2[k] * array2[k];
			}
			array3[j] = (float)(10.0 * Math.Log10(num9 / (double)(num8 - num7) + 1E-14));
		}
		float num10 = array3.Average();
		for (int l = 0; l < 20; l++)
		{
			array3[l] -= num10;
		}
		return array3;
	}

	internal static double Cosine(float[] a, float[] b)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
		{
			num += (double)(a[i] * b[i]);
			num2 += (double)(a[i] * a[i]);
			num3 += (double)(b[i] * b[i]);
		}
		if (!(num2 <= 0.0) && !(num3 <= 0.0))
		{
			return num / Math.Sqrt(num2 * num3);
		}
		return 0.0;
	}

	private static void FftInPlace(double[] re, double[] im)
	{
		int num = re.Length;
		int i = 1;
		int num2 = 0;
		for (; i < num; i++)
		{
			int num3 = num >> 1;
			while ((num2 & num3) != 0)
			{
				num2 ^= num3;
				num3 >>= 1;
			}
			num2 ^= num3;
			if (i < num2)
			{
				ref double reference = ref re[i];
				ref double reference2 = ref re[num2];
				double num4 = re[num2];
				double num5 = re[i];
				reference = num4;
				reference2 = num5;
				reference = ref im[i];
				ref double reference3 = ref im[num2];
				num5 = im[num2];
				num4 = im[i];
				reference = num5;
				reference3 = num4;
			}
		}
		for (int num6 = 2; num6 <= num; num6 <<= 1)
		{
			double num7 = Math.PI * -2.0 / (double)num6;
			double num8 = Math.Cos(num7);
			double num9 = Math.Sin(num7);
			for (int j = 0; j < num; j += num6)
			{
				double num10 = 1.0;
				double num11 = 0.0;
				for (int k = 0; k < num6 / 2; k++)
				{
					int num12 = j + k;
					int num13 = j + k + num6 / 2;
					double num14 = re[num13] * num10 - im[num13] * num11;
					double num15 = re[num13] * num11 + im[num13] * num10;
					re[num13] = re[num12] - num14;
					im[num13] = im[num12] - num15;
					re[num12] += num14;
					im[num12] += num15;
					double num16 = num10 * num8 - num11 * num9;
					num11 = num10 * num9 + num11 * num8;
					num10 = num16;
				}
			}
		}
	}

	public static string FormatTime(double sec)
	{
		TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Max(0.0, Math.Floor(sec)));
		if (timeSpan.TotalHours >= 1.0)
		{
			return $"{(int)timeSpan.TotalHours}:{timeSpan.Minutes:00}:{timeSpan.Seconds:00}";
		}
		return $"{(int)timeSpan.TotalMinutes}:{timeSpan.Seconds:00}";
	}
}
