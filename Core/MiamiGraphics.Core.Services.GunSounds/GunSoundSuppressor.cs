using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundSuppressor
{
	public static WavPcm Derive(WavPcm normal, GunSoundSuppressorSettings? settings = null)
	{
		if (normal.IsEmpty)
		{
			return normal;
		}
		GunSoundSuppressorSettings gunSoundSuppressorSettings = (settings ?? new GunSoundSuppressorSettings()).Clamped();
		int sampleRate = normal.SampleRate;
		float[] array = normal.ToFloat();
		int num = Math.Min(array.Length, (int)Math.Round(gunSoundSuppressorSettings.TailMs * (double)sampleRate / 1000.0));
		if (num < array.Length)
		{
			Array.Resize(ref array, num);
			int num2 = Math.Min(num, Math.Max(1, num / 2));
			for (int i = 0; i < num2; i++)
			{
				array[num - num2 + i] *= (float)(0.5 * (1.0 + Math.Cos(Math.PI * ((double)i + 1.0) / (double)num2)));
			}
		}
		double fc = 140.0 * (0.5 + gunSoundSuppressorSettings.Strength / 100.0);
		GunSoundEditor.Biquad(array, sampleRate, GunSoundEditor.Kind.HighPass, fc, 0.707, 0.0);
		double cutoffHz = gunSoundSuppressorSettings.CutoffHz;
		if (cutoffHz < (double)sampleRate * 0.45)
		{
			GunSoundEditor.Biquad(array, sampleRate, GunSoundEditor.Kind.LowPass, cutoffHz, 0.707, 0.0);
			GunSoundEditor.Biquad(array, sampleRate, GunSoundEditor.Kind.LowPass, cutoffHz, 0.707, 0.0);
		}
		GunSoundEditor.Biquad(array, sampleRate, GunSoundEditor.Kind.Peak, 1000.0, 0.8, 3.0 * gunSoundSuppressorSettings.Strength / 100.0);
		float num3 = (float)Math.Pow(10.0, gunSoundSuppressorSettings.AttenuationDb / 20.0);
		for (int j = 0; j < array.Length; j++)
		{
			array[j] *= num3;
		}
		GunSoundMixer.Limit(array, sampleRate, -0.3);
		return WavPcm.FromFloat(sampleRate, array);
	}
}
