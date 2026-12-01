using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;
using SharpDX;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundRenderer
{
	public const int DefaultMixRate = 32000;

	public const double MaxSeconds = 8.0;

	private IReadOnlyDictionary<GunSoundWaveKey, WavPcm>? _waveOverrides;

	private readonly IReadOnlyDictionary<string, Func<byte[]?>>? _overrides;

	private readonly Dictionary<string, AwcFile?> _awc = new Dictionary<string, AwcFile>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<(string, uint), GunSoundLeafWave?> _leaf = new Dictionary<(string, uint), GunSoundLeafWave>();

	private readonly Dictionary<(string, uint), float[]?> _leafMix = new Dictionary<(string, uint), float[]>();

	private Random? _rng;

	private (int Count, int Step)? _burst;

	private readonly Dictionary<uint, int> _lastPick = new Dictionary<uint, int>();

	private double _catDb;

	private const uint CurveConstantOne = 3454258691u;

	private const uint CurveEqualPowerRise = 1011033664u;

	private const uint CurveEqualPowerFall = 674992661u;

	private const uint CurveSineRise = 738131230u;

	private const uint CurveSineFall = 3454585342u;

	private const uint CurveSCurve = 2464927005u;

	private const uint CurveExpRise = 187632895u;

	private const uint CurveExpFall = 2437949399u;

	public GunSoundGameIndex Index { get; }

	public int MixRate { get; }

	public bool RetriggerReleaseTail { get; init; } = true;

	public IReadOnlyDictionary<GunSoundWaveKey, WavPcm>? WaveOverrides
	{
		get
		{
			return _waveOverrides;
		}
		set
		{
			_waveOverrides = value;
			_leafMix.Clear();
		}
	}

	public List<string> Warnings { get; } = new List<string>();

	internal bool HasContainerOverrides
	{
		get
		{
			IReadOnlyDictionary<string, Func<byte[]>> overrides = _overrides;
			if (overrides != null)
			{
				return overrides.Count > 0;
			}
			return false;
		}
	}

	internal GunSoundBankSpec? BankSpec { get; }

	public GunSoundRenderer(GunSoundGameIndex index, IReadOnlyDictionary<string, Func<byte[]?>>? containerOverrides = null, int mixRate = 32000)
	{
		Index = index ?? throw new ArgumentNullException("index");
		if (mixRate < 8000 || mixRate > 192000)
		{
			throw new ArgumentOutOfRangeException("mixRate");
		}
		MixRate = mixRate;
		_overrides = ((containerOverrides == null) ? null : new Dictionary<string, Func<byte[]>>(containerOverrides, StringComparer.OrdinalIgnoreCase));
		BankSpec = GunSoundBankSpec.Of(containerOverrides);
		GunSoundKeys.Ensure();
	}

	public static string[] ModeFields(string mode, bool isAuto = false)
	{
		if (!(mode == "normal"))
		{
			if (mode == "suppressed")
			{
				return new string[1] { "SuppressedFireSound" };
			}
			throw new ArgumentException("Режим: normal или suppressed, а не " + mode, "mode");
		}
		return (!isAuto) ? new string[2] { "FireSound", "AutoSound" } : new string[2] { "AutoSound", "FireSound" };
	}

	public WavPcm? RenderStandard(string weaponKey, string mode, GunSoundTargets? targets = null)
	{
		(GunSoundWeaponTarget t, Dat151WeaponSettings? live) tuple = Target(weaponKey, targets);
		GunSoundWeaponTarget item = tuple.t;
		Dat151WeaponSettings item2 = tuple.live;
		string[] array = ModeFields(mode, item.IsAuto);
		foreach (string text in array)
		{
			uint num = ((item2 != null) ? FieldOf(item2, text) : item.Field(text));
			if (num != 0 && num != 3817852694u)
			{
				WavPcm wavPcm = Render(num);
				if (wavPcm != null && wavPcm.PeakDb > -60.0)
				{
					return wavPcm;
				}
			}
		}
		return null;
	}

	public static string[] TailFieldsFor(string mode)
	{
		if (mode == "suppressed")
		{
			return new string[1] { "SuppressedEchoSound" };
		}
		return new string[2] { "EchoSound", "ReportSound" };
	}

	public WavPcm? RenderStandardBurst(string weaponKey, string mode, int count, bool tail = true, GunSoundTargets? targets = null)
	{
		(GunSoundWeaponTarget t, Dat151WeaponSettings? live) tuple = Target(weaponKey, targets);
		GunSoundWeaponTarget item = tuple.t;
		Dat151WeaponSettings item2 = tuple.live;
		double num = ((item.AudioIntervalMs > 0) ? item.AudioIntervalMs : 150);
		int seed = (int)GunSoundGameIndex.Hash(weaponKey + "/" + mode);
		float[] array = null;
		string[] array2 = ModeFields(mode, item.IsAuto);
		foreach (string text in array2)
		{
			uint num2 = ((item2 != null) ? FieldOf(item2, text) : item.Field(text));
			if (num2 != 0 && num2 != 3817852694u)
			{
				float[] array3 = RenderBurstMix(num2, count, num, seed);
				if (array3 != null && Peak(array3) > 0.001f)
				{
					array = array3;
					break;
				}
			}
		}
		if (array == null)
		{
			return null;
		}
		if (tail)
		{
			array = SumAt(array, RenderTailMix(item, item2, mode, count, num, seed), 0);
		}
		return Finish(array, 8.0 + (double)count * num / 1000.0);
	}

	public WavPcm? RenderCustomBurst(string weaponKey, string mode, WavPcm wave, int count, bool tail, GunSoundTargets? targets = null)
	{
		if (wave.IsEmpty)
		{
			return null;
		}
		(GunSoundWeaponTarget t, Dat151WeaponSettings? live) tuple = Target(weaponKey, targets);
		GunSoundWeaponTarget item = tuple.t;
		Dat151WeaponSettings item2 = tuple.live;
		double num = ((item.AudioIntervalMs > 0) ? item.AudioIntervalMs : 150);
		count = Math.Clamp(count, 1, 60);
		int step = Math.Max(1, (int)Math.Round(Math.Max(20.0, num) * (double)MixRate / 1000.0));
		float[] array = WavPcm.ResampleFloat(wave.ToFloat(), wave.SampleRate, MixRate);
		double num2 = 0.0;
		string[] array2 = ModeFields(mode, item.IsAuto);
		foreach (string text in array2)
		{
			uint num3 = ((item2 != null) ? FieldOf(item2, text) : item.Field(text));
			if (num3 != 0 && num3 != 3817852694u)
			{
				if (Index.Sounds.TryGetValue(num3, out var value) && value.Data is Dat54Sound { Header: not null } dat54Sound)
				{
					num2 = (double)dat54Sound.Header.Volume / 100.0 + Index.CategoryVolumeDb(dat54Sound.Header.Category.Hash);
				}
				break;
			}
		}
		float num4 = (float)Math.Pow(10.0, num2 / 20.0);
		if (num4 != 1f)
		{
			for (int j = 0; j < array.Length; j++)
			{
				array[j] *= num4;
			}
		}
		float[] array3 = null;
		Random rng = new Random((int)GunSoundGameIndex.Hash(weaponKey + "/" + mode + "/jitter"));
		for (int k = 0; k < count; k++)
		{
			array3 = SumAt(array3, array, ShotOffset(k, step, rng));
		}
		if (tail)
		{
			array3 = SumAt(array3, RenderTailMix(item, item2, mode, count, num, (int)GunSoundGameIndex.Hash(weaponKey + "/" + mode)), 0);
		}
		return Finish(array3, 8.0 + (double)count * num / 1000.0);
	}

	public static WavPcm? RenderCopies(WavPcm wave, int count, double intervalMs, int seed = 1, int mixRate = 32000)
	{
		if (wave.IsEmpty)
		{
			return null;
		}
		count = Math.Clamp(count, 1, 60);
		int num = Math.Max(1, (int)Math.Round(Math.Max(20.0, intervalMs) * (double)mixRate / 1000.0));
		float[] b = WavPcm.ResampleFloat(wave.ToFloat(), wave.SampleRate, mixRate);
		Random random = new Random(seed);
		float[] array = null;
		for (int i = 0; i < count; i++)
		{
			int offset = ((i != 0) ? Math.Max(0, i * num + (int)Math.Round((random.NextDouble() * 2.0 - 1.0) * 0.008 * (double)mixRate)) : 0);
			array = SumAt(array, b, offset);
		}
		if (array == null)
		{
			return null;
		}
		float num2 = 0f;
		float[] array2 = array;
		for (int j = 0; j < array2.Length; j++)
		{
			float num3 = Math.Abs(array2[j]);
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		if (num2 > 1f)
		{
			for (int k = 0; k < array.Length; k++)
			{
				array[k] /= num2;
			}
		}
		return WavPcm.FromFloat(mixRate, array);
	}

	private (GunSoundWeaponTarget t, Dat151WeaponSettings? live) Target(string weaponKey, GunSoundTargets? targets)
	{
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		GunSoundWeaponTarget gunSoundWeaponTarget = targets.TryGet(weaponKey) ?? throw new KeyNotFoundException("Нет ствола в целях: " + weaponKey);
		return (t: gunSoundWeaponTarget, live: Index.GetWeaponSettings(gunSoundWeaponTarget.SettingsHashValue));
	}

	private float[]? RenderTailMix(GunSoundWeaponTarget t, Dat151WeaponSettings? live, string mode, int count, double interval, int seed)
	{
		float[] array = null;
		int num = 0;
		string[] array2 = TailFieldsFor(mode);
		foreach (string text in array2)
		{
			uint num2 = ((live != null) ? FieldOf(live, text) : t.Field(text));
			num++;
			if (num2 != 0 && num2 != 3817852694u)
			{
				array = SumAt(array, RenderBurstMix(num2, count, interval, seed + 7919 * num), 0);
			}
		}
		return array;
	}

	private static double Energy(float[] x)
	{
		double num = 0.0;
		foreach (float num2 in x)
		{
			num += (double)num2 * (double)num2;
		}
		return num;
	}

	private static float Peak(float[] x)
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

	public static byte[]? RenderStandardPreviewWav(string gtaRoot, string weaponKey, string mode, Action<string>? log = null, int burst = 0, bool tail = true, IReadOnlyDictionary<string, Func<byte[]?>>? banks = null)
	{
		GunSoundBankSpec spec = ((banks != null && banks.Count > 0) ? GunSoundBankSpec.Of(banks) : null);
		if (SoundWearShadow.TryPreviewCore(gtaRoot, weaponKey, mode, burst, tail, banks != null && banks.Count > 0, spec, out byte[] wav))
		{
			return wav;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			byte[] array = RenderStandardPreviewWavInner(gtaRoot, weaponKey, mode, log, burst, tail, banks);
			SoundWearShadow.Preview(gtaRoot, weaponKey, mode, burst, tail, banks != null && banks.Count > 0, spec, array, null, stopwatch.ElapsedMilliseconds);
			return array;
		}
		catch (Exception ex)
		{
			SoundWearShadow.Preview(gtaRoot, weaponKey, mode, burst, tail, banks != null && banks.Count > 0, spec, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static byte[]? RenderStandardPreviewWavInner(string gtaRoot, string weaponKey, string mode, Action<string>? log, int burst, bool tail, IReadOnlyDictionary<string, Func<byte[]?>>? banks)
	{
		GunSoundRenderer gunSoundRenderer = new GunSoundRenderer(GunSoundGameIndex.GetCached(gtaRoot, log), banks);
		WavPcm w = ((burst > 1) ? gunSoundRenderer.RenderStandardBurst(weaponKey, mode, burst, tail) : gunSoundRenderer.RenderStandard(weaponKey, mode));
		foreach (string warning in gunSoundRenderer.Warnings)
		{
			log?.Invoke(warning);
		}
		return PreviewBytes(w);
	}

	public static byte[]? RenderCustomPreviewWav(string gtaRoot, string weaponKey, string mode, byte[] wav, int burst, bool tail, Action<string>? log = null)
	{
		WavPcm wave = WavPcm.Read(wav, convert: true);
		if (SoundWearShadow.TryCustomPreviewCore(gtaRoot, weaponKey, mode, wave, burst, tail, out byte[] wav2))
		{
			return wav2;
		}
		GunSoundRenderer gunSoundRenderer = new GunSoundRenderer(GunSoundGameIndex.GetCached(gtaRoot, log));
		WavPcm w = gunSoundRenderer.RenderCustomBurst(weaponKey, mode, wave, burst, tail);
		foreach (string warning in gunSoundRenderer.Warnings)
		{
			log?.Invoke(warning);
		}
		return PreviewBytes(w);
	}

	private static byte[]? PreviewBytes(WavPcm? w)
	{
		if (w == null)
		{
			return null;
		}
		w = w.TrimSilence();
		if (w.IsEmpty)
		{
			return null;
		}
		return w.NormalizePeak().ToBytes();
	}

	internal static uint FieldOf(Dat151WeaponSettings ws, string field)
	{
		return ((MetaHash)(typeof(Dat151WeaponSettings).GetProperty(field) ?? throw new ArgumentException("Нет поля " + field)).GetValue(ws)).Hash;
	}

	public WavPcm? Render(uint soundHash)
	{
		_catDb = 0.0;
		return Finish(RenderNode(soundHash, 0, new HashSet<uint>()), 8.0);
	}

	public float[]? RenderMix(uint soundHash)
	{
		_catDb = 0.0;
		return RenderNode(soundHash, 0, new HashSet<uint>());
	}

	public WavPcm? RenderBurst(uint soundHash, int count, double intervalMs, int seed = 1)
	{
		return Finish(RenderBurstMix(soundHash, count, intervalMs, seed), 8.0 + (double)Math.Clamp(count, 1, 60) * Math.Max(20.0, intervalMs) / 1000.0);
	}

	private float[]? RenderBurstMix(uint soundHash, int count, double intervalMs, int seed)
	{
		count = Math.Clamp(count, 1, 60);
		int num = Math.Max(1, (int)Math.Round(Math.Max(20.0, intervalMs) * (double)MixRate / 1000.0));
		_rng = new Random(seed);
		_lastPick.Clear();
		_burst = (count, num);
		_catDb = 0.0;
		try
		{
			float[] array = RenderNode(soundHash, 0, new HashSet<uint>());
			if (_burst.HasValue)
			{
				_burst = null;
				for (int i = 1; i < count; i++)
				{
					array = SumAt(array, RenderNode(soundHash, 0, new HashSet<uint>()), ShotOffset(i, num, _rng));
				}
			}
			return array;
		}
		finally
		{
			_rng = null;
			_burst = null;
		}
	}

	private WavPcm? Finish(float[]? mix, double maxSeconds)
	{
		if (mix == null || mix.Length == 0)
		{
			return null;
		}
		int num = (int)(maxSeconds * (double)MixRate);
		if (mix.Length > num)
		{
			Array.Resize(ref mix, num);
		}
		float num2 = 0f;
		float[] array = mix;
		for (int i = 0; i < array.Length; i++)
		{
			float num3 = Math.Abs(array[i]);
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		if (num2 <= 0f)
		{
			return null;
		}
		if (num2 > 1f)
		{
			float num4 = 1f / num2;
			for (int j = 0; j < mix.Length; j++)
			{
				mix[j] *= num4;
			}
		}
		return WavPcm.FromFloat(MixRate, mix);
	}

	private float[]? RenderNode(uint h, int depth, HashSet<uint> path)
	{
		uint num = 0u;
		if (h != 0 && Index.Sounds.TryGetValue(h, out var value) && value.Data is Dat54Sound { Header: not null } dat54Sound)
		{
			num = dat54Sound.Header.Category.Hash;
		}
		if (num == 0 || Index.Categories.Count == 0)
		{
			return RenderNodeCore(h, depth, path);
		}
		double catDb = _catDb;
		double num2 = (_catDb = Index.CategoryVolumeDb(num));
		try
		{
			float[] array = RenderNodeCore(h, depth, path);
			if (array != null && Math.Abs(num2 - catDb) > 0.01)
			{
				float num3 = (float)Math.Pow(10.0, (num2 - catDb) / 20.0);
				for (int i = 0; i < array.Length; i++)
				{
					array[i] *= num3;
				}
			}
			return array;
		}
		finally
		{
			_catDb = catDb;
		}
	}

	private float[]? RenderNodeCore(uint h, int depth, HashSet<uint> path)
	{
		if (h == 0 || h == 3817852694u || depth > 32)
		{
			return null;
		}
		if (!path.Add(h))
		{
			return null;
		}
		try
		{
			if (!Index.Sounds.TryGetValue(h, out var value) || !(value.Data is Dat54Sound dat54Sound))
			{
				return null;
			}
			Dat54Sound dat54Sound2 = dat54Sound;
			float[] array;
			MetaHash[] array3;
			if (!(dat54Sound2 is Dat54SimpleSound dat54SimpleSound))
			{
				if (!(dat54Sound2 is Dat54RetriggeredOverlappedSound dat54RetriggeredOverlappedSound))
				{
					if (dat54Sound2 is Dat54EnvelopeSound dat54EnvelopeSound)
					{
						array = RenderNode(dat54EnvelopeSound.ChildSound.Hash, depth + 1, path);
						if (array != null)
						{
							array = ApplyPitch(ApplyStartOffset(array, dat54Sound.Header), dat54Sound.Header);
						}
						if (array != null && dat54EnvelopeSound.Mode == 0)
						{
							array = ApplyEnvelope(array, dat54EnvelopeSound);
						}
						return (array == null) ? null : ApplyHeader(array, dat54Sound.Header, pitchDone: true);
					}
					if (dat54Sound2 is Dat54RandomizedSound dat54RandomizedSound)
					{
						if (_rng != null)
						{
							MetaHash[] childSoundsHashes = dat54RandomizedSound.ChildSoundsHashes;
							if (childSoundsHashes != null && childSoundsHashes.Length > 1)
							{
								float[] array2 = dat54RandomizedSound.VariationsValues ?? Array.Empty<float>();
								double num = 0.0;
								for (int i = 0; i < childSoundsHashes.Length; i++)
								{
									num += (double)((i < array2.Length && array2[i] > 0f) ? array2[i] : 1f);
								}
								int num2 = 0;
								for (int j = 0; j < 4; j++)
								{
									double num3 = _rng.NextDouble() * num;
									num2 = childSoundsHashes.Length - 1;
									for (int k = 0; k < childSoundsHashes.Length; k++)
									{
										num3 -= (double)((k < array2.Length && array2[k] > 0f) ? array2[k] : 1f);
										if (num3 < 0.0)
										{
											num2 = k;
											break;
										}
									}
									if (!_lastPick.TryGetValue(h, out var value2) || value2 != num2)
									{
										break;
									}
								}
								_lastPick[h] = num2;
								array = RenderNode(childSoundsHashes[num2].Hash, depth + 1, path);
								int num4 = 0;
								while (array == null && num4 < childSoundsHashes.Length)
								{
									if (num4 != num2)
									{
										array = RenderNode(childSoundsHashes[num4].Hash, depth + 1, path);
									}
									num4++;
								}
								goto IL_068f;
							}
						}
						goto IL_0649;
					}
					if (!(dat54Sound2 is Dat54ParameterTransformSound dat54ParameterTransformSound))
					{
						if (!(dat54Sound2 is Dat54MultitrackSound))
						{
							goto IL_0649;
						}
						array = null;
						array3 = dat54Sound.GetSoundHashes() ?? Array.Empty<MetaHash>();
						foreach (MetaHash metaHash in array3)
						{
							float[] array4 = RenderNode(metaHash.Hash, depth + 1, path);
							if (array4 != null)
							{
								array = ((array == null) ? array4 : Sum(array, array4));
							}
						}
					}
					else
					{
						array = RenderNode(dat54ParameterTransformSound.ChildSound.Hash, depth + 1, path);
						if (array != null)
						{
							float num5 = ParameterTransformGain(dat54ParameterTransformSound);
							if (num5 <= 0.0005f)
							{
								array = null;
							}
							else if (num5 < 0.999f)
							{
								for (int m = 0; m < array.Length; m++)
								{
									array[m] *= num5;
								}
							}
						}
					}
				}
				else
				{
					(int, int)? burst = _burst;
					if (burst.HasValue)
					{
						(int, int) valueOrDefault = burst.GetValueOrDefault();
						_burst = null;
						array = null;
						for (int n = 0; n < valueOrDefault.Item1; n++)
						{
							float[] b = ((n == 0) ? (RenderNode(dat54RetriggeredOverlappedSound.StartSound.Hash, depth + 1, path) ?? RenderNode(dat54RetriggeredOverlappedSound.RetriggerSound.Hash, depth + 1, path)) : (RenderNode(dat54RetriggeredOverlappedSound.RetriggerSound.Hash, depth + 1, path) ?? RenderNode(dat54RetriggeredOverlappedSound.StartSound.Hash, depth + 1, path)));
							array = SumAt(array, b, ShotOffset(n, valueOrDefault.Item2, _rng));
						}
						array = SumAt(array, RenderNode(dat54RetriggeredOverlappedSound.StopSound.Hash, depth + 1, path), valueOrDefault.Item1 * valueOrDefault.Item2);
					}
					else
					{
						Dat54RetriggeredOverlappedSound dat54RetriggeredOverlappedSound2 = dat54RetriggeredOverlappedSound;
						array = RenderNode(dat54RetriggeredOverlappedSound2.StartSound.Hash, depth + 1, path) ?? RenderNode(dat54RetriggeredOverlappedSound2.RetriggerSound.Hash, depth + 1, path);
						if (!RetriggerReleaseTail && dat54RetriggeredOverlappedSound2.RetriggerSound.Hash != dat54RetriggeredOverlappedSound2.StartSound.Hash && array != null)
						{
							float[] array5 = RenderNode(dat54RetriggeredOverlappedSound2.RetriggerSound.Hash, depth + 1, path);
							if (array5 != null && Energy(array5) > Energy(array))
							{
								array = array5;
							}
						}
						float[] array6 = (RetriggerReleaseTail ? RenderNode(dat54RetriggeredOverlappedSound2.StopSound.Hash, depth + 1, path) : null);
						if (array6 != null)
						{
							int num6 = (int)Math.Round((double)(Math.Min((int)dat54RetriggeredOverlappedSound2.DelayTime, 2000) * MixRate) / 1000.0);
							float[] array7 = new float[array6.Length + num6];
							Array.Copy(array6, 0, array7, num6, array6.Length);
							array = ((array == null) ? array7 : Sum(array, array7));
						}
					}
				}
			}
			else
			{
				string text = Index.ContainerName(dat54SimpleSound.ContainerName.Hash);
				if (text == null)
				{
					Warn($"банк 0x{dat54SimpleSound.ContainerName.Hash:X8} (звук 0x{h:X8}) не найден в игре");
					return null;
				}
				float[] array8 = LeafMix(text, dat54SimpleSound.FileName.Hash & 0x1FFFFFFF);
				array = ((array8 == null) ? null : ((float[])array8.Clone()));
			}
			goto IL_068f;
			IL_0649:
			array = null;
			array3 = dat54Sound.GetSoundHashes() ?? Array.Empty<MetaHash>();
			foreach (MetaHash metaHash2 in array3)
			{
				array = RenderNode(metaHash2.Hash, depth + 1, path);
				if (array != null)
				{
					break;
				}
			}
			goto IL_068f;
			IL_068f:
			return (array == null) ? null : ApplyHeader(array, dat54Sound.Header);
		}
		finally
		{
			path.Remove(h);
		}
	}

	private static float ParameterTransformGain(Dat54ParameterTransformSound pts)
	{
		double num = 1.0;
		Dat54ParameterTransformSoundData[] array = pts.ParameterTransforms ?? Array.Empty<Dat54ParameterTransformSoundData>();
		foreach (Dat54ParameterTransformSoundData dat54ParameterTransformSoundData in array)
		{
			double num2 = dat54ParameterTransformSoundData.InputRangeMax - dat54ParameterTransformSoundData.InputRangeMin;
			double num3 = ((num2 > 1E-09) ? Math.Clamp((double)(0f - dat54ParameterTransformSoundData.InputRangeMin) / num2, 0.0, 1.0) : 0.0);
			Dat54ParameterTransformSoundData2[] array2 = dat54ParameterTransformSoundData.Transforms ?? Array.Empty<Dat54ParameterTransformSoundData2>();
			foreach (Dat54ParameterTransformSoundData2 dat54ParameterTransformSoundData2 in array2)
			{
				if ((dat54ParameterTransformSoundData2.TransformType != 0 && dat54ParameterTransformSoundData2.TransformType != 6) || (double)dat54ParameterTransformSoundData2.OutputRangeMin < -0.0001 || (double)dat54ParameterTransformSoundData2.OutputRangeMax > 1.0001)
				{
					continue;
				}
				Vector2[] array3 = dat54ParameterTransformSoundData2.Vectors ?? Array.Empty<Vector2>();
				double num4;
				if (array3.Length == 0)
				{
					num4 = 1.0;
				}
				else if (num3 <= (double)array3[0].X)
				{
					num4 = array3[0].Y;
				}
				else if (num3 >= (double)array3[^1].X)
				{
					num4 = array3[^1].Y;
				}
				else
				{
					num4 = array3[^1].Y;
					for (int k = 1; k < array3.Length; k++)
					{
						if (num3 <= (double)array3[k].X)
						{
							double num5 = array3[k].X - array3[k - 1].X;
							num4 = ((num5 < 1E-09) ? ((double)array3[k].Y) : ((double)array3[k - 1].Y + (double)(array3[k].Y - array3[k - 1].Y) * (num3 - (double)array3[k - 1].X) / num5));
							break;
						}
					}
				}
				num *= Math.Clamp((double)dat54ParameterTransformSoundData2.OutputRangeMin + num4 * (double)(dat54ParameterTransformSoundData2.OutputRangeMax - dat54ParameterTransformSoundData2.OutputRangeMin), 0.0, 1.0);
			}
		}
		return (float)num;
	}

	private static float[] Sum(float[] a, float[] b)
	{
		float[] array = ((a.Length >= b.Length) ? a : ((float[])b.Clone()));
		float[] array2 = ((a.Length >= b.Length) ? b : a);
		for (int i = 0; i < array2.Length; i++)
		{
			array[i] += array2[i];
		}
		return array;
	}

	private int ShotOffset(int i, int step, Random? rng)
	{
		if (i == 0 || rng == null)
		{
			return i * step;
		}
		int num = (int)Math.Round((rng.NextDouble() * 2.0 - 1.0) * 0.008 * (double)MixRate);
		return Math.Max(0, i * step + num);
	}

	private static float[]? SumAt(float[]? a, float[]? b, int offset)
	{
		if (b == null || b.Length == 0)
		{
			return a;
		}
		int num = offset + b.Length;
		if (a == null)
		{
			a = new float[num];
		}
		else if (a.Length < num)
		{
			Array.Resize(ref a, num);
		}
		for (int i = 0; i < b.Length; i++)
		{
			a[offset + i] += b[i];
		}
		return a;
	}

	private float[] ApplyEnvelope(float[] x, Dat54EnvelopeSound e)
	{
		double num = e.OutputRangeMin;
		double num2 = e.OutputRangeMax;
		if (!(num2 > num))
		{
			return x;
		}
		bool flag = num2 <= 0.001 && num < -1.0;
		double num3 = (int)e.Attack;
		double num4 = (int)e.Decay;
		double num5 = (double)Math.Clamp((int)e.Sustain, 0, 100) / 100.0;
		double num6 = e.Hold;
		double num7 = e.Release;
		uint hash = e.AttackCurve.Hash;
		uint hash2 = e.DecayCurve.Hash;
		uint hash3 = e.ReleaseCurve.Hash;
		int num8 = x.Length;
		for (int i = 0; i < x.Length; i++)
		{
			double num9 = (double)i * 1000.0 / (double)MixRate;
			double num10;
			if (num3 > 0.0 && num9 < num3)
			{
				num10 = CurveRise(hash, num9 / num3);
			}
			else
			{
				double num11 = num9 - Math.Max(0.0, num3);
				if (num4 > 0.0 && num11 < num4)
				{
					num10 = num5 + (1.0 - num5) * CurveFall(hash2, num11 / num4);
				}
				else
				{
					double num12 = num11 - Math.Max(0.0, num4);
					if (num6 < 0.0 || num12 < num6)
					{
						num10 = num5;
					}
					else
					{
						double num13 = num12 - num6;
						if (!(num7 > 0.0) || !(num13 < num7))
						{
							num8 = i;
							break;
						}
						num10 = num5 * CurveFall(hash3, num13 / num7);
					}
				}
			}
			double num14;
			if (num10 <= 0.0)
			{
				num14 = 0.0;
			}
			else
			{
				num14 = (flag ? Math.Pow(10.0, (num + (num2 - num) * num10) / 20.0) : Math.Clamp(num + (num2 - num) * num10, 0.0, 4.0));
			}
			x[i] = (float)((double)x[i] * num14);
		}
		if (num8 < x.Length)
		{
			Array.Resize(ref x, num8);
		}
		return x;
	}

	private static double CurveRise(uint curve, double p)
	{
		p = Math.Clamp(p, 0.0, 1.0);
		switch (curve)
		{
		case 3454258691u:
			return 1.0;
		case 3454585342u:
		case 674992661u:
		case 738131230u:
		case 1011033664u:
			return Math.Sin(p * Math.PI / 2.0);
		case 2464927005u:
			return p * p * (3.0 - 2.0 * p);
		case 2437949399u:
		case 187632895u:
			return p * p;
		default:
			return p;
		}
	}

	private static double CurveFall(uint curve, double p)
	{
		p = Math.Clamp(p, 0.0, 1.0);
		switch (curve)
		{
		case 3454258691u:
			return 1.0;
		case 3454585342u:
		case 674992661u:
		case 738131230u:
		case 1011033664u:
			return Math.Cos(p * Math.PI / 2.0);
		case 2464927005u:
			return 1.0 - p * p * (3.0 - 2.0 * p);
		case 2437949399u:
		case 187632895u:
			return (1.0 - p) * (1.0 - p);
		default:
			return 1.0 - p;
		}
	}

	private float[] ApplyHeader(float[] x, RelSoundHeader? hdr, bool pitchDone = false)
	{
		if (hdr == null)
		{
			return x;
		}
		if (!pitchDone)
		{
			x = ApplyPitch(ApplyStartOffset(x, hdr), hdr);
		}
		x = ApplyFilters(x, hdr);
		if (hdr.AttackTime > 0)
		{
			int num = Math.Min(x.Length, (int)Math.Round((double)(Math.Min((int)hdr.AttackTime, 2000) * MixRate) / 1000.0));
			for (int i = 0; i < num; i++)
			{
				x[i] *= (float)i / (float)num;
			}
		}
		double num2 = (double)hdr.Volume / 100.0;
		if (_rng != null && hdr.VolumeVariance > 0)
		{
			num2 += (_rng.NextDouble() * 2.0 - 1.0) * (double)(int)hdr.VolumeVariance / 100.0;
		}
		if (num2 != 0.0)
		{
			float num3 = (float)Math.Pow(10.0, num2 / 20.0);
			for (int j = 0; j < x.Length; j++)
			{
				x[j] *= num3;
			}
		}
		double num4 = hdr.PreDelay;
		if (_rng != null && hdr.PreDelayVariance > 0)
		{
			num4 += (_rng.NextDouble() * 2.0 - 1.0) * (double)(int)hdr.PreDelayVariance;
		}
		if (num4 > 0.0)
		{
			int num5 = (int)Math.Round(Math.Min(num4, 1000.0) * (double)MixRate / 1000.0);
			if (num5 > 0)
			{
				float[] array = new float[x.Length + num5];
				Array.Copy(x, 0, array, num5, x.Length);
				x = array;
			}
		}
		return x;
	}

	private float[] ApplyStartOffset(float[] x, RelSoundHeader? hdr)
	{
		if (hdr == null || hdr.StartOffset <= 0)
		{
			return x;
		}
		int num = (int)Math.Round((double)(Math.Min(hdr.StartOffset, 10000) * MixRate) / 1000.0);
		if (num <= 0)
		{
			return x;
		}
		if (num >= x.Length)
		{
			return Array.Empty<float>();
		}
		return x[num..];
	}

	private float[] ApplyPitch(float[] x, RelSoundHeader? hdr)
	{
		if (hdr == null || x.Length == 0)
		{
			return x;
		}
		double num = hdr.Pitch;
		if (_rng != null && hdr.PitchVariance > 0)
		{
			num += (_rng.NextDouble() * 2.0 - 1.0) * (double)(int)hdr.PitchVariance;
		}
		if (Math.Abs(num) < 1.0)
		{
			return x;
		}
		num = Math.Clamp(num, -2400.0, 2400.0);
		int num2 = (int)Math.Round((double)MixRate * Math.Pow(2.0, num / 1200.0));
		if (num2 != MixRate)
		{
			return WavPcm.ResampleFloat(x, num2, MixRate);
		}
		return x;
	}

	private float[] ApplyFilters(float[] x, RelSoundHeader hdr)
	{
		double num = (int)hdr.LPFCutoff;
		double num2 = (int)hdr.HPFCutoff;
		if (_rng != null)
		{
			if (hdr.LPFCutoffVariance > 0 && num > 0.0)
			{
				num += (_rng.NextDouble() * 2.0 - 1.0) * (double)(int)hdr.LPFCutoffVariance;
			}
			if (hdr.HPFCutoffVariance > 0 && num2 > 0.0)
			{
				num2 += (_rng.NextDouble() * 2.0 - 1.0) * (double)(int)hdr.HPFCutoffVariance;
			}
		}
		double num3 = (double)MixRate / 2.0;
		if (num > 20.0 && num < 23900.0 && num < num3 * 0.95)
		{
			Biquad(x, num, lowPass: true);
		}
		if (num2 > 20.0 && num2 < num3 * 0.95)
		{
			Biquad(x, num2, lowPass: false);
		}
		return x;
	}

	private void Biquad(float[] x, double fc, bool lowPass)
	{
		double num = Math.PI * 2.0 * fc / (double)MixRate;
		double num2 = Math.Cos(num);
		double num3 = Math.Sin(num) / (2.0 * Math.Sqrt(0.5));
		double num4;
		double num5;
		double num6;
		if (lowPass)
		{
			num4 = (1.0 - num2) / 2.0;
			num5 = 1.0 - num2;
			num6 = (1.0 - num2) / 2.0;
		}
		else
		{
			num4 = (1.0 + num2) / 2.0;
			num5 = 0.0 - (1.0 + num2);
			num6 = (1.0 + num2) / 2.0;
		}
		double num7 = 1.0 + num3;
		double num8 = -2.0 * num2;
		double num9 = 1.0 - num3;
		num4 /= num7;
		num5 /= num7;
		num6 /= num7;
		num8 /= num7;
		num9 /= num7;
		double num10 = 0.0;
		double num11 = 0.0;
		double num12 = 0.0;
		double num13 = 0.0;
		for (int i = 0; i < x.Length; i++)
		{
			double num14 = x[i];
			double num15 = num4 * num14 + num5 * num10 + num6 * num11 - num8 * num12 - num9 * num13;
			num11 = num10;
			num10 = num14;
			num13 = num12;
			num12 = num15;
			x[i] = (float)num15;
		}
	}

	private void Warn(string s)
	{
		if (Warnings.Count < 200 && !Warnings.Contains(s))
		{
			Warnings.Add(s);
		}
	}

	private float[]? LeafMix(string container, uint streamId)
	{
		(string, uint) key = (container.ToLowerInvariant(), streamId);
		if (_leafMix.TryGetValue(key, out float[] value))
		{
			return value;
		}
		float[] array = null;
		GunSoundLeafWave leaf = GetLeaf(container, streamId);
		if (WaveOverrides != null && WaveOverrides.TryGetValue(new GunSoundWaveKey(key.Item1, streamId & 0x1FFFFFFF), out WavPcm value2))
		{
			if (!value2.IsEmpty)
			{
				int num = AwcWaveReplacer.TargetRate(leaf?.SampleRate ?? 0, value2.SampleRate);
				array = WavPcm.ResampleFloat(((value2.SampleRate == num) ? value2 : value2.Resample(num)).ToFloat(), num, MixRate);
			}
		}
		else if (leaf != null && leaf.Pcm.Length >= 2)
		{
			array = WavPcm.ResampleFloat(WavPcm.FromPcmBytes(leaf.SampleRate, leaf.Pcm).ToFloat(), leaf.SampleRate, MixRate);
		}
		_leafMix[key] = array;
		return array;
	}

	public GunSoundLeafWave? GetLeaf(string container, uint streamId)
	{
		(string, uint) key = (container.ToLowerInvariant(), streamId & 0x1FFFFFFF);
		if (_leaf.TryGetValue(key, out GunSoundLeafWave value))
		{
			return value;
		}
		GunSoundLeafWave gunSoundLeafWave = null;
		AwcFile awc = GetAwc(container);
		if (awc != null)
		{
			AwcStream value2 = null;
			if (awc.StreamDict != null)
			{
				awc.StreamDict.TryGetValue(key.Item2, out value2);
			}
			if (value2 == null)
			{
				value2 = awc.Streams?.FirstOrDefault((AwcStream s) => (s.Hash.Hash & 0x1FFFFFFF) == key.Item2);
			}
			if (value2 == null)
			{
				Warn($"в банке {container} нет волны 0x{key.Item2:X8}");
			}
			else
			{
				try
				{
					byte[] pcmData = value2.GetPcmData();
					if (pcmData != null && value2.SamplesPerSecond > 0)
					{
						gunSoundLeafWave = new GunSoundLeafWave(value2.SamplesPerSecond, pcmData);
					}
				}
				catch (Exception ex)
				{
					Warn($"{container}/0x{key.Item2:X8}: волна не декодировалась ({ex.Message})");
				}
			}
		}
		_leaf[key] = gunSoundLeafWave;
		return gunSoundLeafWave;
	}

	public AwcFile? GetAwc(string container)
	{
		if (_awc.TryGetValue(container, out AwcFile value))
		{
			return value;
		}
		value = null;
		byte[] array = null;
		if (_overrides == null || !_overrides.TryGetValue(container, out Func<byte[]> value2) || (array = value2()) == null)
		{
			array = Index.ReadContainer(container);
		}
		if (array == null)
		{
			Warn("банк " + container + " не прочитан");
		}
		else
		{
			try
			{
				value = new AwcFile();
				value.Load((byte[])array.Clone(), new RpfBinaryFileEntry
				{
					Name = container.Split('/')[^1] + ".awc"
				});
				if (value.Streams == null)
				{
					Warn("банк " + container + " не разобран: " + value.ErrorMessage);
					value = null;
				}
				else if (value.StreamDict == null)
				{
					value.BuildStreamDict();
				}
			}
			catch (Exception ex)
			{
				Warn("банк " + container + " не разобран: " + ex.Message);
				value = null;
			}
		}
		_awc[container] = value;
		return value;
	}
}
