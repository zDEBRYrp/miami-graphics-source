using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundSfxChecks
{
	public const string Error = "error";

	public const string Warn = "warn";

	public const string Info = "info";

	public const double LouderDb = 6.0;

	public const int RetriggerMaxMs = 1500;

	public static List<GunSoundCheckIssue> Check(GunSoundSlotIndex slots, IReadOnlyDictionary<GunSoundWaveKey, WavPcm> waves, Func<GunSoundWaveKey, WavPcm?> vanilla)
	{
		List<GunSoundCheckIssue> list = new List<GunSoundCheckIssue>();
		foreach (var (gunSoundWaveKey2, wavPcm2) in waves)
		{
			string wave = gunSoundWaveKey2.ToString();
			if (!slots.ByWave.TryGetValue(gunSoundWaveKey2, out List<GunSoundSlotUse> value))
			{
				list.Add(new GunSoundCheckIssue(wave, "error", "unknown", Loc.T("gunSounds.check.unknownWave"), CanFix: false));
				continue;
			}
			if (wavPcm2.IsEmpty || wavPcm2.PeakDb < -50.0)
			{
				list.Add(new GunSoundCheckIssue(wave, "warn", "silent", Loc.T("gunSounds.check.silent"), CanFix: false));
			}
			int num = wavPcm2.Samples.Count((short s) => s >= 32700 || s <= -32700);
			if (num > Math.Max(8, wavPcm2.SampleCount / 1000))
			{
				list.Add(new GunSoundCheckIssue(wave, "warn", "clipping", Loc.T("gunSounds.check.clipping", ("count", num)), CanFix: true));
			}
			WavPcm wavPcm3 = vanilla(gunSoundWaveKey2);
			if (wavPcm3 != null && !wavPcm2.IsEmpty)
			{
				double num2 = Rms(wavPcm2, 300) - Rms(wavPcm3, 300);
				if (num2 > 6.0)
				{
					list.Add(new GunSoundCheckIssue(wave, "warn", "too_loud", Loc.T("gunSounds.check.tooLoud", ("db", num2.ToString("0.#"))), CanFix: true));
				}
				if (wavPcm2.SampleRate < wavPcm3.SampleRate)
				{
					list.Add(new GunSoundCheckIssue(wave, "info", "low_rate", Loc.T("gunSounds.check.lowRate", ("rate", wavPcm2.SampleRate), ("gameRate", wavPcm3.SampleRate)), CanFix: false));
				}
			}
			if (value.Any((GunSoundSlotUse u) => u.Part == "retrigger") && wavPcm2.DurationMs > 1500)
			{
				list.Add(new GunSoundCheckIssue(wave, "warn", "long_retrigger", Loc.T("gunSounds.check.longRetrigger", ("ms", wavPcm2.DurationMs)), CanFix: true));
			}
			List<string> list2 = value.Select((GunSoundSlotUse u) => u.Weapon).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			if (list2.Count > 1)
			{
				list.Add(new GunSoundCheckIssue(wave, "info", "shared", Loc.T("gunSounds.check.shared", ("count", list2.Count), ("guns", string.Join(", ", list2.Take(6)) + ((list2.Count > 6) ? "…" : ""))), CanFix: false));
			}
			if (value.All((GunSoundSlotUse u) => u.Category != "player"))
			{
				list.Add(new GunSoundCheckIssue(wave, "info", "others", Loc.T("gunSounds.check.otherPlayers"), CanFix: false));
			}
		}
		return list;
	}

	public static WavPcm Fix(GunSoundWaveKey key, WavPcm w, WavPcm? vanilla, IEnumerable<GunSoundCheckIssue> issues)
	{
		HashSet<string> hashSet = (from i in issues
			where i.Wave == key.ToString() && i.CanFix
			select i.Code).ToHashSet();
		if (hashSet.Contains("long_retrigger"))
		{
			w = w.Truncate(1500, 30.0);
		}
		if (hashSet.Contains("too_loud") && vanilla != null)
		{
			w = Gain(w, Rms(vanilla, 300) + 2.0 - Rms(w, 300));
		}
		if (hashSet.Contains("clipping") || w.PeakDb > -0.3)
		{
			w = w.NormalizePeak(-1.0);
		}
		return w;
	}

	private static double Rms(WavPcm w, int ms)
	{
		int num = Math.Min(w.SampleCount, (int)((double)(w.SampleRate * ms) / 1000.0));
		if (num <= 0)
		{
			return -200.0;
		}
		double num2 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)w.Samples[i] / 32768.0;
			num2 += num3 * num3;
		}
		double num4 = Math.Sqrt(num2 / (double)num);
		if (!(num4 <= 0.0))
		{
			return 20.0 * Math.Log10(num4);
		}
		return -200.0;
	}

	private static WavPcm Gain(WavPcm w, double db)
	{
		double num = Math.Pow(10.0, db / 20.0);
		short[] array = new short[w.SampleCount];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (short)Math.Clamp(Math.Round((double)w.Samples[i] * num), -32768.0, 32767.0);
		}
		return new WavPcm(w.SampleRate, array);
	}
}
