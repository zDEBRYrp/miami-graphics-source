using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundPayloadBuilder
{
	private sealed class Ctx
	{
		public readonly GunSoundGameIndex Ix;

		public readonly GunSoundTargets Targets;

		public readonly GunSoundRenderer Renderer;

		public readonly Action<string>? Log;

		public readonly List<string> Warnings = new List<string>();

		public readonly HashSet<uint> UsedNames = new HashSet<uint>();

		public readonly HashSet<uint> UsedGameNames = new HashSet<uint>();

		public readonly RelFile Scratch = new RelFile
		{
			RelType = RelDatFileType.Dat54DataEntries,
			DataUnkVal = 33285687u
		};

		public readonly RelFile GameScratch = new RelFile
		{
			RelType = RelDatFileType.Dat151,
			DataUnkVal = 8751734u
		};

		public Ctx(GunSoundGameIndex ix, GunSoundTargets targets, Action<string>? log)
		{
			Ix = ix;
			Targets = targets;
			Log = log;
			Renderer = new GunSoundRenderer(ix);
		}

		public void Warn(string s)
		{
			if (!Warnings.Contains(s))
			{
				Warnings.Add(s);
			}
			Log?.Invoke("ВНИМАНИЕ: " + s);
		}
	}

	private sealed class BankWave
	{
		public uint Id;

		public string Kind = "";

		public WavPcm Pcm;

		public short Headroom = -200;

		public int LoopPoint = -1;

		public ushort LoopBegin;

		public ushort LoopEnd;

		public ushort PlayEnd;

		public byte PlayBegin;

		public bool HasPeak = true;

		public uint PeakHigh;
	}

	private sealed class GunBank
	{
		public string Key = "";

		public GunSoundWeaponTarget Target;

		public GunSoundGroupLayout Layout = GunSoundPackLayout.Streaming;

		public Dat151ItemAudioSettings Item;

		public Dat151WeaponSettings Record;

		public Dictionary<string, uint> Vanilla = new Dictionary<string, uint>();

		public string Container = "";

		public uint ContainerHash;

		public string? OldBank;

		public uint OldBankHash;

		public readonly List<RelData> Objects = new List<RelData>();

		public readonly List<BankWave> Waves = new List<BankWave>();

		public readonly Dictionary<uint, uint> CloneMap = new Dictionary<uint, uint>();

		public readonly List<uint> CloneOrder = new List<uint>();

		public readonly List<uint> NeededStreams = new List<uint>();

		public readonly HashSet<uint> NeededSet = new HashSet<uint>();

		public readonly Dictionary<uint, bool> NeedsMemo = new Dictionary<uint, bool>();

		public readonly List<uint> NamesTaken = new List<uint>();

		public uint BankSoundHash;

		public GunSoundBankReport Report = new GunSoundBankReport();

		public byte[] Awc = Array.Empty<byte>();
	}

	private sealed class CloneImpossibleException : Exception
	{
		public CloneImpossibleException(string message)
			: base(message)
		{
		}
	}

	public const uint Dat151DataUnkVal = 8751734u;

	public const uint Dat54DataUnkVal = 33285687u;

	public const uint AwcMagic = 1413563457u;

	public const ushort AwcVersion = 1;

	public const ushort AwcFlags = 65289;

	public const short CustomHeadroom = -200;

	public const uint CategoryShot = 2154965674u;

	public const uint CategorySuppressed = 222076216u;

	private static readonly int[] RateCaps = new int[4] { 0, 32000, 24000, 16000 };

	private const string Fire = "FireSound";

	private const string Auto = "AutoSound";

	private const string Supp = "SuppressedFireSound";

	private const string Bank = "BankSound";

	public static readonly IReadOnlyList<string> TailFields = new string[8] { "EchoSound", "ReportSound", "InteriorShotSound", "SuppressedEchoSound", "SlowMoReportSound", "SlowMoInteriorShotSound", "SuperSlowMoReportSound", "SuperSlowMoInteriorShotSound" };

	private static uint H(string s)
	{
		return GunSoundGameIndex.Hash(s);
	}

	public static GunSoundPayload Build(GunSoundBuildRequest request)
	{
		if (request == null)
		{
			throw new ArgumentNullException("request");
		}
		if (request.Guns == null || request.Guns.Count == 0)
		{
			throw new ArgumentException("Не выбран ни один ствол.", "request");
		}
		GunSoundTargets gunSoundTargets = request.Targets ?? GunSoundTargets.Load();
		SortedDictionary<string, GunSoundGunChoice> sortedDictionary = new SortedDictionary<string, GunSoundGunChoice>(StringComparer.Ordinal);
		string key;
		GunSoundGunChoice value;
		foreach (KeyValuePair<string, GunSoundGunChoice> gun in request.Guns)
		{
			gun.Deconstruct(out key, out value);
			string text = key;
			GunSoundGunChoice gunSoundGunChoice = value;
			if (gunSoundGunChoice == null)
			{
				continue;
			}
			string text2 = GunSoundTargets.KeyOf(text ?? "");
			if (!GunSoundPackLayout.IsValidKey(text2))
			{
				throw new ArgumentException("Неверный ключ ствола «" + text + "».");
			}
			if (!string.IsNullOrWhiteSpace(gunSoundGunChoice.NormalWavPath) || !string.IsNullOrWhiteSpace(gunSoundGunChoice.SuppressedWavPath))
			{
				if (sortedDictionary.ContainsKey(text2))
				{
					throw new ArgumentException("Ствол " + text2 + " выбран дважды.");
				}
				sortedDictionary[text2] = gunSoundGunChoice;
			}
		}
		if (sortedDictionary.Count == 0)
		{
			throw new ArgumentException("Ни у одного ствола не выбран свой звук.", "request");
		}
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		foreach (string key2 in sortedDictionary.Keys)
		{
			GunSoundWeaponTarget gunSoundWeaponTarget = gunSoundTargets.TryGet(key2) ?? throw new ArgumentException("Ствол " + key2 + " не поддерживается: его нет в целях.");
			if (gunSoundWeaponTarget.Item == null)
			{
				throw new ArgumentException($"Ствол {key2}: в целях нет записи AUDIO_ITEM (снимок старого формата v{gunSoundTargets.V}) - нужна перегенерация целей.");
			}
			if (dictionary.TryGetValue(gunSoundWeaponTarget.Item.HashValue, out var value2))
			{
				throw new ArgumentException($"Стволы {value2} и {key2} делят одну запись {gunSoundWeaponTarget.Item.Name}: свой звук можно выбрать только для одного из них.");
			}
			dictionary[gunSoundWeaponTarget.Item.HashValue] = key2;
		}
		GunSoundGameIndex ix = request.Index ?? GunSoundGameIndex.GetCached(request.GtaRoot, request.Log);
		GunSoundKeys.Ensure();
		Ctx ctx = new Ctx(ix, gunSoundTargets, request.Log);
		List<GunBank> list = new List<GunBank>();
		foreach (KeyValuePair<string, GunSoundGunChoice> item in sortedDictionary)
		{
			item.Deconstruct(out key, out value);
			string text3 = key;
			GunSoundGunChoice choice = value;
			GunBank gunBank = BuildGun(ctx, text3, gunSoundTargets.TryGet(text3), choice);
			if (gunBank != null)
			{
				list.Add(gunBank);
			}
		}
		if (list.Count == 0)
		{
			throw new InvalidOperationException("Нечего ставить: " + string.Join("; ", ctx.Warnings));
		}
		GunSoundPayload gunSoundPayload = Assemble(ctx, list);
		GunSoundVerifyReport gunSoundVerifyReport = GunSoundPayloadVerifier.Verify(gunSoundPayload, ix, gunSoundTargets);
		if (!gunSoundVerifyReport.Ok)
		{
			throw new InvalidOperationException("Сборка звуков оружия не прошла самопроверку:\n" + string.Join("\n", gunSoundVerifyReport.Failures));
		}
		return gunSoundPayload;
	}

	private static GunBank? BuildGun(Ctx ctx, string key, GunSoundWeaponTarget t, GunSoundGunChoice choice)
	{
		GunSoundItemTarget gunSoundItemTarget = t.Item ?? throw new InvalidOperationException(key + ": в целях нет записи AUDIO_ITEM - нужна перегенерация целей.");
		if (t.OverridableByHost == false)
		{
			throw new InvalidOperationException(key + ": запись " + gunSoundItemTarget.Name + " определена паком, который грузится после хоста - переопределить нельзя.");
		}
		byte[] array = t.SettingsRecord();
		if (!ctx.Ix.Game.TryGetValue(t.SettingsHashValue, out var value) || value.Data?.Data == null || !value.Data.Data.AsSpan().SequenceEqual(array))
		{
			throw new InvalidOperationException($"{key}: запись звука {t.SettingsHash} в игре не совпадает со снимком под билд {ctx.Targets.GameBuild} - эта версия игры не поддерживается.");
		}
		byte[] array2 = gunSoundItemTarget.Record();
		if (!ctx.Ix.Game.TryGetValue(gunSoundItemTarget.HashValue, out var value2) || !(value2.Data is Dat151ItemAudioSettings) || value2.Data.Data == null || !value2.Data.Data.AsSpan().SequenceEqual(array2))
		{
			throw new InvalidOperationException($"{key}: запись {gunSoundItemTarget.Name} в игре не совпадает со снимком под билд {ctx.Targets.GameBuild} - эта версия игры не поддерживается.");
		}
		WavPcm wavPcm = (string.IsNullOrWhiteSpace(choice.NormalWavPath) ? null : LoadCustom(ctx, key, "normal", choice.NormalWavPath));
		WavPcm wavPcm2 = (string.IsNullOrWhiteSpace(choice.SuppressedWavPath) ? null : LoadCustom(ctx, key, "suppressed", choice.SuppressedWavPath));
		if (wavPcm2 != null && !t.HasSuppressor)
		{
			ctx.Warn(key + ": у ствола нет глушителя - звук «с глушителем» не ставится.");
			wavPcm2 = null;
		}
		if (wavPcm == null && wavPcm2 == null)
		{
			return null;
		}
		string text = GunSoundPackLayout.NewSettingsName(key);
		uint num = H(text);
		if (num == 0 || ctx.Ix.Game.ContainsKey(num) || ctx.Ix.Sounds.ContainsKey(num) || !ctx.UsedGameNames.Add(num))
		{
			throw new InvalidOperationException($"Имя новой записи {text} (0x{num:X8}) занято.");
		}
		GunSoundGroupLayout gunSoundGroupLayout = GunSoundPackLayout.For(GunSoundGroups.Normalize(t.RegistrationGroup));
		GunBank gunBank = new GunBank
		{
			Key = key,
			Target = t,
			Layout = gunSoundGroupLayout,
			Item = ParseItem(ctx, key, t, gunSoundItemTarget, array2, num),
			Record = ParseRecord(ctx, t, array, num, text),
			Container = gunSoundGroupLayout.Container(key),
			OldBank = t.PlayerBank
		};
		gunBank.ContainerHash = H(gunBank.Container);
		gunBank.OldBankHash = ((!string.IsNullOrEmpty(gunBank.OldBank)) ? H(gunBank.OldBank) : 0u);
		foreach (PropertyInfo metaHashField in GunSoundTargetsGenerator.MetaHashFields)
		{
			gunBank.Vanilla[metaHashField.Name] = ((MetaHash)metaHashField.GetValue(gunBank.Record)).Hash;
		}
		gunBank.Report.WeaponKey = key;
		gunBank.Report.Group = gunSoundGroupLayout.Group;
		gunBank.Report.FileName = GunSoundPackLayout.AwcFileName(key);
		gunBank.Report.Container = gunBank.Container;
		gunBank.Report.OldBank = gunBank.OldBank;
		gunBank.Report.ItemHash = gunSoundItemTarget.HashValue;
		gunBank.Report.NewSettingsName = text;
		gunBank.Report.NewSettingsHash = num;
		gunBank.Report.VanillaSettingsHash = t.SettingsHashValue;
		gunBank.Report.Tail = choice.Tail;
		List<string> sharedItemWith = t.SharedItemWith;
		if (sharedItemWith != null && sharedItemWith.Count > 0)
		{
			ctx.Warn($"{key}: та же запись {gunSoundItemTarget.Name} у {string.Join(", ", sharedItemWith)} - свой звук зазвучит и там.");
		}
		if (gunSoundGroupLayout.Group == "startup")
		{
			int? setupOrder = ctx.Targets.Host.SetupOrder;
			if (setupOrder.HasValue)
			{
				int valueOrDefault = setupOrder.GetValueOrDefault();
				setupOrder = gunSoundItemTarget.Definer.SetupOrder;
				if (setupOrder.HasValue)
				{
					int valueOrDefault2 = setupOrder.GetValueOrDefault();
					if (valueOrDefault2 > valueOrDefault)
					{
						ctx.Log?.Invoke($"{key}: {gunSoundItemTarget.Name} из {gunSoundItemTarget.Definer.Pack} (order {valueOrDefault2}) > order хоста {valueOrDefault} - порядок внутри GROUP_STARTUP в игре не проверен");
					}
				}
			}
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		uint num2 = gunBank.Vanilla["FireSound"];
		uint num3 = gunBank.Vanilla["AutoSound"];
		uint num4 = gunBank.Vanilla["SuppressedFireSound"];
		if (wavPcm != null)
		{
			uint child = AddCustomWave(ctx, gunBank, "normal", wavPcm);
			gunBank.Report.NormalStreamId = H("mg_" + key + "_normal") & 0x1FFFFFFF;
			uint num5 = 0u;
			if (!IsSilent(ctx, num2))
			{
				num5 = MakeOneShot(ctx, gunBank, "mgsnd_" + key + "_fire", num2, child, 2154965674u);
				SetField(gunBank.Record, "FireSound", num5);
				hashSet.Add("FireSound");
			}
			if (!IsSilent(ctx, num3))
			{
				uint value3;
				if (num3 == num2 && num5 != 0)
				{
					value3 = num5;
				}
				else
				{
					uint? num6 = FindRetrigger(ctx, num3);
					if (num6.HasValue)
					{
						uint valueOrDefault3 = num6.GetValueOrDefault();
						value3 = MakeRetrigger(ctx, gunBank, "mgsnd_" + key + "_auto", num3, valueOrDefault3, child);
					}
					else
					{
						value3 = MakeOneShot(ctx, gunBank, "mgsnd_" + key + "_auto", num3, child, 2154965674u);
					}
				}
				SetField(gunBank.Record, "AutoSound", value3);
				hashSet.Add("AutoSound");
			}
			if (!hashSet.Contains("FireSound") && !hashSet.Contains("AutoSound"))
			{
				ctx.Warn(key + ": у ствола нет звука выстрела без глушителя - свой звук некуда поставить.");
			}
		}
		if (wavPcm2 != null && (num4 == 0 || num4 == 3817852694u))
		{
			ctx.Warn(key + ": у ствола нет звука выстрела с глушителем - свой звук «с глушителем» не ставится.");
			wavPcm2 = null;
		}
		if (hashSet.Count == 0 && wavPcm2 == null)
		{
			foreach (uint item in gunBank.NamesTaken)
			{
				ctx.UsedNames.Remove(item);
			}
			ctx.UsedGameNames.Remove(gunBank.Report.NewSettingsHash);
			ctx.Warn(key + ": ствол пропущен - своему звуку некуда встать.");
			return null;
		}
		uint value4;
		if (wavPcm2 != null)
		{
			uint child2 = AddCustomWave(ctx, gunBank, "suppressed", wavPcm2);
			gunBank.Report.SuppressedStreamId = H("mg_" + key + "_suppressed") & 0x1FFFFFFF;
			if (!IsSilent(ctx, num4))
			{
				uint? num6 = FindRetrigger(ctx, num4);
				if (num6.HasValue)
				{
					uint valueOrDefault4 = num6.GetValueOrDefault();
					value4 = MakeRetrigger(ctx, gunBank, "mgsnd_" + key + "_supp", num4, valueOrDefault4, child2);
					goto IL_08f4;
				}
			}
			value4 = MakeOneShot(ctx, gunBank, "mgsnd_" + key + "_supp", (!IsSilent(ctx, num4)) ? num4 : 0u, child2, 222076216u);
			goto IL_08f4;
		}
		goto IL_0914;
		IL_08f4:
		SetField(gunBank.Record, "SuppressedFireSound", value4);
		hashSet.Add("SuppressedFireSound");
		goto IL_0914;
		IL_0914:
		SetField(gunBank.Record, "BankSound", gunBank.BankSoundHash);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
		if (choice.Tail == GunSoundTail.None)
		{
			foreach (string tailField in TailFields)
			{
				uint num7 = gunBank.Vanilla[tailField];
				if (num7 != 0 && num7 != 3817852694u)
				{
					SetField(gunBank.Record, tailField, 3817852694u);
					hashSet2.Add(tailField);
				}
			}
			gunBank.Report.NulledFields = TailFields.Where(hashSet2.Contains).ToList();
			ctx.Log?.Invoke(key + ": без хвостов - null_sound в [" + string.Join(",", gunBank.Report.NulledFields) + "]");
		}
		HashSet<string> hashSet3 = new HashSet<string>(t.BankDependentFields ?? new List<string>(), StringComparer.Ordinal);
		bool flag = false;
		foreach (PropertyInfo metaHashField2 in GunSoundTargetsGenerator.MetaHashFields)
		{
			string name = metaHashField2.Name;
			if (name == "BankSound" || hashSet.Contains(name) || hashSet2.Contains(name))
			{
				continue;
			}
			uint num8 = gunBank.Vanilla[name];
			if (num8 == 0 || num8 == 3817852694u)
			{
				continue;
			}
			bool flag2 = gunBank.OldBankHash != 0 && Needs(ctx, gunBank, num8, 0);
			if (flag2 != hashSet3.Contains(name))
			{
				ctx.Log?.Invoke($"{key}.{name}: зависимость от банка в игре ({flag2}) не совпала со снимком целей");
			}
			if (flag2)
			{
				flag = true;
				int mark = Mark(gunBank);
				try
				{
					uint value5 = CloneNode(ctx, gunBank, num8, 0, new HashSet<uint>());
					SetField(gunBank.Record, name, value5);
					gunBank.Report.ClonedFields.Add(name);
				}
				catch (CloneImpossibleException ex)
				{
					Rollback(ctx, gunBank, mark);
					FallbackMix(ctx, gunBank, name, num8, ex.Message);
				}
			}
		}
		if (flag)
		{
			CopyVanillaWaves(ctx, gunBank);
		}
		gunBank.Report.CustomFields = hashSet.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		gunBank.Report.ClonedObjects = gunBank.CloneOrder.Count;
		BuildBankAwc(ctx, gunBank);
		return gunBank;
	}

	private static WavPcm LoadCustom(Ctx ctx, string key, string mode, string path)
	{
		WavPcm wavPcm;
		try
		{
			if (!File.Exists(path))
			{
				throw new FileNotFoundException("файл не найден: " + path, path);
			}
			wavPcm = WavPcm.Read(File.ReadAllBytes(path), convert: true);
		}
		catch (WavPcmFormatException ex)
		{
			throw new InvalidDataException($"{key} ({mode}): {ex.Message}", ex);
		}
		catch (FileNotFoundException ex2)
		{
			throw new InvalidDataException($"{key} ({mode}): {ex2.Message}", ex2);
		}
		if (wavPcm.SampleRate > 32000)
		{
			wavPcm = wavPcm.Resample(32000);
		}
		if (wavPcm.DurationMs > 2000)
		{
			ctx.Warn($"{key} ({mode}): звук длиннее {2.0:0.0} с - обрезан.");
			wavPcm = wavPcm.Truncate(2000);
		}
		if (wavPcm.IsEmpty || double.IsNegativeInfinity(wavPcm.PeakDb))
		{
			throw new InvalidDataException(key + " (" + mode + "): звук пустой (тишина).");
		}
		if (wavPcm.PeakDb > -1.5)
		{
			wavPcm = wavPcm.NormalizePeak();
		}
		if ((wavPcm.SampleCount & 1) == 1)
		{
			wavPcm = new WavPcm(wavPcm.SampleRate, ((IEnumerable<short>)wavPcm.Samples).Append((short)0).ToArray());
		}
		return wavPcm;
	}

	private static Dat151WeaponSettings ParseRecord(Ctx ctx, GunSoundWeaponTarget t, byte[] bytes, uint newHash, string newName)
	{
		RelData d = new RelData(ctx.GameScratch)
		{
			Data = bytes,
			DataLength = (uint)bytes.Length,
			NameHash = newHash,
			TypeID = bytes[0]
		};
		using BinaryReader br = new BinaryReader(new MemoryStream(bytes));
		Dat151WeaponSettings dat151WeaponSettings = new Dat151WeaponSettings(d, br);
		if (!Serialize(dat151WeaponSettings).AsSpan().SequenceEqual(bytes))
		{
			throw new InvalidOperationException("Запись " + t.SettingsHash + " не пересобирается побайтно - формат WeaponSettings не поддерживается.");
		}
		dat151WeaponSettings.NameHash = newHash;
		dat151WeaponSettings.Name = newName;
		return dat151WeaponSettings;
	}

	private static Dat151ItemAudioSettings ParseItem(Ctx ctx, string key, GunSoundWeaponTarget t, GunSoundItemTarget it, byte[] bytes, uint newSettings)
	{
		if (bytes.Length == 0 || bytes[0] != 50)
		{
			throw new InvalidOperationException(key + ": " + it.Name + " - не запись ItemAudioSettings.");
		}
		RelData d = new RelData(ctx.GameScratch)
		{
			Data = bytes,
			DataLength = (uint)bytes.Length,
			NameHash = it.HashValue,
			TypeID = bytes[0]
		};
		using BinaryReader br = new BinaryReader(new MemoryStream(bytes));
		Dat151ItemAudioSettings dat151ItemAudioSettings = new Dat151ItemAudioSettings(d, br);
		if (!Serialize(dat151ItemAudioSettings).AsSpan().SequenceEqual(bytes))
		{
			throw new InvalidOperationException(key + ": запись " + it.Name + " не пересобирается побайтно - формат ItemAudioSettings не поддерживается.");
		}
		Dat151ItemAudioSettingsItem[] array = dat151ItemAudioSettings.Weapons?.ToArray() ?? Array.Empty<Dat151ItemAudioSettingsItem>();
		int num = Array.FindIndex(array, (Dat151ItemAudioSettingsItem x) => x.Category.Hash == 1862763509);
		if (num < 0 || array[num].Weapon.Hash != t.SettingsHashValue)
		{
			throw new InvalidOperationException($"{key}: в {it.Name} player-запись {((num < 0) ? "не найдена" : ("ведёт в 0x" + array[num].Weapon.Hash.ToString("X8")))}, а не в {t.SettingsHash}.");
		}
		array[num] = new Dat151ItemAudioSettingsItem
		{
			Category = array[num].Category,
			Weapon = newSettings
		};
		dat151ItemAudioSettings.Weapons = array;
		dat151ItemAudioSettings.NameHash = it.HashValue;
		dat151ItemAudioSettings.Name = it.Name;
		return dat151ItemAudioSettings;
	}

	private static void SetField(Dat151WeaponSettings rec, string field, uint value)
	{
		(typeof(Dat151WeaponSettings).GetProperty(field, BindingFlags.Instance | BindingFlags.Public) ?? throw new ArgumentException("Нет поля " + field)).SetValue(rec, new MetaHash(value));
	}

	private static uint AddCustomWave(Ctx ctx, GunBank gb, string mode, WavPcm wave)
	{
		string s = "mg_" + gb.Key + "_" + mode;
		gb.Waves.Add(new BankWave
		{
			Id = (H(s) & 0x1FFFFFFF),
			Kind = "custom:" + mode,
			Pcm = wave
		});
		uint num = MakeSimple(ctx, gb, "mgsnd_" + gb.Key + "_" + mode, H(s));
		if (gb.BankSoundHash == 0)
		{
			gb.BankSoundHash = num;
		}
		return num;
	}

	private static uint MakeSimple(Ctx ctx, GunBank gb, string name, uint fileName)
	{
		Dat54SimpleSound dat54SimpleSound = new Dat54SimpleSound(ctx.Scratch)
		{
			Header = MinimalHeader(),
			ContainerName = gb.ContainerHash,
			FileName = fileName,
			WaveSlotIndex = 0,
			NameHash = H(name),
			Name = name
		};
		dat54SimpleSound.AudioContainers = new MetaHash[1] { dat54SimpleSound.ContainerName };
		return AddObject(ctx, gb, dat54SimpleSound, name);
	}

	private static uint MakeOneShot(Ctx ctx, GunBank gb, string name, uint rootHash, uint child, uint defaultCategory)
	{
		RelSound relSound = ((rootHash != 0 && ctx.Ix.Sounds.TryGetValue(rootHash, out var value)) ? (value.Data as RelSound) : null);
		Dat54WrapperSound dat54WrapperSound = new Dat54WrapperSound(ctx.Scratch)
		{
			Header = ((relSound?.Header != null) ? CloneHeader(relSound.Header) : CategoryHeader(defaultCategory)),
			ChildSound = child,
			FallBackSound = 0u,
			NameHash = H(name),
			Name = name
		};
		if (relSound is Dat54WrapperSound dat54WrapperSound2)
		{
			dat54WrapperSound.LastPlayTime = dat54WrapperSound2.LastPlayTime;
			dat54WrapperSound.MinRepeatTime = dat54WrapperSound2.MinRepeatTime;
			dat54WrapperSound.VariableCount = dat54WrapperSound2.VariableCount;
			dat54WrapperSound.VariableNames = dat54WrapperSound2.VariableNames?.ToArray() ?? Array.Empty<MetaHash>();
			dat54WrapperSound.VariableValues = dat54WrapperSound2.VariableValues?.ToArray() ?? Array.Empty<byte>();
		}
		else
		{
			dat54WrapperSound.VariableCount = 0;
			dat54WrapperSound.VariableNames = Array.Empty<MetaHash>();
			dat54WrapperSound.VariableValues = Array.Empty<byte>();
		}
		dat54WrapperSound.ChildSoundsHashes = new MetaHash[2] { dat54WrapperSound.ChildSound, dat54WrapperSound.FallBackSound };
		return AddObject(ctx, gb, dat54WrapperSound, name);
	}

	private static uint MakeRetrigger(Ctx ctx, GunBank gb, string name, uint rootHash, uint roHash, uint child)
	{
		Dat54RetriggeredOverlappedSound dat54RetriggeredOverlappedSound = (Dat54RetriggeredOverlappedSound)ctx.Ix.Sounds[roHash].Data;
		Dat54RetriggeredOverlappedSound dat54RetriggeredOverlappedSound2 = new Dat54RetriggeredOverlappedSound(ctx.Scratch)
		{
			Header = CloneHeader(dat54RetriggeredOverlappedSound.Header),
			LoopCount = dat54RetriggeredOverlappedSound.LoopCount,
			LoopCountVariance = dat54RetriggeredOverlappedSound.LoopCountVariance,
			DelayTime = dat54RetriggeredOverlappedSound.DelayTime,
			DelayTimeVariance = dat54RetriggeredOverlappedSound.DelayTimeVariance,
			LoopCountVariable = dat54RetriggeredOverlappedSound.LoopCountVariable,
			DelayTimeVariable = dat54RetriggeredOverlappedSound.DelayTimeVariable,
			StartSound = child,
			RetriggerSound = child,
			StopSound = 3817852694u,
			NameHash = H(name),
			Name = name
		};
		dat54RetriggeredOverlappedSound2.ChildSoundsHashes = new MetaHash[3] { dat54RetriggeredOverlappedSound2.StartSound, dat54RetriggeredOverlappedSound2.RetriggerSound, dat54RetriggeredOverlappedSound2.StopSound };
		if (roHash != rootHash)
		{
			ctx.Log?.Invoke($"{gb.Key}: {name} - ретриггер вложен в 0x{rootHash:X8}, взят 0x{roHash:X8} (задержка {dat54RetriggeredOverlappedSound.DelayTime} мс)");
		}
		return AddObject(ctx, gb, dat54RetriggeredOverlappedSound2, name);
	}

	private static uint AddObject(Ctx ctx, GunBank gb, RelData obj, string name)
	{
		uint num = obj.NameHash;
		TakeName(ctx, gb, num, name);
		RelData relData = ReparseDat54(Serialize(obj), num);
		relData.Name = name;
		gb.Objects.Add(relData);
		return num;
	}

	private static void TakeName(Ctx ctx, GunBank gb, uint h, string name)
	{
		if (h == 0 || h == 3817852694u || ctx.Ix.Sounds.ContainsKey(h))
		{
			throw new InvalidOperationException($"Имя {name} (0x{h:X8}) совпало с ванильным звуком.");
		}
		if (!ctx.UsedNames.Add(h))
		{
			throw new InvalidOperationException($"Имя {name} (0x{h:X8}) занято дважды.");
		}
		gb.NamesTaken.Add(h);
	}

	private static RelSoundHeader MinimalHeader()
	{
		return ReadHeader(new byte[4]);
	}

	private static RelSoundHeader CategoryHeader(uint category)
	{
		byte[] array = new byte[8];
		BinaryPrimitives.WriteUInt32LittleEndian(array, 32768u);
		BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(4), category);
		return ReadHeader(array);
	}

	private static RelSoundHeader ReadHeader(byte[] b)
	{
		using BinaryReader br = new BinaryReader(new MemoryStream(b));
		return new RelSoundHeader(br);
	}

	private static RelSoundHeader CloneHeader(RelSoundHeader h)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter bw = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			h.Write(bw);
		}
		return ReadHeader(memoryStream.ToArray());
	}

	internal static byte[] Serialize(RelData d)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter bw = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			d.Write(bw);
		}
		return memoryStream.ToArray();
	}

	private static RelData ReparseDat54(byte[] item, uint nameHash)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			binaryWriter.Write(54u);
			binaryWriter.Write((uint)(4 + item.Length));
			binaryWriter.Write(33285687u);
			binaryWriter.Write(item);
			binaryWriter.Write(4u);
			binaryWriter.Write(0u);
			binaryWriter.Write(1u);
			binaryWriter.Write(nameHash);
			binaryWriter.Write(4u);
			binaryWriter.Write((uint)item.Length);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
		}
		RelFile relFile = new RelFile();
		relFile.Load(memoryStream.ToArray(), new RpfBinaryFileEntry
		{
			Name = "mgsnd_item.dat54.rel"
		});
		if (relFile.RelDatas == null || relFile.RelDatas.Length != 1)
		{
			throw new InvalidOperationException($"Объект 0x{nameHash:X8} не разобрался");
		}
		return relFile.RelDatas[0];
	}

	private static bool IsSilent(Ctx ctx, uint h)
	{
		if (h == 0 || h == 3817852694u)
		{
			return true;
		}
		if (!ctx.Ix.Sounds.TryGetValue(h, out var value))
		{
			return true;
		}
		if (ctx.Ix.Leaves(h).Count > 0)
		{
			return false;
		}
		return (value.Data.GetSoundHashes() ?? Array.Empty<MetaHash>()).All((MetaHash k) => k.Hash == 0 || k.Hash == 3817852694u);
	}

	private static uint? FindRetrigger(Ctx ctx, uint h)
	{
		Queue<(uint, int)> queue = new Queue<(uint, int)>();
		HashSet<uint> hashSet = new HashSet<uint>();
		queue.Enqueue((h, 0));
		while (queue.Count > 0)
		{
			var (num, num2) = queue.Dequeue();
			if (num == 0 || num2 > 6 || !hashSet.Add(num) || !ctx.Ix.Sounds.TryGetValue(num, out var value))
			{
				continue;
			}
			if (value.Data is Dat54RetriggeredOverlappedSound)
			{
				return num;
			}
			if (!(value.Data is Dat54SimpleSound))
			{
				MetaHash[] array = value.Data.GetSoundHashes() ?? Array.Empty<MetaHash>();
				foreach (MetaHash metaHash in array)
				{
					queue.Enqueue((metaHash.Hash, num2 + 1));
				}
			}
		}
		return null;
	}

	private static bool Needs(Ctx ctx, GunBank gb, uint h, int depth)
	{
		if (h == 0 || h == 3817852694u || depth > 32)
		{
			return false;
		}
		if (gb.NeedsMemo.TryGetValue(h, out var value))
		{
			return value;
		}
		gb.NeedsMemo[h] = false;
		if (!ctx.Ix.Sounds.TryGetValue(h, out var value2))
		{
			return false;
		}
		bool flag;
		if (value2.Data is Dat54SimpleSound { ContainerName: var containerName })
		{
			flag = containerName.Hash == gb.OldBankHash;
		}
		else
		{
			flag = false;
			MetaHash[] array = value2.Data.GetSoundHashes() ?? Array.Empty<MetaHash>();
			foreach (MetaHash metaHash in array)
			{
				if (Needs(ctx, gb, metaHash.Hash, depth + 1))
				{
					flag = true;
					break;
				}
			}
		}
		gb.NeedsMemo[h] = flag;
		return flag;
	}

	private static uint CloneNode(Ctx ctx, GunBank gb, uint h, int depth, HashSet<uint> stack)
	{
		if (gb.CloneMap.TryGetValue(h, out var value))
		{
			return value;
		}
		if (depth > 32)
		{
			throw new CloneImpossibleException("слишком глубокое дерево");
		}
		if (!stack.Add(h))
		{
			throw new CloneImpossibleException($"цикл в дереве на 0x{h:X8}");
		}
		try
		{
			if (!ctx.Ix.Sounds.TryGetValue(h, out var value2) || !(value2.Data is RelSound { Header: not null } relSound))
			{
				throw new CloneImpossibleException($"узел 0x{h:X8} не найден");
			}
			if (relSound.GetType() == typeof(Dat54Sound) || relSound.Data == null)
			{
				throw new CloneImpossibleException($"узел 0x{h:X8} неизвестного типа {relSound.TypeID}");
			}
			string value3 = (relSound as Dat54Sound)?.Type.ToString() ?? relSound.GetType().Name;
			if (!Serialize(relSound).AsSpan().SequenceEqual(relSound.Data))
			{
				throw new CloneImpossibleException($"узел 0x{h:X8} ({value3}) не пересобирается побайтно");
			}
			Dictionary<uint, uint> dictionary = new Dictionary<uint, uint>();
			MetaHash[] array = relSound.GetSoundHashes() ?? Array.Empty<MetaHash>();
			for (int i = 0; i < array.Length; i++)
			{
				MetaHash metaHash = array[i];
				if (metaHash.Hash != 0 && !dictionary.ContainsKey(metaHash.Hash) && Needs(ctx, gb, metaHash.Hash, 0))
				{
					dictionary[metaHash.Hash] = CloneNode(ctx, gb, metaHash.Hash, depth + 1, stack);
				}
			}
			byte[] array2 = relSound.Data.ToArray();
			int num = (int)(1 + relSound.Header.CalcHeaderLength());
			HashSet<uint> hashSet = new HashSet<uint>();
			uint[] array3 = relSound.GetHashTableOffsets() ?? Array.Empty<uint>();
			foreach (uint num2 in array3)
			{
				int num3 = num + (int)num2;
				if (num3 < num || num3 + 4 > array2.Length)
				{
					throw new CloneImpossibleException($"узел 0x{h:X8} ({value3}): ссылка за пределами записи");
				}
				uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(num3));
				if (dictionary.TryGetValue(num4, out var value4))
				{
					BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(num3), value4);
					hashSet.Add(num4);
				}
			}
			foreach (uint key in dictionary.Keys)
			{
				if (!hashSet.Contains(key))
				{
					throw new CloneImpossibleException($"узел 0x{h:X8} ({value3}): ребёнок 0x{key:X8} не в таблице ссылок");
				}
			}
			uint num5 = 0u;
			if (relSound is Dat54SimpleSound { ContainerName: var containerName } dat54SimpleSound && containerName.Hash == gb.OldBankHash)
			{
				uint[] packTableOffsets = relSound.GetPackTableOffsets();
				if (packTableOffsets == null || packTableOffsets.Length != 1)
				{
					throw new CloneImpossibleException($"лист 0x{h:X8}: нет ссылки на банк");
				}
				int num6 = num + (int)packTableOffsets[0];
				if (num6 + 9 > array2.Length || BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(num6)) != gb.OldBankHash)
				{
					throw new CloneImpossibleException($"лист 0x{h:X8}: банк не на своём месте");
				}
				BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(num6), gb.ContainerHash);
				array2[num6 + 8] = 0;
				num5 = dat54SimpleSound.FileName.Hash & 0x1FFFFFFF;
			}
			string text = $"mgsnd_{gb.Key}_c_{h:x8}";
			uint num7 = H(text);
			TakeName(ctx, gb, num7, text);
			RelData relData = ReparseDat54(array2, num7);
			if (relData.GetType() != relSound.GetType() || !Serialize(relData).AsSpan().SequenceEqual(array2))
			{
				throw new CloneImpossibleException($"копия узла 0x{h:X8} ({value3}) не пересобирается");
			}
			relData.Name = text;
			gb.Objects.Add(relData);
			gb.CloneMap[h] = num7;
			gb.CloneOrder.Add(h);
			if (num5 != 0 && gb.NeededSet.Add(num5))
			{
				gb.NeededStreams.Add(num5);
			}
			return num7;
		}
		finally
		{
			stack.Remove(h);
		}
	}

	private static int Mark(GunBank gb)
	{
		return gb.Objects.Count;
	}

	private static void Rollback(Ctx ctx, GunBank gb, int mark)
	{
		HashSet<uint> removed = gb.Objects.Skip(mark).Select((Func<RelData, uint>)((RelData o) => o.NameHash)).ToHashSet();
		gb.Objects.RemoveRange(mark, gb.Objects.Count - mark);
		foreach (uint item2 in removed)
		{
			ctx.UsedNames.Remove(item2);
		}
		gb.NamesTaken.RemoveAll(removed.Contains);
		foreach (uint item3 in gb.CloneOrder.Where((uint s) => removed.Contains(gb.CloneMap[s])).ToList())
		{
			gb.CloneMap.Remove(item3);
			gb.CloneOrder.Remove(item3);
		}
		gb.NeededStreams.Clear();
		gb.NeededSet.Clear();
		foreach (RelData @object in gb.Objects)
		{
			if (@object is Dat54SimpleSound { ContainerName: var containerName } dat54SimpleSound && containerName.Hash == gb.ContainerHash && gb.CloneMap.ContainsValue(@object.NameHash))
			{
				uint item = dat54SimpleSound.FileName.Hash & 0x1FFFFFFF;
				if (gb.NeededSet.Add(item))
				{
					gb.NeededStreams.Add(item);
				}
			}
		}
	}

	private static void FallbackMix(Ctx ctx, GunBank gb, string field, uint h, string why)
	{
		WavPcm wavPcm = null;
		try
		{
			wavPcm = ctx.Renderer.Render(h);
		}
		catch (Exception ex)
		{
			why = why + "; сводка: " + ex.Message;
		}
		if (wavPcm != null)
		{
			wavPcm = wavPcm.TrimSilence();
		}
		if (wavPcm == null || wavPcm.IsEmpty)
		{
			ctx.Warn($"{gb.Key}.{field}: дерево не копируется ({why}) и не сводится - это поле онемеет.");
			gb.Report.MutedFields.Add(field);
			return;
		}
		if (wavPcm.DurationMs > 3000)
		{
			wavPcm = wavPcm.Truncate(3000, 10.0);
		}
		if ((wavPcm.SampleCount & 1) == 1)
		{
			wavPcm = new WavPcm(wavPcm.SampleRate, ((IEnumerable<short>)wavPcm.Samples).Append((short)0).ToArray());
		}
		string s = "mg_" + gb.Key + "_mix_" + field.ToLowerInvariant();
		uint num = H(s) & 0x1FFFFFFF;
		gb.Waves.Add(new BankWave
		{
			Id = num,
			Kind = "mix:" + field,
			Pcm = wavPcm
		});
		uint child = MakeSimple(ctx, gb, "mgsnd_" + gb.Key + "_mix_" + field.ToLowerInvariant(), H(s));
		uint? num2 = FindRetrigger(ctx, h);
		uint num3;
		if (num2.HasValue)
		{
			uint valueOrDefault = num2.GetValueOrDefault();
			num3 = MakeRetrigger(ctx, gb, "mgsnd_" + gb.Key + "_mixw_" + field.ToLowerInvariant(), h, valueOrDefault, child);
		}
		else
		{
			num3 = MakeOneShot(ctx, gb, "mgsnd_" + gb.Key + "_mixw_" + field.ToLowerInvariant(), h, child, 2154965674u);
		}
		uint value = num3;
		SetField(gb.Record, field, value);
		gb.Report.MixedFields.Add(field);
		gb.Report.MixStreamIds[field] = num;
		ctx.Warn($"{gb.Key}.{field}: дерево не копируется ({why}) - сведено в одну волну.");
	}

	private static void CopyVanillaWaves(Ctx ctx, GunBank gb)
	{
		if (gb.NeededStreams.Count == 0)
		{
			return;
		}
		AwcFile awcFile = ctx.Renderer.GetAwc(gb.OldBank) ?? throw new InvalidOperationException(gb.Key + ": банк " + gb.OldBank + " не читается из игры - проверьте файлы GTA.");
		foreach (uint id in gb.NeededStreams)
		{
			AwcStream value = null;
			awcFile.StreamDict?.TryGetValue(id, out value);
			if (value == null)
			{
				value = awcFile.Streams?.FirstOrDefault((AwcStream s) => (s.Hash.Hash & 0x1FFFFFFF) == id);
			}
			if (value == null)
			{
				ctx.Warn($"{gb.Key}: в банке {gb.OldBank} нет волны 0x{id:X8} (в игре она тоже молчит).");
				continue;
			}
			if (gb.Waves.Any((BankWave w) => w.Id == id))
			{
				throw new InvalidOperationException($"{gb.Key}: id волны 0x{id:X8} совпал со своим звуком.");
			}
			byte[] array = value.GetPcmData() ?? Array.Empty<byte>();
			int sampleRate = ((value.SamplesPerSecond > 0) ? value.SamplesPerSecond : 32000);
			AwcFormatChunk formatChunk = value.FormatChunk;
			List<AwcChunk> list = value.Chunks?.Where((AwcChunk c) => c != null && !(c is AwcDataChunk) && !(c is AwcFormatChunk) && !(c is AwcPeakChunk)).ToList();
			if (list != null && list.Count > 0)
			{
				ctx.Log?.Invoke($"{gb.Key}: у волны 0x{id:X8} есть блоки {string.Join(",", list.Select((AwcChunk c) => c.ChunkInfo?.Type))} - не переносятся");
			}
			gb.Waves.Add(new BankWave
			{
				Id = id,
				Kind = "copy",
				Pcm = WavPcm.FromPcmBytes(sampleRate, array.AsSpan(0, array.Length & -2)),
				Headroom = (formatChunk?.Headroom ?? (-200)),
				LoopPoint = (formatChunk?.LoopPoint ?? (-1)),
				LoopBegin = (formatChunk?.LoopBegin ?? 0),
				LoopEnd = (formatChunk?.LoopEnd ?? 0),
				PlayBegin = (formatChunk?.PlayBegin ?? 0),
				PlayEnd = (formatChunk?.PlayEnd ?? 0),
				HasPeak = (formatChunk?.Peak.HasValue ?? true),
				PeakHigh = ((formatChunk?.Peak).GetValueOrDefault() & 0xFFFF0000u)
			});
			gb.Report.CopiedStreamIds.Add(id);
		}
	}

	private static void BuildBankAwc(Ctx ctx, GunBank gb)
	{
		IGrouping<uint, BankWave> grouping = (from w in gb.Waves
			group w by w.Id).FirstOrDefault((IGrouping<uint, BankWave> g) => g.Count() > 1);
		if (grouping != null)
		{
			throw new InvalidOperationException($"{gb.Key}: две волны банка с одним id 0x{grouping.Key:X8} ({string.Join(", ", grouping.Select((BankWave w) => w.Kind))}).");
		}
		int bytes = 0;
		int? num = null;
		Dictionary<(uint, int), WavPcm> cache = new Dictionary<(uint, int), WavPcm>();
		int[] rateCaps = RateCaps;
		for (int num2 = 0; num2 < rateCaps.Length; num2++)
		{
			int cap = rateCaps[num2];
			int num3 = ((gb.Waves.Count != 0) ? gb.Waves.Max((BankWave w) => (cap <= 0) ? w.Pcm.SampleRate : Math.Min(w.Pcm.SampleRate, cap)) : 0);
			if (cap > 0 && num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				if (num3 == valueOrDefault)
				{
					continue;
				}
			}
			num = num3;
			byte[] array = WriteAwc(gb, cap, cache);
			bytes = array.Length;
			if (array.Length <= 383588)
			{
				gb.Awc = array;
				gb.Report.Bytes = array.Length;
				gb.Report.SampleRateCap = cap;
				if (cap > 0)
				{
					ctx.Warn($"{gb.Key}: банк ужат до {cap / 1000} кГц, чтобы влезть в слот оружия ({array.Length:N0} Б).");
				}
				return;
			}
			ctx.Log?.Invoke($"{gb.Key}: банк {array.Length:N0} Б при пределе {383588:N0} (частота {((cap == 0) ? "исходная" : (cap + " Гц"))})");
		}
		throw new GunSoundBudgetException(gb.Key, bytes);
	}

	private static byte[] WriteAwc(GunBank gb, int cap, Dictionary<(uint, int), WavPcm> cache)
	{
		AwcFile awcFile = new AwcFile
		{
			Magic = 1413563457u,
			Version = 1,
			Flags = 65289,
			WholeFileEncrypted = true
		};
		List<AwcStream> list = new List<AwcStream>();
		foreach (BankWave wave in gb.Waves)
		{
			WavPcm wavPcm = wave.Pcm;
			double num = 1.0;
			if (cap > 0 && wavPcm.SampleRate > cap)
			{
				if (!cache.TryGetValue((wave.Id, cap), out WavPcm value))
				{
					value = wavPcm.Resample(cap);
					if ((value.SampleCount & 1) == 1)
					{
						value = new WavPcm(value.SampleRate, ((IEnumerable<short>)value.Samples).Append((short)0).ToArray());
					}
					cache[(wave.Id, cap)] = value;
				}
				num = (double)cap / (double)wavPcm.SampleRate;
				wavPcm = value;
			}
			AwcStream awcStream = new AwcStream(awcFile);
			awcStream.StreamInfo.Id = wave.Id;
			AwcDataChunk awcDataChunk = (AwcDataChunk)AwcStream.CreateChunk(new AwcChunkInfo
			{
				Type = AwcChunkType.data
			});
			awcDataChunk.Data = wavPcm.ToPcmBytes();
			AwcFormatChunk awcFormatChunk = (AwcFormatChunk)AwcStream.CreateChunk(new AwcChunkInfo
			{
				Type = AwcChunkType.format
			});
			awcFormatChunk.Samples = (uint)wavPcm.SampleCount;
			awcFormatChunk.LoopPoint = ((wave.LoopPoint < 0) ? (-1) : ((int)Math.Round((double)wave.LoopPoint * num)));
			awcFormatChunk.SamplesPerSecond = (ushort)wavPcm.SampleRate;
			awcFormatChunk.Headroom = wave.Headroom;
			awcFormatChunk.LoopBegin = (ushort)Math.Round((double)(int)wave.LoopBegin * num);
			awcFormatChunk.LoopEnd = (ushort)Math.Round((double)(int)wave.LoopEnd * num);
			awcFormatChunk.PlayBegin = wave.PlayBegin;
			awcFormatChunk.PlayEnd = (ushort)Math.Round((double)(int)wave.PlayEnd * num);
			awcFormatChunk.Codec = AwcCodecType.PCM;
			awcFormatChunk.Peak = (wave.HasPeak ? new uint?(wave.PeakHigh) : ((uint?)null));
			awcStream.Chunks = new AwcChunk[2] { awcDataChunk, awcFormatChunk };
			awcStream.ExpandChunks();
			list.Add(awcStream);
		}
		awcFile.Streams = list.OrderBy((AwcStream s) => s.Hash.Hash).ToArray();
		awcFile.StreamCount = awcFile.Streams.Length;
		awcFile.BuildPeakChunks();
		AwcStream[] streams = awcFile.Streams;
		foreach (AwcStream obj in streams)
		{
			obj.Chunks = obj.Chunks.OrderBy((AwcChunk c) => (!(c is AwcPeakChunk)) ? ((c is AwcDataChunk) ? 1 : 2) : 0).ToArray();
		}
		awcFile.BuildChunkIndices();
		awcFile.BuildStreamInfos();
		awcFile.BuildStreamDict();
		return awcFile.Save();
	}

	private static GunSoundPayload Assemble(Ctx ctx, List<GunBank> banks)
	{
		GunSoundPayload gunSoundPayload = new GunSoundPayload();
		foreach (string group in GunSoundGroups.All)
		{
			List<GunBank> list = banks.Where((GunBank b) => b.Layout.Group == group).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			GunSoundGroupLayout layout = GunSoundPackLayout.For(group);
			GunSoundPayloadGroup gunSoundPayloadGroup = new GunSoundPayloadGroup
			{
				Group = group
			};
			RelFile relFile = new RelFile
			{
				RelType = RelDatFileType.Dat151,
				DataUnkVal = 8751734u,
				NameTable = null
			};
			RelData[] array = list.SelectMany((GunBank b) => new RelData[2] { b.Item, b.Record }).ToArray();
			RelData[] array2 = array;
			for (int num = 0; num < array2.Length; num++)
			{
				array2[num].Rel = relFile;
			}
			relFile.RelDatas = array;
			relFile.RelDatasSorted = array.ToArray();
			relFile.RelDataDict = ((IEnumerable<RelData>)array).ToDictionary((Func<RelData, uint>)((RelData r) => r.NameHash), (Func<RelData, RelData>)((RelData r) => r));
			gunSoundPayloadGroup.Dat151 = relFile.Save() ?? throw new InvalidOperationException("dat151 не собрался");
			RelFile relFile2 = new RelFile
			{
				RelType = RelDatFileType.Dat54DataEntries,
				DataUnkVal = 33285687u
			};
			RelData[] array3 = list.SelectMany((GunBank b) => b.Objects).ToArray();
			array2 = array3;
			for (int num = 0; num < array2.Length; num++)
			{
				array2[num].Rel = relFile2;
			}
			relFile2.RelDatas = array3;
			relFile2.RelDatasSorted = array3.ToArray();
			relFile2.RelDataDict = ((IEnumerable<RelData>)array3).ToDictionary((Func<RelData, uint>)((RelData o) => o.NameHash), (Func<RelData, RelData>)((RelData o) => o));
			relFile2.NameTable = list.Select((GunBank b) => layout.NameTableEntry(b.Key)).ToArray();
			gunSoundPayloadGroup.Dat54 = relFile2.Save() ?? throw new InvalidOperationException("dat54 не собрался");
			foreach (GunBank item in list)
			{
				gunSoundPayloadGroup.Awcs[item.Report.FileName] = item.Awc;
				gunSoundPayloadGroup.Guns.Add(item.Key);
			}
			gunSoundPayload.Groups.Add(gunSoundPayloadGroup);
		}
		foreach (GunBank bank in banks)
		{
			gunSoundPayload.BankBytes[bank.Key] = bank.Awc.Length;
			gunSoundPayload.Banks[bank.Key] = bank.Report;
			gunSoundPayload.Guns.Add(bank.Key);
		}
		gunSoundPayload.Warnings.AddRange(ctx.Warnings);
		return gunSoundPayload;
	}
}
