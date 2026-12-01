using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundEditor
{
	internal enum Kind
	{
		LowPass,
		HighPass,
		LowShelf,
		HighShelf,
		Peak
	}

	public static WavPcm Apply(WavPcm src, GunSoundEdit? edit)
	{
		if (edit == null || src.IsEmpty)
		{
			return src;
		}
		GunSoundEdit gunSoundEdit = edit.Clamped();
		if (gunSoundEdit.IsNeutral)
		{
			return src;
		}
		int sampleRate = src.SampleRate;
		int value = (int)Math.Round(gunSoundEdit.TrimStartMs * (double)sampleRate / 1000.0);
		int value2 = ((gunSoundEdit.TrimEndMs > 0.0) ? ((int)Math.Round(gunSoundEdit.TrimEndMs * (double)sampleRate / 1000.0)) : src.SampleCount);
		value = Math.Clamp(value, 0, src.SampleCount);
		value2 = Math.Clamp(value2, value, src.SampleCount);
		if (value2 - value < sampleRate / 200)
		{
			value2 = Math.Min(src.SampleCount, value + sampleRate / 200);
		}
		WavPcm wavPcm = ((value == 0 && value2 == src.SampleCount) ? src : new WavPcm(sampleRate, src.Samples[value..value2]));
		if (gunSoundEdit.PitchSt != 0.0)
		{
			wavPcm = GunSoundShotLayers.ShiftCents(wavPcm, gunSoundEdit.PitchSt * 100.0);
		}
		float[] array = wavPcm.ToFloat();
		if (gunSoundEdit.LowDb != 0.0)
		{
			Biquad(array, sampleRate, Kind.LowShelf, 150.0, 0.707, gunSoundEdit.LowDb);
		}
		if (gunSoundEdit.MidDb != 0.0)
		{
			Biquad(array, sampleRate, Kind.Peak, 1500.0, 0.9, gunSoundEdit.MidDb);
		}
		if (gunSoundEdit.HighDb != 0.0)
		{
			Biquad(array, sampleRate, Kind.HighShelf, 5000.0, 0.707, gunSoundEdit.HighDb);
		}
		if (gunSoundEdit.LowCutHz > 0.0)
		{
			Biquad(array, sampleRate, Kind.HighPass, gunSoundEdit.LowCutHz, 0.707, 0.0);
			Biquad(array, sampleRate, Kind.HighPass, gunSoundEdit.LowCutHz, 0.707, 0.0);
		}
		if (gunSoundEdit.HighCutHz > 0.0 && gunSoundEdit.HighCutHz < (double)sampleRate * 0.45)
		{
			Biquad(array, sampleRate, Kind.LowPass, gunSoundEdit.HighCutHz, 0.707, 0.0);
			Biquad(array, sampleRate, Kind.LowPass, gunSoundEdit.HighCutHz, 0.707, 0.0);
		}
		if (gunSoundEdit.Punch > 0.0)
		{
			Punch(array, sampleRate, gunSoundEdit.Punch / 100.0);
		}
		if (gunSoundEdit.Drive > 0.0)
		{
			Drive(array, gunSoundEdit.Drive / 100.0);
		}
		if (gunSoundEdit.Comp > 0.0)
		{
			GunSoundMixer.Glue(array, sampleRate, gunSoundEdit.Comp / 100.0);
		}
		if (gunSoundEdit.Room > 0.0)
		{
			array = Room(array, sampleRate, gunSoundEdit.Room / 100.0, (gunSoundEdit.RoomSize > 0.0) ? gunSoundEdit.RoomSize : 1.2);
		}
		if (gunSoundEdit.VolumeDb != 0.0)
		{
			float num = (float)Math.Pow(10.0, gunSoundEdit.VolumeDb / 20.0);
			for (int i = 0; i < array.Length; i++)
			{
				array[i] *= num;
			}
		}
		int num2 = Math.Min(array.Length, (int)Math.Round(gunSoundEdit.FadeInMs * (double)sampleRate / 1000.0));
		for (int j = 0; j < num2; j++)
		{
			array[j] *= (float)j / (float)num2;
		}
		int num3 = Math.Min(array.Length, (int)Math.Round(gunSoundEdit.FadeOutMs * (double)sampleRate / 1000.0));
		for (int k = 0; k < num3; k++)
		{
			double num4 = (double)k / (double)num3;
			array[array.Length - 1 - k] *= (float)(0.5 - 0.5 * Math.Cos(Math.PI * num4));
		}
		float num5 = 0f;
		float[] array2 = array;
		for (int l = 0; l < array2.Length; l++)
		{
			float num6 = Math.Abs(array2[l]);
			if (num6 > num5)
			{
				num5 = num6;
			}
		}
		if (num5 > 0.966f)
		{
			float num7 = 0.966f / num5;
			for (int m = 0; m < array.Length; m++)
			{
				array[m] *= num7;
			}
		}
		return WavPcm.FromFloat(sampleRate, array);
	}

	private static void Punch(float[] x, int rate, double amount)
	{
		double num = Coef(rate, 0.5);
		double num2 = Coef(rate, 25.0);
		double num3 = Coef(rate, 20.0);
		double num4 = Coef(rate, 160.0);
		double num5 = 0.0;
		double num6 = 0.0;
		for (int i = 0; i < x.Length; i++)
		{
			double num7 = Math.Abs(x[i]);
			num5 = ((num7 > num5) ? (num * num5 + (1.0 - num) * num7) : (num2 * num5 + (1.0 - num2) * num7));
			num6 = ((num7 > num6) ? (num3 * num6 + (1.0 - num3) * num7) : (num4 * num6 + (1.0 - num4) * num7));
			if (!(num5 < 1E-06) && !(num6 < 1E-06))
			{
				double num8 = Math.Clamp(amount * 20.0 * Math.Log10(num5 / num6), -12.0, 12.0);
				x[i] *= (float)Math.Pow(10.0, num8 / 20.0);
			}
		}
	}

	internal static float[] Room(float[] x, int rate, double wet, double seconds)
	{
		int num = rate * 12 / 1000;
		int num2 = (int)(seconds * (double)rate);
		int num3 = (int)Math.Min((long)x.Length + (long)num + num2, (long)(8.0 * (double)rate));
		if (num3 <= x.Length)
		{
			num3 = x.Length;
		}
		float[] array = new float[num3];
		float num4 = (float)(1.0 - 0.45 * wet);
		for (int i = 0; i < x.Length; i++)
		{
			array[i] = x[i] * num4;
		}
		int num5 = Math.Max(Math.Max(1, rate / 1000), num2 / 1500);
		int num6 = Math.Max(1, num2 / num5);
		uint num7 = 2654435769u;
		double num8 = 0.9 * wet / Math.Sqrt((double)num6 / 6.0);
		for (int j = 0; j < num6; j++)
		{
			num7 ^= num7 << 13;
			num7 ^= num7 >> 17;
			num7 ^= num7 << 5;
			double num9 = (double)num7 / 4294967295.0 * 2.0 - 1.0;
			double num10 = Math.Pow(10.0, -3.0 * (double)j / (double)num6);
			float num11 = (float)(num9 * num10 * num8);
			int num12 = num + j * num5;
			if (num12 >= num3)
			{
				break;
			}
			int num13 = Math.Min(x.Length, num3 - num12);
			for (int k = 0; k < num13; k++)
			{
				array[num12 + k] += x[k] * num11;
			}
		}
		return array;
	}

	private static double Coef(int rate, double ms)
	{
		return Math.Exp(-1.0 / Math.Max(1.0, ms * (double)rate / 1000.0));
	}

	private static void Drive(float[] x, double amount)
	{
		double num = 1.0 + amount * 9.0;
		double num2 = 1.0 / Math.Tanh(num);
		for (int i = 0; i < x.Length; i++)
		{
			x[i] = (float)((1.0 - amount) * (double)x[i] + amount * Math.Tanh(num * (double)x[i]) * num2);
		}
	}

	internal static void Biquad(float[] x, int rate, Kind kind, double fc, double q, double gainDb)
	{
		fc = Math.Clamp(fc, 10.0, (double)rate * 0.45);
		double num = Math.Pow(10.0, gainDb / 40.0);
		double num2 = Math.PI * 2.0 * fc / (double)rate;
		double num3 = Math.Cos(num2);
		double num4 = Math.Sin(num2) / (2.0 * q);
		double num9;
		double num6;
		double num7;
		double num8;
		double num10;
		double num11;
		switch (kind)
		{
		case Kind.LowPass:
			num6 = (1.0 - num3) / 2.0;
			num7 = 1.0 - num3;
			num8 = num6;
			num9 = 1.0 + num4;
			num10 = -2.0 * num3;
			num11 = 1.0 - num4;
			break;
		case Kind.HighPass:
			num6 = (1.0 + num3) / 2.0;
			num7 = 0.0 - (1.0 + num3);
			num8 = num6;
			num9 = 1.0 + num4;
			num10 = -2.0 * num3;
			num11 = 1.0 - num4;
			break;
		case Kind.Peak:
			num6 = 1.0 + num4 * num;
			num7 = -2.0 * num3;
			num8 = 1.0 - num4 * num;
			num9 = 1.0 + num4 / num;
			num10 = -2.0 * num3;
			num11 = 1.0 - num4 / num;
			break;
		case Kind.LowShelf:
		{
			double num12 = 2.0 * Math.Sqrt(num) * num4;
			num6 = num * (num + 1.0 - (num - 1.0) * num3 + num12);
			num7 = 2.0 * num * (num - 1.0 - (num + 1.0) * num3);
			num8 = num * (num + 1.0 - (num - 1.0) * num3 - num12);
			num9 = num + 1.0 + (num - 1.0) * num3 + num12;
			num10 = -2.0 * (num - 1.0 + (num + 1.0) * num3);
			num11 = num + 1.0 + (num - 1.0) * num3 - num12;
			break;
		}
		default:
		{
			double num5 = 2.0 * Math.Sqrt(num) * num4;
			num6 = num * (num + 1.0 + (num - 1.0) * num3 + num5);
			num7 = -2.0 * num * (num - 1.0 + (num + 1.0) * num3);
			num8 = num * (num + 1.0 + (num - 1.0) * num3 - num5);
			num9 = num + 1.0 - (num - 1.0) * num3 + num5;
			num10 = 2.0 * (num - 1.0 - (num + 1.0) * num3);
			num11 = num + 1.0 - (num - 1.0) * num3 - num5;
			break;
		}
		}
		num6 /= num9;
		num7 /= num9;
		num8 /= num9;
		num10 /= num9;
		num11 /= num9;
		double num13 = 0.0;
		double num14 = 0.0;
		double num15 = 0.0;
		double num16 = 0.0;
		for (int i = 0; i < x.Length; i++)
		{
			double num17 = x[i];
			double num18 = num6 * num17 + num7 * num13 + num8 * num14 - num10 * num15 - num11 * num16;
			num14 = num13;
			num13 = num17;
			num16 = num15;
			num15 = num18;
			x[i] = (float)num18;
		}
	}
}
