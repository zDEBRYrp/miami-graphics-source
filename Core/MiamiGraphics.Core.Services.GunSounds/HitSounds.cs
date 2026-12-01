using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class HitSounds
{
	private readonly record struct FleshLeaf(uint Sound, uint Wave);

	public const string Head = "head";

	public const string Body = "body";

	public static readonly IReadOnlyList<string> Parts = new string[2] { "head", "body" };

	public const string SoundsRelPath = "x64/audio/config/sounds.dat54.rel";

	public const string CategoriesRelPath = "x64/audio/config/categories.dat22.rel";

	public const string BankArchiveRel = "x64/audio/sfx/RESIDENT.rpf";

	public const string BankEntry = "collision.awc";

	public const string BankContainer = "resident/collision";

	public const uint HeadImpact = 3051250964u;

	public const uint BodyImpact = 402015522u;

	public const uint HeadWet = 4133727334u;

	public const uint FleshLayer = 3838120519u;

	private static readonly FleshLeaf[] Flesh = new FleshLeaf[5]
	{
		new FleshLeaf(2588269097u, 40327999u),
		new FleshLeaf(439900688u, 256455931u),
		new FleshLeaf(747634367u, 485331012u),
		new FleshLeaf(4145386443u, 177007490u),
		new FleshLeaf(151271336u, 5822234u)
	};

	private static readonly FleshLeaf Kept = Flesh[2];

	private static readonly FleshLeaf[] Freed = new FleshLeaf[2]
	{
		Flesh[3],
		Flesh[4]
	};

	public const int HeadLevel = 0;

	public const int BodyLevel = 600;

	public const int BodyDelayMs = 80;

	public const byte PlateauMetres = 100;

	public const short CurveScale = 300;

	private const int MeleeChainFallback = -1300;

	private const int FleshChainFallback = -1500;

	public const int SilenceSamples = 32;

	private const int AlignmentReserve = 512;

	public const double MaxSeconds = 0.9;

	private static readonly ConditionalWeakTable<Func<uint, int?>, byte[]> ChainSource = new ConditionalWeakTable<Func<uint, int?>, byte[]>();

	public static IReadOnlyList<uint> FreedWaves { get; } = Freed.Select((FleshLeaf f) => f.Wave).ToArray();

	private static FleshLeaf Carrier(string part)
	{
		if (!(part == "head"))
		{
			return Flesh[0];
		}
		return Flesh[1];
	}

	public static uint CarrierWave(string part)
	{
		return Carrier(part).Wave;
	}

	public static string PartName(string part)
	{
		return Loc.T((part == "head") ? "hitSounds.part.head" : "hitSounds.part.body");
	}

	public static uint CarrierSound(string part)
	{
		return Carrier(part).Sound;
	}

	public static List<uint> DeadWaves(GunSoundGameIndex ix, AwcFile bank)
	{
		uint key = ix.ContainerByHash.FirstOrDefault((KeyValuePair<uint, string> kv) => kv.Value.Equals("resident/collision", StringComparison.OrdinalIgnoreCase)).Key;
		if (key == 0)
		{
			return new List<uint>();
		}
		HashSet<uint> used = new HashSet<uint>();
		foreach (GunSoundRelSource rel in ix.Rels)
		{
			if (rel.Rel.RelType != RelDatFileType.Dat54DataEntries)
			{
				continue;
			}
			RelData[] array = rel.Rel.RelDatas ?? Array.Empty<RelData>();
			for (int num = 0; num < array.Length; num++)
			{
				if (array[num] is Dat54SimpleSound { ContainerName: var containerName } dat54SimpleSound && containerName.Hash == key)
				{
					used.Add(dat54SimpleSound.FileName.Hash & 0x1FFFFFFF);
				}
			}
		}
		HashSet<uint> mine = Flesh.Select((FleshLeaf f) => f.Wave).ToHashSet();
		return (from s in bank.Streams
			select s.StreamInfo.Id into id
			where !used.Contains(id) && !mine.Contains(id)
			orderby id
			select id).ToList();
	}

	private static AwcStream StreamOf(AwcFile awc, uint wave)
	{
		AwcStream awcStream = AwcWaveReplacer.FindStream(awc, wave) ?? throw new InvalidDataException(Loc.T("error.hitSounds.gameLayout", ("detail", $"collision.awc: 0x{wave:X8}")));
		AwcFormatChunk awcFormatChunk = awcStream.FormatChunk ?? throw new InvalidDataException($"У дорожки 0x{wave:X8} банка collision нет формата.");
		if (awcFormatChunk.Codec != AwcCodecType.PCM)
		{
			throw new InvalidDataException(Loc.T("error.hitSounds.gameLayout", ("detail", $"collision.awc: 0x{wave:X8} {awcFormatChunk.Codec}")));
		}
		return awcStream;
	}

	private static int DataBytes(AwcStream s)
	{
		return (s.DataChunk?.Data?.Length).GetValueOrDefault();
	}

	public static Dictionary<string, HitSoundPartBudget> Budget(byte[] bankBytes, IReadOnlyCollection<uint> spare)
	{
		AwcFile awc = AwcWaveReplacer.Load(bankBytes, "collision.awc");
		if (awc.MultiChannelFlag)
		{
			throw new InvalidDataException("Банк collision многоканальный - эта версия игры устроена иначе.");
		}
		int num = Parts.Sum((string p) => DataBytes(StreamOf(awc, CarrierWave(p)))) + Freed.Sum((FleshLeaf f) => DataBytes(StreamOf(awc, f.Wave))) + (from w in spare
			select AwcWaveReplacer.FindStream(awc, w) into s
			where s != null
			select s).Sum((AwcStream s) => DataBytes(s)) - Freed.Length * 32 * 2 - 512;
		int val = Math.Max(0, num / Parts.Count / 2);
		Dictionary<string, HitSoundPartBudget> dictionary = new Dictionary<string, HitSoundPartBudget>(StringComparer.OrdinalIgnoreCase);
		foreach (string part in Parts)
		{
			int samplesPerSecond = StreamOf(awc, CarrierWave(part)).FormatChunk.SamplesPerSecond;
			dictionary[part] = new HitSoundPartBudget(part, CarrierWave(part), samplesPerSecond, Math.Min(val, (int)(0.9 * (double)samplesPerSecond)));
		}
		return dictionary;
	}

	public static byte[] BuildBank(byte[] baseBank, IReadOnlyDictionary<string, WavPcm> sounds, IReadOnlyCollection<uint> spare, out HitSoundBankReport report)
	{
		if (sounds.Count == 0 || sounds.Keys.Any((string k) => !Parts.Contains(k)))
		{
			throw new ArgumentException("Звук попадания: только голова и тело.", "sounds");
		}
		Dictionary<string, HitSoundPartBudget> dictionary = Budget(baseBank, spare);
		AwcFile awc = AwcWaveReplacer.Load(baseBank, "collision.awc");
		Dictionary<uint, WavPcm> waves = new Dictionary<uint, WavPcm>();
		Stopwatch stopwatch = Stopwatch.StartNew();
		report = new HitSoundBankReport
		{
			BytesBefore = baseBank.Length,
			Before = AwcWaveReplacer.Measure(awc)
		};
		SoundWearShadow.SoundMeasure("collision.awc", baseBank, report.Before, awc.Streams?.Length ?? 0, awc.WholeFileEncrypted, stopwatch.ElapsedMilliseconds);
		foreach (var (text2, wavPcm2) in sounds)
		{
			HitSoundPartBudget hitSoundPartBudget = dictionary[text2];
			WavPcm wavPcm3 = ((wavPcm2.SampleRate == hitSoundPartBudget.SampleRate) ? wavPcm2 : wavPcm2.Resample(hitSoundPartBudget.SampleRate));
			if (wavPcm3.SampleCount > hitSoundPartBudget.MaxSamples)
			{
				if (wavPcm3.SampleCount > hitSoundPartBudget.MaxSamples + hitSoundPartBudget.SampleRate / 50)
				{
					throw new InvalidDataException(Loc.T("error.hitSounds.tooLong", ("part", PartName(text2)), ("seconds", hitSoundPartBudget.MaxSeconds.ToString("0.00"))));
				}
				wavPcm3 = wavPcm3.Truncate((int)Math.Floor((double)hitSoundPartBudget.MaxSamples * 1000.0 / (double)hitSoundPartBudget.SampleRate));
				if (wavPcm3.SampleCount > hitSoundPartBudget.MaxSamples)
				{
					wavPcm3 = new WavPcm(wavPcm3.SampleRate, wavPcm3.Samples.Take(hitSoundPartBudget.MaxSamples).ToArray());
				}
			}
			if (wavPcm3.SampleCount < 2)
			{
				throw new InvalidDataException("Звук части «" + text2 + "» пустой.");
			}
			waves[hitSoundPartBudget.Wave] = wavPcm3;
			report.Samples[text2] = wavPcm3.SampleCount;
		}
		FleshLeaf[] freed = Freed;
		for (int num = 0; num < freed.Length; num++)
		{
			FleshLeaf fleshLeaf = freed[num];
			AwcStream awcStream = StreamOf(awc, fleshLeaf.Wave);
			waves[fleshLeaf.Wave] = new WavPcm(awcStream.FormatChunk.SamplesPerSecond, new short[32]);
		}
		List<uint> list = (from w in spare
			where AwcWaveReplacer.FindStream(awc, w) != null && !waves.ContainsKey(w)
			orderby w
			select w).ToList();
		byte[] array = AwcWaveReplacer.Replace(baseBank, waves, out AwcReplaceReport report2, "collision.awc", 0, list);
		if (report2.Missing.Count > 0)
		{
			throw new InvalidDataException("В банке collision нет дорожек " + string.Join(", ", report2.Missing.Select((uint m) => $"0x{m:X8}")) + ".");
		}
		report.Dropped.AddRange(list);
		report.BytesAfter = array.Length;
		report.After = AwcWaveReplacer.Measure(AwcWaveReplacer.Load(array, "collision.awc"));
		if (report.After.Header > report.Before.Header || report.After.Metadata > report.Before.Metadata || report.After.Data > report.Before.Data || array.Length > baseBank.Length)
		{
			throw new InvalidDataException(Loc.T("error.hitSounds.slot") + $" (collision.awc: {report.After.Header}/{report.Before.Header}, {report.After.Metadata}/{report.Before.Metadata}, {report.After.Data}/{report.Before.Data})");
		}
		return array;
	}

	public static bool BankCarries(byte[] bankBytes, string part, short[] samples)
	{
		try
		{
			WavPcm wavPcm = AwcWaveReplacer.ReadWave(AwcWaveReplacer.Load(bankBytes, "collision.awc"), CarrierWave(part));
			return wavPcm != null && wavPcm.Samples.AsSpan(0, Math.Min(wavPcm.SampleCount, samples.Length)).SequenceEqual(samples.AsSpan(0, Math.Min(wavPcm.SampleCount, samples.Length))) && Math.Abs(wavPcm.SampleCount - samples.Length) <= 2;
		}
		catch
		{
			return false;
		}
	}

	private static RelFile LoadRel(byte[] bytes)
	{
		RelFile relFile = new RelFile();
		relFile.Load((byte[])bytes.Clone(), null);
		return relFile;
	}

	private static Dictionary<uint, RelSound> Index(RelFile rel)
	{
		Dictionary<uint, RelSound> dictionary = new Dictionary<uint, RelSound>();
		RelData[] array = rel.RelDatas ?? Array.Empty<RelData>();
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i] is RelSound relSound)
			{
				dictionary[relSound.NameHash] = relSound;
			}
		}
		return dictionary;
	}

	private static T Need<T>(Dictionary<uint, RelSound> map, uint hash) where T : RelSound
	{
		if (!map.TryGetValue(hash, out RelSound value) || !(value is T result))
		{
			throw new InvalidDataException(Loc.T("error.hitSounds.gameLayout", ("detail", $"sounds.dat54: 0x{hash:X8}")));
		}
		return result;
	}

	public static List<string> PatchedParts(byte[] dat54)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<string> list;
		using (SoundWearShadow.Quiet())
		{
			list = PatchedPartsInner(dat54);
		}
		SoundWearShadow.HitState(dat54, null, list, null, stopwatch.ElapsedMilliseconds);
		return list;
	}

	private static List<string> PatchedPartsInner(byte[] dat54)
	{
		List<string> list = new List<string>();
		try
		{
			Dictionary<uint, RelSound> dictionary = Index(LoadRel(dat54));
			if (dictionary.TryGetValue(3051250964u, out RelSound value))
			{
				MetaHash[] childSoundsHashes = value.ChildSoundsHashes;
				if (childSoundsHashes != null && childSoundsHashes.Length == 1 && childSoundsHashes[0].Hash == CarrierSound("head"))
				{
					list.Add("head");
				}
			}
			if (dictionary.TryGetValue(402015522u, out RelSound value2))
			{
				MetaHash[] childSoundsHashes2 = value2.ChildSoundsHashes;
				if (childSoundsHashes2 != null && childSoundsHashes2.Length > 0 && childSoundsHashes2.All((MetaHash c) => c.Hash == CarrierSound("body")))
				{
					list.Add("body");
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static Func<uint, int?> CategoryChain(byte[]? categoriesDat22)
	{
		if (categoriesDat22 == null)
		{
			return (uint _) => (int?)null;
		}
		Func<uint, int?> func;
		try
		{
			List<Dat22Category> cats = OtherTweaksRules.Categories(categoriesDat22);
			func = (uint h) => OtherTweaksRules.ChainVolume(cats, h);
		}
		catch
		{
			func = (uint _) => (int?)null;
		}
		ChainSource.AddOrUpdate(func, categoriesDat22);
		return func;
	}

	private static short NodeVolume(int level, int? chain, int fallback)
	{
		int num;
		if (chain.HasValue)
		{
			int valueOrDefault = chain.GetValueOrDefault();
			if (valueOrDefault > -3000 && valueOrDefault <= 1200)
			{
				num = valueOrDefault;
				goto IL_0025;
			}
		}
		num = fallback;
		goto IL_0025;
		IL_0025:
		int num2 = num;
		return (short)Math.Clamp(level - num2, -10000, 2400);
	}

	private static uint CategoryOf(Dictionary<uint, RelSound> map, uint hash, uint fallback)
	{
		if (map.TryGetValue(hash, out RelSound value))
		{
			RelSoundHeader header = value.Header;
			if (header != null && (header.Flags.Value & 0xFF00) != 43520 && (header.Flags.Value & 0x8000) != 0 && header.Category.Hash != 0)
			{
				return header.Category.Hash;
			}
		}
		return fallback;
	}

	private static void SetFields(RelSoundHeader h, short? volume = null, short? preDelay = null, uint? category = null, short? curveScale = null, byte? plateau = null)
	{
		uint num = h.Flags.Value;
		for (int i = 0; i < 4; i++)
		{
			if (((num >> i * 8) & 0xFF) == 170)
			{
				num &= (uint)(~(255 << i * 8));
			}
		}
		if (volume.HasValue)
		{
			short valueOrDefault = volume.GetValueOrDefault();
			num |= 4;
			h.Volume = valueOrDefault;
		}
		if (preDelay.HasValue)
		{
			short valueOrDefault2 = preDelay.GetValueOrDefault();
			num |= 0x100;
			h.PreDelay = valueOrDefault2;
		}
		if (category.HasValue)
		{
			uint valueOrDefault3 = category.GetValueOrDefault();
			num |= 0x8000;
			h.Category = valueOrDefault3;
		}
		if (curveScale.HasValue)
		{
			short valueOrDefault4 = curveScale.GetValueOrDefault();
			num |= 0x200000;
			h.VolumeCurveScale = valueOrDefault4;
		}
		if (plateau.HasValue)
		{
			byte valueOrDefault5 = plateau.GetValueOrDefault();
			num |= 0x400000;
			h.VolumeCurvePlateau = valueOrDefault5;
		}
		for (int j = 0; j < 4; j++)
		{
			if (((num >> j * 8) & 0xFF) == 170)
			{
				throw new InvalidOperationException("Заголовок звука вышел с байтом флагов 0xAA - такой звук игра прочтёт неверно.");
			}
		}
		h.Flags = new FlagsUint(num);
	}

	public static byte[] PatchSounds(byte[] dat54, IReadOnlyCollection<string> parts, Func<uint, int?>? categoryChain = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		byte[] categories = ((categoryChain != null && ChainSource.TryGetValue(categoryChain, out byte[] value)) ? value : null);
		byte[] array;
		try
		{
			using (SoundWearShadow.Quiet())
			{
				array = PatchSoundsInner(dat54, parts, categoryChain);
			}
		}
		catch (Exception ex)
		{
			SoundWearShadow.HitPatch(dat54, parts, categories, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
		SoundWearShadow.HitPatch(dat54, parts, categories, array, null, stopwatch.ElapsedMilliseconds);
		return array;
	}

	private static byte[] PatchSoundsInner(byte[] dat54, IReadOnlyCollection<string> parts, Func<uint, int?>? categoryChain)
	{
		if (parts.Count == 0 || parts.Any((string p) => !Parts.Contains(p)))
		{
			throw new ArgumentException("Выберите голову, тело или обе части.", "parts");
		}
		if (categoryChain == null)
		{
			categoryChain = (uint _) => (int?)null;
		}
		RelFile relFile = LoadRel(dat54);
		Dictionary<uint, RelSound> dictionary = Index(relFile);
		if (PatchedParts(dat54).Count > 0)
		{
			throw new InvalidOperationException("В sounds.dat54 уже стоит звук попадания - сначала его снять.");
		}
		Dat54MultitrackSound dat54MultitrackSound = Need<Dat54MultitrackSound>(dictionary, 3051250964u);
		Dat54RandomizedSound dat54RandomizedSound = Need<Dat54RandomizedSound>(dictionary, 402015522u);
		Need<Dat54RandomizedSound>(dictionary, 3838120519u);
		FleshLeaf[] flesh = Flesh;
		for (int num = 0; num < flesh.Length; num++)
		{
			FleshLeaf fleshLeaf = flesh[num];
			if ((Need<Dat54SimpleSound>(dictionary, fleshLeaf.Sound).FileName.Hash & 0x1FFFFFFF) != fleshLeaf.Wave)
			{
				throw new InvalidDataException($"Лист 0x{fleshLeaf.Sound:X8} ведёт не на свою дорожку - эта версия игры устроена иначе.");
			}
		}
		if (dat54MultitrackSound.Header == null || dat54RandomizedSound.Header == null)
		{
			throw new InvalidDataException("У удара игры нет заголовка.");
		}
		HashSet<uint> taken = parts.Select((string p) => CarrierSound(p)).Concat(Freed.Select((FleshLeaf f) => f.Sound)).ToHashSet();
		foreach (RelSound value in dictionary.Values)
		{
			MetaHash[] childSoundsHashes = value.ChildSoundsHashes;
			if (childSoundsHashes == null || childSoundsHashes.Length <= 0 || (uint)value.NameHash == 3051250964u || (uint)value.NameHash == 402015522)
			{
				continue;
			}
			for (int num2 = 0; num2 < childSoundsHashes.Length; num2++)
			{
				if (taken.Contains(childSoundsHashes[num2].Hash))
				{
					childSoundsHashes[num2] = new MetaHash(Kept.Sound);
				}
			}
		}
		if (parts.Contains("head"))
		{
			uint num3 = CategoryOf(dictionary, 4133727334u, dat54MultitrackSound.Header.Category.Hash);
			dat54MultitrackSound.ChildSoundsHashes = new MetaHash[1]
			{
				new MetaHash(CarrierSound("head"))
			};
			dat54MultitrackSound.ChildSoundsCount = 1;
			RelSoundHeader header = dat54MultitrackSound.Header;
			short? volume = NodeVolume(0, categoryChain(num3), -1300);
			uint? category = num3;
			short? curveScale = Math.Max(dat54MultitrackSound.Header.VolumeCurveScale, (short)300);
			byte? plateau = 100;
			SetFields(header, volume, null, category, curveScale, plateau);
		}
		if (parts.Contains("body"))
		{
			uint num4 = CategoryOf(dictionary, 3838120519u, dat54RandomizedSound.Header.Category.Hash);
			for (int num5 = 0; num5 < dat54RandomizedSound.ChildSoundsHashes.Length; num5++)
			{
				dat54RandomizedSound.ChildSoundsHashes[num5] = new MetaHash(CarrierSound("body"));
			}
			SetFields(dat54RandomizedSound.Header, NodeVolume(600, categoryChain(num4), -1500), (short)80, num4, Math.Max(dat54RandomizedSound.Header.VolumeCurveScale, (short)300), 100);
		}
		byte[] array = relFile.Save() ?? throw new InvalidOperationException("sounds.dat54 не собрался.");
		List<string> list = PatchedParts(array);
		if (!parts.All(list.Contains))
		{
			throw new InvalidOperationException("После правки удар не ведёт на свой звук.");
		}
		foreach (RelSound value2 in Index(LoadRel(array)).Values)
		{
			if ((uint)value2.NameHash != 3051250964u && (uint)value2.NameHash != 402015522)
			{
				MetaHash[] childSoundsHashes2 = value2.ChildSoundsHashes;
				if (childSoundsHashes2 != null && childSoundsHashes2.Any((MetaHash k) => taken.Contains(k.Hash)))
				{
					throw new InvalidOperationException($"Занятый лист всё ещё звучит в 0x{value2.NameHash:X8}.");
				}
			}
		}
		return array;
	}

	public static bool SameExceptHits(byte[] live, byte[] reference)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<string> list;
		bool flag;
		using (SoundWearShadow.Quiet())
		{
			list = PatchedPartsInner(live);
			try
			{
				flag = list.Count > 0 && UnpatchSounds(live, reference).AsSpan().SequenceEqual(reference);
			}
			catch
			{
				flag = false;
			}
		}
		SoundWearShadow.HitState(live, reference, list, flag, stopwatch.ElapsedMilliseconds);
		return flag;
	}

	public static byte[] UnpatchSounds(byte[] liveDat54, byte[] baseDat54)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		byte[] array;
		try
		{
			using (SoundWearShadow.Quiet())
			{
				array = UnpatchSoundsInner(liveDat54, baseDat54);
			}
		}
		catch (Exception ex)
		{
			SoundWearShadow.HitUnpatch(liveDat54, baseDat54, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
		SoundWearShadow.HitUnpatch(liveDat54, baseDat54, array, null, stopwatch.ElapsedMilliseconds);
		return array;
	}

	private static byte[] UnpatchSoundsInner(byte[] liveDat54, byte[] baseDat54)
	{
		RelFile relFile = LoadRel(liveDat54);
		Dictionary<uint, RelSound> dictionary = Index(relFile);
		Dictionary<uint, RelSound> dictionary2 = Index(LoadRel(baseDat54));
		HashSet<uint> taken = Parts.Select(CarrierSound).Concat(Freed.Select((FleshLeaf f) => f.Sound)).ToHashSet();
		foreach (var (num2, relSound2) in dictionary2)
		{
			if (!dictionary.TryGetValue(num2, out var value) || value.GetType() != relSound2.GetType())
			{
				continue;
			}
			bool flag = num2 == 3051250964u || num2 == 402015522;
			int num3;
			if (!flag)
			{
				MetaHash[] childSoundsHashes = relSound2.ChildSoundsHashes;
				if (childSoundsHashes != null)
				{
					num3 = (childSoundsHashes.Any((MetaHash k) => taken.Contains(k.Hash)) ? 1 : 0);
					goto IL_011e;
				}
			}
			num3 = 0;
			goto IL_011e;
			IL_011e:
			bool flag2 = (byte)num3 != 0;
			if (flag || flag2)
			{
				if (flag)
				{
					value.Header = relSound2.Header;
				}
				value.ChildSoundsHashes = relSound2.ChildSoundsHashes?.ToArray();
				value.ChildSoundsCount = relSound2.ChildSoundsCount;
				if (value is Dat54RandomizedSound dat54RandomizedSound && relSound2 is Dat54RandomizedSound dat54RandomizedSound2)
				{
					dat54RandomizedSound.VariationsCount = dat54RandomizedSound2.VariationsCount;
					dat54RandomizedSound.VariationsValues = dat54RandomizedSound2.VariationsValues?.ToArray();
					dat54RandomizedSound.HistoryIndex = dat54RandomizedSound2.HistoryIndex;
					dat54RandomizedSound.HistorySpaceCount = dat54RandomizedSound2.HistorySpaceCount;
					dat54RandomizedSound.HistorySpace = dat54RandomizedSound2.HistorySpace?.ToArray();
				}
			}
		}
		return relFile.Save() ?? throw new InvalidOperationException("sounds.dat54 не собрался.");
	}
}
