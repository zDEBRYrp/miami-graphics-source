using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundMixer
{
	public const int MaxLayers = 6;

	public const double LengthFadeMs = 25.0;

	public static WavPcm Mix(IReadOnlyList<(WavPcm Wave, GunSoundMixLayer Layer)> layers, GunSoundMixBus? bus = null)
	{
		if (layers.Count == 0)
		{
			throw new ArgumentException("нет слоёв", "layers");
		}
		List<(WavPcm Wave, GunSoundMixLayer Layer)> list = (from l in layers.Take(6)
			select (Wave: l.Wave, Layer: l.Layer.Clamped())).ToList();
		int num = Math.Clamp((from l in list
			where !l.Wave.IsEmpty
			select l.Wave.SampleRate).DefaultIfEmpty(32000).Max(), 8000, 48000);
		bool flag = list.Any(((WavPcm Wave, GunSoundMixLayer Layer) l) => l.Layer.Solo && !l.Layer.Mute);
		int val = (int)(8.0 * (double)num);
		List<(float[], int)> list2 = new List<(float[], int)>();
		foreach (var (wavPcm, gunSoundMixLayer) in list)
		{
			if (!wavPcm.IsEmpty && !gunSoundMixLayer.Mute && (!flag || gunSoundMixLayer.Solo))
			{
				float[] array = RenderLayer(wavPcm, gunSoundMixLayer, num);
				int item = (int)Math.Round(gunSoundMixLayer.DelayMs * (double)num / 1000.0);
				if (array.Length != 0)
				{
					list2.Add((array, item));
				}
			}
		}
		int num2 = ((list2.Count != 0) ? Math.Min(val, list2.Max(((float[] X, int Offset) r) => r.Offset + r.X.Length)) : 0);
		if (num2 == 0)
		{
			return new WavPcm(num, new short[Math.Max(16, num / 100)]);
		}
		float[] array2 = new float[num2];
		foreach (var item4 in list2)
		{
			float[] item2 = item4.Item1;
			int item3 = item4.Item2;
			for (int num3 = 0; num3 < item2.Length && item3 + num3 < num2; num3++)
			{
				array2[item3 + num3] += item2[num3];
			}
		}
		GunSoundMixBus gunSoundMixBus = (bus ?? new GunSoundMixBus()).Clamped();
		if (gunSoundMixBus.Glue > 0.0)
		{
			Glue(array2, num, gunSoundMixBus.Glue / 100.0);
		}
		if (gunSoundMixBus.OutputDb != 0.0)
		{
			float num4 = (float)Math.Pow(10.0, gunSoundMixBus.OutputDb / 20.0);
			for (int num5 = 0; num5 < array2.Length; num5++)
			{
				array2[num5] *= num4;
			}
		}
		Limit(array2, num, gunSoundMixBus.CeilingDb);
		return WavPcm.FromFloat(num, array2);
	}

	public static string Fingerprint(IEnumerable<(string WaveKey, GunSoundMixLayer Layer)> layers, GunSoundMixBus? bus)
	{
		string s = string.Join(";", layers.Select(((string WaveKey, GunSoundMixLayer Layer) l) => l.WaveKey + "=" + l.Layer.Clamped().Key)) + "#" + (bus ?? new GunSoundMixBus()).Clamped().Key;
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 8).ToLowerInvariant();
	}

	internal static float[] RenderLayer(WavPcm wave, GunSoundMixLayer l, int rate)
	{
		WavPcm wavPcm = ((l.PitchSt != 0.0) ? GunSoundShotLayers.ShiftCents(wave, l.PitchSt * 100.0) : wave);
		float[] array = ((wavPcm.SampleRate == rate) ? wavPcm.ToFloat() : WavPcm.ResampleFloat(wavPcm.ToFloat(), wavPcm.SampleRate, rate));
		if (l.LengthMs > 0.0)
		{
			int num = (int)Math.Round(l.LengthMs * (double)rate / 1000.0);
			if (num < array.Length)
			{
				Array.Resize(ref array, num);
				int num2 = Math.Min(num, (int)Math.Round(25.0 * (double)rate / 1000.0));
				for (int i = 0; i < num2; i++)
				{
					array[num - num2 + i] *= (float)(0.5 * (1.0 + Math.Cos(Math.PI * ((double)i + 1.0) / (double)num2)));
				}
			}
		}
		if (l.LowCutHz > 0.0)
		{
			GunSoundEditor.Biquad(array, rate, GunSoundEditor.Kind.HighPass, l.LowCutHz, 0.707, 0.0);
			GunSoundEditor.Biquad(array, rate, GunSoundEditor.Kind.HighPass, l.LowCutHz, 0.707, 0.0);
		}
		if (l.HighCutHz > 0.0 && l.HighCutHz < (double)rate * 0.45)
		{
			GunSoundEditor.Biquad(array, rate, GunSoundEditor.Kind.LowPass, l.HighCutHz, 0.707, 0.0);
			GunSoundEditor.Biquad(array, rate, GunSoundEditor.Kind.LowPass, l.HighCutHz, 0.707, 0.0);
		}
		if (l.GainDb != 0.0)
		{
			float num3 = (float)Math.Pow(10.0, l.GainDb / 20.0);
			for (int j = 0; j < array.Length; j++)
			{
				array[j] *= num3;
			}
		}
		return array;
	}

	internal static void Glue(float[] x, int rate, double amount)
	{
		if (x.Length == 0 || amount <= 0.0)
		{
			return;
		}
		double num = -6.0 - 18.0 * amount;
		double num2 = 1.5 + 4.5 * amount;
		double num3 = Math.Exp(-1.0 / (0.005 * (double)rate));
		double num4 = Math.Exp(-1.0 / (0.12 * (double)rate));
		double num5 = Rms(x);
		double num6 = 0.0;
		for (int i = 0; i < x.Length; i++)
		{
			double num7 = (double)x[i] * (double)x[i];
			num6 = ((num7 > num6) ? (num3 * num6 + (1.0 - num3) * num7) : (num4 * num6 + (1.0 - num4) * num7));
			double num8 = 10.0 * Math.Log10(num6 + 1E-12) - num;
			if (num8 > 0.0)
			{
				x[i] *= (float)Math.Pow(10.0, (0.0 - num8) * (1.0 - 1.0 / num2) / 20.0);
			}
		}
		double num9 = Rms(x);
		if (num9 > 1E-09 && num5 > 1E-09)
		{
			float num10 = (float)Math.Min(num5 / num9, 4.0);
			for (int j = 0; j < x.Length; j++)
			{
				x[j] *= num10;
			}
		}
	}

	internal static double Rms(float[] x)
	{
		if (x.Length == 0)
		{
			return 0.0;
		}
		double num = 0.0;
		foreach (float num2 in x)
		{
			num += (double)num2 * (double)num2;
		}
		return Math.Sqrt(num / (double)x.Length);
	}

	internal static void Limit(float[] x, int rate, double ceilingDb)
	{
		float num = (float)Math.Pow(10.0, ceilingDb / 20.0);
		double num2 = Math.Exp(-1.0 / (0.06 * (double)rate));
		double num3 = 1.0;
		for (int i = 0; i < x.Length; i++)
		{
			double num4 = Math.Abs(x[i]);
			double num5 = ((num4 > (double)num) ? ((double)num / num4) : 1.0);
			num3 = ((num5 < num3) ? num5 : (num2 * num3 + (1.0 - num2) * num5));
			if (num3 > num5)
			{
				num3 = num5;
			}
			x[i] = (float)((double)x[i] * num3);
		}
	}

	internal static float Peak(float[] x)
	{
		float num = 0f;
		for (int i = 0; i < x.Length; i++)
		{
			float num2 = Math.Abs(x[i]);
			if (num2 > num)
			{
				num = num2;
			}
		}
		return num;
	}
}
