using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public static class AmbientReplaceService
{
	private sealed record PendingWrite(string Container, GunSoundArchiveRef At, byte[] Bytes, AmbientPendingBank Entry);

	private enum Outcome
	{
		Landed,
		NotLanded,
		Unknown,
		Gone
	}

	private sealed class BankStep
	{
		public List<string> Warnings { get; } = new List<string>();

		public GunSoundArchiveRef? At { get; set; }

		public byte[]? Write { get; set; }

		public AmbientPendingBank? Entry { get; set; }

		public AmbientBankRecord? Record { get; set; }

		public bool Drop { get; set; }

		public bool NoBackup { get; set; }
	}

	public const string StateFileName = "replace.json";

	public const int MaxInputSeconds = 60;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static readonly int[] RetryMs = new int[5] { 50, 100, 200, 400, 800 };

	public const string BackupSuffix = ".bak";

	private const int MoveFileReplaceExisting = 1;

	private const int MoveFileWriteThrough = 8;

	private static readonly Regex ContentNamed = new Regex("^[0-9a-f]{16}-([0-9a-f]{16})\\.awc$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static string WavesDir(string root)
	{
		return Path.Combine(root, "waves");
	}

	public static string BanksDir(string root)
	{
		return Path.Combine(root, "banks");
	}

	public static AmbientReplaceState ReadState(string root)
	{
		string text = Path.Combine(root, "replace.json");
		int num = 0;
		string text3;
		string text2;
		while (true)
		{
			text2 = null;
			try
			{
				text3 = ReadText(text);
				AmbientReplaceState ambientReplaceState = Parse(text3);
				if (ambientReplaceState != null)
				{
					return ambientReplaceState;
				}
				text2 = ReadText(text + ".bak");
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
			{
				if (num >= RetryMs.Length)
				{
					throw new AmbientJournalException(ex);
				}
				Thread.Sleep(RetryMs[num]);
				goto IL_00ac;
			}
			break;
			IL_00ac:
			num++;
		}
		if (text3 == null && text2 == null)
		{
			return new AmbientReplaceState();
		}
		return Parse(text2) ?? throw AmbientJournalException.DamagedJournal();
	}

	private static string? ReadText(string path)
	{
		if (!File.Exists(path))
		{
			return null;
		}
		using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using StreamReader streamReader = new StreamReader(stream);
		return streamReader.ReadToEnd();
	}

	private static AmbientReplaceState? Parse(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		AmbientReplaceState ambientReplaceState;
		try
		{
			ambientReplaceState = JsonSerializer.Deserialize<AmbientReplaceState>(text, Json);
		}
		catch (JsonException)
		{
			return null;
		}
		if (ambientReplaceState == null)
		{
			return null;
		}
		AmbientReplaceState ambientReplaceState2 = ambientReplaceState;
		if (ambientReplaceState2.Waves == null)
		{
			Dictionary<string, AmbientReplaceEntry> dictionary = (ambientReplaceState2.Waves = new Dictionary<string, AmbientReplaceEntry>(StringComparer.OrdinalIgnoreCase));
		}
		ambientReplaceState2 = ambientReplaceState;
		if (ambientReplaceState2.Silence == null)
		{
			List<string> list = (ambientReplaceState2.Silence = new List<string>());
		}
		ambientReplaceState2 = ambientReplaceState;
		if (ambientReplaceState2.Banks == null)
		{
			Dictionary<string, AmbientBankRecord> dictionary3 = (ambientReplaceState2.Banks = new Dictionary<string, AmbientBankRecord>(StringComparer.OrdinalIgnoreCase));
		}
		ambientReplaceState2 = ambientReplaceState;
		if (ambientReplaceState2.Pending == null)
		{
			Dictionary<string, AmbientPendingBank> dictionary5 = (ambientReplaceState2.Pending = new Dictionary<string, AmbientPendingBank>(StringComparer.OrdinalIgnoreCase));
		}
		ambientReplaceState2 = ambientReplaceState;
		if (ambientReplaceState2.Retry == null)
		{
			List<string> list = (ambientReplaceState2.Retry = new List<string>());
		}
		return ambientReplaceState;
	}

	public static void WriteState(string root, AmbientReplaceState s)
	{
		byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(s, Json);
		int num = 0;
		while (true)
		{
			try
			{
				Directory.CreateDirectory(root);
				string text = Path.Combine(root, "replace.json");
				WriteDurable(text + ".tmp", bytes);
				MoveDurable(text + ".tmp", text);
				try
				{
					File.Copy(text, text + ".bak", overwrite: true);
					break;
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
					break;
				}
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
			{
				if (num >= RetryMs.Length)
				{
					throw new AmbientJournalException(ex2);
				}
				Thread.Sleep(RetryMs[num]);
			}
			num++;
		}
	}

	private static void WriteDurable(string path, byte[] bytes)
	{
		using FileStream fileStream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.WriteThrough);
		fileStream.Write(bytes, 0, bytes.Length);
		fileStream.Flush(flushToDisk: true);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "MoveFileExW", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool MoveFileEx(string existing, string replacement, int flags);

	private static void MoveDurable(string from, string to)
	{
		if (!OperatingSystem.IsWindows())
		{
			File.Move(from, to, overwrite: true);
		}
		else if (!MoveFileEx(from, to, 9))
		{
			int lastWin32Error = Marshal.GetLastWin32Error();
			string message = new Win32Exception(lastWin32Error).Message + " " + to;
			if (lastWin32Error == 5)
			{
				throw new UnauthorizedAccessException(message);
			}
			throw new IOException(message, -2147024896 | (lastWin32Error & 0xFFFF));
		}
	}

	private static bool TryWriteState(string root, AmbientReplaceState s, out Exception? error)
	{
		try
		{
			WriteState(root, s);
			error = null;
			return true;
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			error = ex;
			return false;
		}
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	public static List<AmbientWave> Waves(GunSoundGameIndex gi, AmbientChannelPlan plan, Func<string, AwcFile?> bank)
	{
		List<AmbientWave> list = new List<AmbientWave>();
		HashSet<GunSoundWaveKey> hashSet = new HashSet<GunSoundWaveKey>();
		foreach (uint target in plan.Targets)
		{
			foreach (GunSoundLeaf item2 in gi.Leaves(target))
			{
				if (item2.Container == null)
				{
					continue;
				}
				GunSoundWaveKey item = new GunSoundWaveKey(item2.Container.ToLowerInvariant(), item2.StreamId & 0x1FFFFFFF);
				if (!hashSet.Add(item))
				{
					continue;
				}
				AwcFile awcFile = bank(item2.Container);
				AwcStream awcStream = ((awcFile == null) ? null : AwcWaveReplacer.FindStream(awcFile, item.StreamId));
				if (awcStream == null)
				{
					list.Add(new AmbientWave(item.ToString(), item.Container, item.StreamId, 0, 0, Replaceable: false, "missing"));
					continue;
				}
				int samplesPerSecond = awcStream.SamplesPerSecond;
				int durationMs = ((samplesPerSecond > 0) ? ((int)Math.Round((double)awcStream.SampleCount * 1000.0 / (double)samplesPerSecond)) : 0);
				if (awcStream.StreamFormat != null || awcStream.FormatChunk == null)
				{
					list.Add(new AmbientWave(item.ToString(), item.Container, item.StreamId, samplesPerSecond, durationMs, Replaceable: false, "multichannel"));
					continue;
				}
				AwcCodecType codec = awcStream.FormatChunk.Codec;
				bool flag = ((codec == AwcCodecType.PCM || codec == AwcCodecType.ADPCM) ? true : false);
				bool flag2 = flag;
				list.Add(new AmbientWave(item.ToString(), item.Container, item.StreamId, samplesPerSecond, durationMs, flag2, flag2 ? null : "codec"));
			}
		}
		return list;
	}

	public static WavPcm Fit(WavPcm mine, WavPcm original, int streamRate, out bool trimmed)
	{
		WavPcm wavPcm = mine.TrimSilence();
		if (wavPcm.IsEmpty)
		{
			throw new WavPcmFormatException(Loc.T("errors.ambientReplace.silent"));
		}
		int num = ((streamRate >= 1000) ? streamRate : wavPcm.SampleRate);
		if (wavPcm.SampleRate != num)
		{
			wavPcm = wavPcm.Resample(num);
		}
		int val = ((original.SampleRate == wavPcm.SampleRate) ? original.SampleCount : ((int)Math.Floor(original.DurationSeconds * (double)wavPcm.SampleRate)));
		trimmed = wavPcm.SampleCount > Math.Max(1, val);
		if (trimmed)
		{
			wavPcm = CutWithFade(wavPcm, Math.Max(1, val), 30.0);
		}
		double peakDb = ((original.IsEmpty || double.IsNegativeInfinity(original.PeakDb)) ? (-1.5) : Math.Min(-1.0, original.PeakDb));
		return wavPcm.NormalizePeak(peakDb);
	}

	private static WavPcm CutWithFade(WavPcm w, int samples, double fadeMs)
	{
		short[] array = w.Samples.AsSpan(0, samples).ToArray();
		int num = Math.Min(samples, (int)((double)w.SampleRate * fadeMs / 1000.0));
		for (int i = 0; i < num; i++)
		{
			array[samples - 1 - i] = (short)((double)array[samples - 1 - i] * ((double)i / (double)num));
		}
		return new WavPcm(w.SampleRate, array);
	}

	public static (WavPcm Wave, int StreamRate)? Original(GunSoundGameIndex gi, GunSoundWaveKey key)
	{
		byte[] array = gi.ReadContainer(key.Container);
		if (array != null)
		{
			return Original(AwcWaveReplacer.Load(array, key.Container + ".awc"), key);
		}
		return null;
	}

	public static (WavPcm Wave, int StreamRate)? Original(AwcFile awc, GunSoundWaveKey key)
	{
		AwcStream awcStream = AwcWaveReplacer.FindStream(awc, key.StreamId);
		WavPcm wavPcm = AwcWaveReplacer.ReadWave(awc, key.StreamId);
		if (awcStream != null && wavPcm != null)
		{
			return (wavPcm, awcStream.SamplesPerSecond);
		}
		return null;
	}

	public static byte[]? BaseBank(string root, AmbientReplaceState state, string container, Func<string, byte[]?> live, Func<GunSoundArchiveRef, byte[]?> read)
	{
		AmbientBankRecord ambientBankRecord = FindRecord(state, container);
		AmbientPendingBank ambientPendingBank = FindPending(state, container);
		if (ambientPendingBank != null || ambientBankRecord != null)
		{
			byte[] array;
			try
			{
				array = read((ambientPendingBank != null) ? At(ambientPendingBank) : At(ambientBankRecord));
			}
			catch
			{
				array = null;
			}
			switch ((ambientPendingBank == null) ? Outcome.NotLanded : Judge(root, ambientPendingBank, ambientBankRecord, array).Outcome)
			{
			case Outcome.Landed:
			{
				byte[] array2;
				if (!ambientPendingBank.Restore)
				{
					array2 = ReadPrev(root, ambientPendingBank.Prev);
					if (array2 == null)
					{
						return array;
					}
				}
				else
				{
					array2 = array;
				}
				return array2;
			}
			case Outcome.Unknown:
				return ReadPrev(root, ambientPendingBank.Prev) ?? ((ambientBankRecord != null) ? ReadPrev(root, ambientBankRecord.Prev) : null) ?? array ?? live(container);
			}
			if (array != null)
			{
				if (ambientBankRecord == null || !(Sha(array) == ambientBankRecord.Sha))
				{
					return array;
				}
				return ReadPrev(root, ambientBankRecord.Prev) ?? array;
			}
		}
		return live(container);
	}

	public static (WavPcm Wave, int StreamRate)? PreModOriginal(string root, AmbientReplaceState state, GunSoundWaveKey key, Func<string, byte[]?> live, Func<GunSoundArchiveRef, byte[]?> read)
	{
		byte[] array = BaseBank(root, state, key.Container, live, read);
		if (array == null)
		{
			return null;
		}
		return Original(AwcWaveReplacer.Load(array, key.Container + ".awc"), key);
	}

	public static string SaveWave(string root, WavPcm wave)
	{
		byte[] array = wave.ToBytes();
		string text = Sha(array).Substring(0, 24) + ".wav";
		Directory.CreateDirectory(WavesDir(root));
		string path = Path.Combine(WavesDir(root), text);
		if (!File.Exists(path))
		{
			File.WriteAllBytes(path, array);
		}
		return text;
	}

	public static AmbientReplaceResult Apply(string root, Func<string, GunSoundArchiveRef?> where, Func<GunSoundArchiveRef, byte[]?> read, Action<GunSoundArchiveRef, byte[]> write)
	{
		return Apply(root, where, read, (IReadOnlyList<(GunSoundArchiveRef At, byte[] Bytes)> batch) =>
		{
			foreach (var (arg, arg2) in batch)
			{
				write(arg, arg2);
			}
		});
	}

	public static AmbientReplaceResult Apply(string root, Func<string, GunSoundArchiveRef?> where, Func<GunSoundArchiveRef, byte[]?> read, Action<IReadOnlyList<(GunSoundArchiveRef At, byte[] Bytes)>> writeArchive, Action<int, int>? progress = null, Action<string>? flushArchive = null)
	{
		AmbientReplaceState state = ReadState(root);
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> trash = new List<string>();
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> unknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Reconcile(root, state, read, unknown, trash, (string disk) => Flushed(disk, out var _));
		List<string> list2 = new List<string>();
		Dictionary<string, Dictionary<uint, (string Key, AmbientReplaceEntry? E)>> wanted = new Dictionary<string, Dictionary<uint, (string, AmbientReplaceEntry)>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (text2, item) in state.Waves)
		{
			if (GunSoundWaveKey.TryParse(text2, out var key))
			{
				if (!wanted.TryGetValue(key.Container, out Dictionary<uint, (string, AmbientReplaceEntry)> value))
				{
					value = (wanted[key.Container] = new Dictionary<uint, (string, AmbientReplaceEntry)>());
				}
				value[key.StreamId] = (text2, item);
			}
		}
		foreach (string item2 in state.Silence)
		{
			if (GunSoundWaveKey.TryParse(item2, out var key2))
			{
				if (!wanted.TryGetValue(key2.Container, out Dictionary<uint, (string, AmbientReplaceEntry)> value2))
				{
					value2 = (wanted[key2.Container] = new Dictionary<uint, (string, AmbientReplaceEntry)>());
				}
				value2[key2.StreamId] = (key2.ToString(), null);
			}
		}
		List<PendingWrite> list3 = new List<PendingWrite>();
		List<string> banks = (from c in wanted.Keys.Union(state.Banks.Keys, StringComparer.OrdinalIgnoreCase)
			where !unknown.Contains(c)
			select c).ToList();
		BankStep[] steps = new BankStep[banks.Count];
		Parallel.For(0, banks.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
		}, (int i) =>
		{
			steps[i] = PlanBank(root, banks[i], state, wanted, where, read);
		});
		for (int num6 = 0; num6 < banks.Count; num6++)
		{
			BankStep bankStep = steps[num6];
			string text3 = banks[num6];
			list.AddRange(bankStep.Warnings);
			if (bankStep.NoBackup)
			{
				list2.Add(text3);
			}
			if (bankStep.Drop)
			{
				byte[] write = bankStep.Write;
				if (write != null)
				{
					list3.Add(new PendingWrite(text3, bankStep.At, write, bankStep.Entry));
				}
				else
				{
					DropRecord(state, text3, trash);
				}
				continue;
			}
			AmbientBankRecord record = bankStep.Record;
			if (record != null)
			{
				byte[] write2 = bankStep.Write;
				if (write2 != null)
				{
					list3.Add(new PendingWrite(text3, bankStep.At, write2, bankStep.Entry));
					continue;
				}
				SetRecord(state, text3, record, trash);
				hashSet.UnionWith(record.Waves);
			}
		}
		List<List<PendingWrite>> archives = (from g in list3.GroupBy((PendingWrite p) => p.At.Disk, StringComparer.OrdinalIgnoreCase)
			select g.ToList()).ToList();
		int passed = 0;
		List<PendingWrite> unsaved = new List<PendingWrite>();
		HashSet<string> hashSet3 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		bool dirty = true;
		string journalError = "";
		Exception journalFault = null;
		bool flag = false;
		for (int num7 = 0; num7 < archives.Count; num7++)
		{
			progress?.Invoke(num7, archives.Count);
			List<PendingWrite> list4 = archives[num7];
			passed = num7;
			if (flag)
			{
				num3 += list4.Count;
				num4 += list4.Count;
				foreach (PendingWrite item3 in list4)
				{
					hashSet2.Add(item3.Container);
					trash.Add(item3.Entry.Prev);
				}
				continue;
			}
			foreach (PendingWrite item4 in list4)
			{
				state.Pending[item4.Container] = item4.Entry;
			}
			if (!Save())
			{
				foreach (PendingWrite item5 in list4)
				{
					RemovePending(state, item5.Container);
					trash.Add(item5.Entry.Prev);
					hashSet2.Add(item5.Container);
				}
				list.Add(AmbientReplaceAnswers.JournalWarning(journalFault));
				flag = true;
				num3 += list4.Count;
				num4 += list4.Count;
				continue;
			}
			Exception ex = null;
			try
			{
				writeArchive(list4.Select((PendingWrite p) => (At: p.At, Bytes: p.Bytes)).ToList());
			}
			catch (Exception ex2) when (!(ex2 is OutOfMemoryException))
			{
				ex = ex2;
				list.Add(list4[0].At.ArchiveRel + ": " + ex2.Message);
			}
			bool? durable = null;
			if (ex == null && !Flushed(list4[0].At.Disk, out var error))
			{
				durable = false;
				ex = error;
				list.Add(list4[0].At.ArchiveRel + ": " + error?.Message);
			}
			(Outcome, string)[] array = ((ex == null) ? null : JudgeAll(root, state, list4.Select((PendingWrite p) => (Container: p.Container, Entry: p.Entry)).ToList(), read, (string disk) =>
			{
				bool valueOrDefault = durable == true;
				if (!durable.HasValue)
				{
					valueOrDefault = Flushed(disk, out var _);
					durable = valueOrDefault;
					return valueOrDefault;
				}
				return valueOrDefault;
			}));
			for (int num8 = 0; num8 < list4.Count; num8++)
			{
				PendingWrite pendingWrite = list4[num8];
				if (array == null)
				{
					Commit(state, pendingWrite.Container, pendingWrite.Entry, rewrite: false, trash);
					hashSet.UnionWith(pendingWrite.Entry.Waves);
					if (pendingWrite.Entry.Restore)
					{
						num2++;
					}
					else
					{
						num++;
					}
					unsaved.Add(pendingWrite);
					continue;
				}
				num3++;
				switch (array[num8].Item1)
				{
				case Outcome.Landed:
					Commit(state, pendingWrite.Container, pendingWrite.Entry, rewrite: true, trash);
					unsaved.Add(pendingWrite);
					continue;
				case Outcome.NotLanded:
				case Outcome.Gone:
					Forget(state, pendingWrite.Container, pendingWrite.Entry, trash);
					hashSet2.Add(pendingWrite.Container);
					continue;
				}
				pendingWrite.Entry.Unknown = true;
				pendingWrite.Entry.Seen = array[num8].Item2;
				unknown.Add(pendingWrite.Container);
				hashSet3.Add(pendingWrite.Container);
				num5++;
			}
			passed = num7 + 1;
			dirty = true;
			Save();
		}
		passed = archives.Count;
		progress?.Invoke(archives.Count, archives.Count);
		List<string> list5 = hashSet2.OrderBy((string c) => c, StringComparer.Ordinal).ToList();
		if (!list5.SequenceEqual(state.Retry, StringComparer.OrdinalIgnoreCase))
		{
			state.Retry = list5;
			dirty = true;
		}
		if (dirty)
		{
			Save();
		}
		if (!dirty)
		{
			FlushTrash(root, state, trash, null);
			SweepBanks(root, state);
		}
		HashSet<string> hashSet4 = OwnBanks(state);
		return new AmbientReplaceResult(num, num2, list)
		{
			Committed = hashSet,
			Failed = num3,
			Skipped = num4,
			Retry = num3 - num5,
			Unrecorded = unsaved.Count,
			UnknownBanks = unknown.OrderBy((string c) => c, StringComparer.Ordinal).ToList(),
			UnknownOwn = unknown.Where(hashSet4.Contains).OrderBy((string c) => c, StringComparer.Ordinal).ToList(),
			UnknownNow = hashSet3.OrderBy((string c) => c, StringComparer.Ordinal).ToList(),
			RetryBanks = list5,
			NoBackup = list2.OrderBy((string c) => c, StringComparer.Ordinal).ToList(),
			JournalError = (dirty ? journalError : ""),
			JournalFault = journalFault
		};
		HashSet<string> Ahead()
		{
			return (from p in archives.Skip(passed).SelectMany((List<PendingWrite> a) => a)
				select p.Entry.Prev into x
				where x.Length > 0
				select x).ToHashSet(StringComparer.OrdinalIgnoreCase);
		}
		bool Flushed(string disk, out Exception? reference)
		{
			reference = null;
			if (flushArchive == null)
			{
				return true;
			}
			try
			{
				flushArchive(disk);
				return true;
			}
			catch (Exception ex3) when (!(ex3 is OutOfMemoryException))
			{
				reference = ex3;
				return false;
			}
		}
		bool Save()
		{
			if (!TryWriteState(root, state, out Exception error2))
			{
				journalFault = error2;
				journalError = error2?.Message ?? "";
				return false;
			}
			dirty = false;
			unsaved.Clear();
			FlushTrash(root, state, trash, Ahead());
			return true;
		}
	}

	private static (Outcome Outcome, string? Sha) Judge(string? root, AmbientPendingBank p, AmbientBankRecord? rec, byte[]? live)
	{
		if (live == null)
		{
			return (Outcome: (root != null && ArchiveGone(p.ArchiveDisk)) ? Outcome.Gone : Outcome.Unknown, Sha: null);
		}
		string text = Sha(live);
		if (text == p.Sha)
		{
			return (Outcome: Outcome.Landed, Sha: text);
		}
		if (text == p.Before || (rec != null && text == rec.Sha))
		{
			return (Outcome: Outcome.NotLanded, Sha: text);
		}
		if (root == null)
		{
			return (Outcome: Outcome.Unknown, Sha: text);
		}
		byte[] array = ReadPrev(root, p.Prev);
		if ((array != null && Sha(array) == text) || (rec != null && BackupSha(root, rec.Prev) == text))
		{
			return (Outcome: Outcome.NotLanded, Sha: text);
		}
		if (!AwcBankShape.TryRead(live, out AwcBankShape shape))
		{
			return (Outcome: Outcome.Unknown, Sha: text);
		}
		if (p.Unknown)
		{
			string seen = p.Seen;
			if (seen != null && seen != text)
			{
				return (Outcome: Outcome.NotLanded, Sha: text);
			}
		}
		if (array != null && AwcBankShape.TryRead(array, out AwcBankShape shape2) && !shape.CouldBeOver(shape2, OurStreams(p, rec)))
		{
			return (Outcome: Outcome.NotLanded, Sha: text);
		}
		return (Outcome: Outcome.Unknown, Sha: text);
	}

	private static bool ArchiveGone(string disk)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(disk);
			return !string.IsNullOrEmpty(directoryName) && !File.Exists(disk) && Directory.Exists(directoryName);
		}
		catch (Exception ex) when ((ex is ArgumentException || ex is NotSupportedException || ex is IOException) ? true : false)
		{
			return false;
		}
	}

	private static HashSet<uint> OurStreams(AmbientPendingBank p, AmbientBankRecord? rec)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (string item in p.Waves.Concat(rec?.Waves ?? new List<string>()))
		{
			if (GunSoundWaveKey.TryParse(item, out var key))
			{
				hashSet.Add(key.StreamId);
			}
		}
		return hashSet;
	}

	private static void Reconcile(string root, AmbientReplaceState state, Func<GunSoundArchiveRef, byte[]?> read, ISet<string> unknown, List<string> trash, Func<string, bool> durable)
	{
		List<(string, AmbientPendingBank)> list = state.Pending.Select((KeyValuePair<string, AmbientPendingBank> kv) => (Key: kv.Key, Value: kv.Value)).ToList();
		(Outcome, string)[] array = JudgeAll(root, state, list, read, durable);
		for (int num = 0; num < list.Count; num++)
		{
			var (text, ambientPendingBank) = list[num];
			switch (array[num].Item1)
			{
			case Outcome.Landed:
				Commit(state, text, ambientPendingBank, rewrite: true, trash);
				continue;
			case Outcome.NotLanded:
			case Outcome.Gone:
				Forget(state, text, ambientPendingBank, trash);
				continue;
			}
			if (!ambientPendingBank.Unknown || ambientPendingBank.Seen == null)
			{
				ambientPendingBank.Seen = array[num].Item2;
			}
			ambientPendingBank.Unknown = true;
			unknown.Add(text);
		}
	}

	private static (Outcome Outcome, string? Sha)[] JudgeAll(string root, AmbientReplaceState state, IReadOnlyList<(string Container, AmbientPendingBank P)> items, Func<GunSoundArchiveRef, byte[]?> read, Func<string, bool> durable)
	{
		(Outcome Outcome, string? Sha)[] res = new (Outcome, string)[items.Count];
		Parallel.For(0, items.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
		}, (int i) =>
		{
			var (container, p) = items[i];
			byte[] live;
			try
			{
				live = read(At(p));
			}
			catch
			{
				live = null;
			}
			res[i] = Judge(root, p, FindRecord(state, container), live);
		});
		Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		for (int num = 0; num < items.Count; num++)
		{
			if (res[num].Outcome == Outcome.Landed)
			{
				string archiveDisk = items[num].P.ArchiveDisk;
				if (!dictionary.TryGetValue(archiveDisk, out var value))
				{
					value = (dictionary[archiveDisk] = durable(archiveDisk));
				}
				if (!value)
				{
					res[num] = (Outcome: Outcome.Unknown, Sha: res[num].Sha);
				}
			}
		}
		return res;
	}

	private static void Commit(AmbientReplaceState state, string container, AmbientPendingBank p, bool rewrite, List<string> trash)
	{
		RemovePending(state, container);
		if (p.Restore && !rewrite)
		{
			DropRecord(state, container, trash);
			trash.Add(p.Prev);
			return;
		}
		SetRecord(state, container, new AmbientBankRecord
		{
			ArchiveDisk = p.ArchiveDisk,
			ArchiveRel = p.ArchiveRel,
			Inner = p.Inner,
			Prev = p.Prev,
			Sha = p.Sha,
			Waves = (p.Restore ? new List<string>() : p.Waves.ToList()),
			Rewrite = rewrite,
			Files = (p.Restore ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : CopyFiles(p.Files))
		}, trash);
	}

	private static Dictionary<string, string>? CopyFiles(IReadOnlyDictionary<string, string>? files)
	{
		if (files == null)
		{
			return null;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var (key, value) in files)
		{
			dictionary[key] = value;
		}
		return dictionary;
	}

	private static void Forget(AmbientReplaceState state, string container, AmbientPendingBank p, List<string> trash)
	{
		RemovePending(state, container);
		trash.Add(p.Prev);
	}

	private static BankStep PlanBank(string root, string container, AmbientReplaceState state, Dictionary<string, Dictionary<uint, (string Key, AmbientReplaceEntry? E)>> wanted, Func<string, GunSoundArchiveRef?> where, Func<GunSoundArchiveRef, byte[]?> read)
	{
		BankStep bankStep = new BankStep();
		try
		{
			state.Banks.TryGetValue(container, out AmbientBankRecord value);
			GunSoundArchiveRef gunSoundArchiveRef = ((value != null) ? new GunSoundArchiveRef(value.ArchiveDisk, value.ArchiveRel, value.Inner) : where(container));
			if ((object)gunSoundArchiveRef == null)
			{
				bankStep.Warnings.Add(Loc.T("errors.ambientReplace.bankMissing", ("bank", container)));
				return bankStep;
			}
			byte[] array = read(gunSoundArchiveRef);
			if (array == null && value != null)
			{
				GunSoundArchiveRef gunSoundArchiveRef2 = where(container);
				if ((object)gunSoundArchiveRef2 != null && !string.Equals(gunSoundArchiveRef2.Disk, gunSoundArchiveRef.Disk, StringComparison.OrdinalIgnoreCase))
				{
					gunSoundArchiveRef = gunSoundArchiveRef2;
					array = read(gunSoundArchiveRef);
				}
			}
			bankStep.At = gunSoundArchiveRef;
			if (array == null)
			{
				bankStep.Warnings.Add(Loc.T("errors.ambientReplace.bankMissing", ("bank", container)));
				return bankStep;
			}
			string text = Sha(array);
			bool flag = value != null && value.Sha == text;
			byte[] array2 = (flag ? ReadPrev(root, value.Prev) : null);
			if (flag && array2 == null)
			{
				bankStep.Warnings.Add(Loc.T("errors.ambientReplace.noBackup", ("bank", container)));
				HashSet<string> hashSet = (wanted.TryGetValue(container, out Dictionary<uint, (string, AmbientReplaceEntry)> value2) ? value2.Values.Select(((string Key, AmbientReplaceEntry E) x) => KeyOf(x.Key)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase));
				bankStep.NoBackup = !hashSet.SetEquals(value.Waves.Select(KeyOf).OfType<string>());
				return bankStep;
			}
			byte[] array3 = array2 ?? array;
			if (!wanted.TryGetValue(container, out Dictionary<uint, (string Key, AmbientReplaceEntry? E)> waves) || waves.Count == 0)
			{
				bankStep.Drop = true;
				if (flag)
				{
					bankStep.Write = array3;
					bankStep.Entry = Ahead(gunSoundArchiveRef, value.Prev, Sha(array3), text, new List<string>(), restore: true);
				}
				return bankStep;
			}
			Dictionary<uint, WavPcm> dictionary = new Dictionary<uint, WavPcm>();
			List<uint> list = new List<uint>();
			foreach (KeyValuePair<uint, (string, AmbientReplaceEntry)> item2 in waves)
			{
				item2.Deconstruct(out var key, out var value3);
				(string, AmbientReplaceEntry) tuple = value3;
				uint num = key;
				var (item, ambientReplaceEntry) = tuple;
				if (ambientReplaceEntry == null)
				{
					list.Add(num);
					continue;
				}
				string path = Path.Combine(WavesDir(root), ambientReplaceEntry.File);
				if (!File.Exists(path))
				{
					bankStep.Warnings.Add(Loc.T("errors.ambientReplace.waveMissing", ("wave", item)));
				}
				else
				{
					dictionary[num] = WavPcm.ReadFile(path);
				}
			}
			if (dictionary.Count == 0 && list.Count == 0)
			{
				return bankStep;
			}
			byte[] array4 = array3;
			AwcReplaceReport awcReplaceReport = new AwcReplaceReport();
			if (dictionary.Count > 0)
			{
				AwcFile baseAwc = AwcWaveReplacer.Load(array3, container + ".awc");
				foreach (IGrouping<int, KeyValuePair<uint, WavPcm>> item3 in from kv in dictionary
					group kv by AwcWaveReplacer.FindStream(baseAwc, kv.Key)?.SamplesPerSecond ?? 0)
				{
					array4 = AwcWaveReplacer.Replace(array4, item3.ToDictionary((KeyValuePair<uint, WavPcm> kv) => kv.Key, (KeyValuePair<uint, WavPcm> kv) => kv.Value), out AwcReplaceReport report, container + ".awc", (item3.Key > 0) ? item3.Key : 0);
					awcReplaceReport.Missing.AddRange(report.Missing);
				}
			}
			List<uint> silenced = new List<uint>();
			if (list.Count > 0)
			{
				array4 = AwcSilencer.Silence(array4, list, out silenced);
			}
			if (array4.Length > array3.Length)
			{
				throw new InvalidDataException(Loc.T("errors.ambientReplace.bankGrew", ("bank", container)));
			}
			string text2 = ((array4 == array) ? text : Sha(array4));
			List<uint> list2 = dictionary.Keys.Except(awcReplaceReport.Missing).Except(list).ToList();
			AmbientBankRecord ambientBankRecord = new AmbientBankRecord
			{
				ArchiveDisk = gunSoundArchiveRef.Disk,
				ArchiveRel = gunSoundArchiveRef.ArchiveRel,
				Inner = gunSoundArchiveRef.Inner,
				Prev = (value?.Prev ?? ""),
				Sha = text2,
				Waves = list2.Concat(silenced).Distinct().Select(KeyOfId)
					.ToList(),
				Files = CopyFiles(list2.ToDictionary(KeyOfId, (uint id) => waves[id].E.File))
			};
			if (!flag)
			{
				try
				{
					ambientBankRecord.Prev = SaveBackup(root, container, array, text);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
					bankStep.Warnings.Add(container + ": " + ex.Message);
					return bankStep;
				}
			}
			bankStep.Record = ambientBankRecord;
			if (text2 != text || (flag && value.Rewrite))
			{
				bankStep.Write = array4;
				bankStep.Entry = Ahead(gunSoundArchiveRef, ambientBankRecord.Prev, text2, text, ambientBankRecord.Waves, restore: false);
				bankStep.Entry.Files = CopyFiles(ambientBankRecord.Files);
			}
			foreach (uint item4 in awcReplaceReport.Missing)
			{
				if (waves.TryGetValue(item4, out (string, AmbientReplaceEntry) value4) && value4.Item2 != null)
				{
					bankStep.Warnings.Add(Loc.T("errors.ambientReplace.waveNotInBank", ("wave", $"{container}#{item4:X8}")));
				}
			}
		}
		catch (Exception ex2) when ((ex2 is InvalidDataException || ex2 is NotSupportedException || ex2 is WavPcmFormatException || ex2 is FileNotFoundException) ? true : false)
		{
			bankStep.Warnings.Add(container + ": " + ex2.Message);
			bankStep.Record = null;
			bankStep.Write = null;
			bankStep.Entry = null;
			bankStep.Drop = false;
		}
		return bankStep;
		string KeyOfId(uint id)
		{
			return new GunSoundWaveKey(container.ToLowerInvariant(), id).ToString();
		}
	}

	private static AmbientPendingBank Ahead(GunSoundArchiveRef at, string prev, string sha, string before, List<string> waves, bool restore)
	{
		return new AmbientPendingBank
		{
			ArchiveDisk = at.Disk,
			ArchiveRel = at.ArchiveRel,
			Inner = at.Inner,
			Prev = prev,
			Sha = sha,
			Before = before,
			Waves = waves.ToList(),
			Restore = restore,
			Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		};
	}

	private static string SaveBackup(string root, string container, byte[] live, string liveSha)
	{
		string text = Sha(Encoding.UTF8.GetBytes(container)).Substring(0, 16) + "-" + liveSha.Substring(0, 16) + ".awc";
		string text2 = BanksDir(root);
		Directory.CreateDirectory(text2);
		string text3 = Path.Combine(text2, text);
		if (File.Exists(text3) && Sha(File.ReadAllBytes(text3)) == liveSha)
		{
			return text;
		}
		WriteDurable(text3 + ".tmp", live);
		MoveDurable(text3 + ".tmp", text3);
		return text;
	}

	private static byte[]? ReadPrev(string root, string prev)
	{
		if (string.IsNullOrEmpty(prev) || Path.GetFileName(prev) != prev)
		{
			return null;
		}
		string path = Path.Combine(BanksDir(root), prev);
		if (!File.Exists(path))
		{
			return null;
		}
		byte[] array = File.ReadAllBytes(path);
		Match match = ContentNamed.Match(prev);
		if (!(match.Success ? Sha(array).StartsWith(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase) : (array.AsSpan().IndexOfAnyExcept<byte>(0) >= 0)))
		{
			return null;
		}
		return array;
	}

	private static string? BackupSha(string root, string prev)
	{
		byte[] array = ReadPrev(root, prev);
		if (array == null)
		{
			return null;
		}
		return Sha(array);
	}

	private static GunSoundArchiveRef At(AmbientBankRecord r)
	{
		return new GunSoundArchiveRef(r.ArchiveDisk, r.ArchiveRel, r.Inner);
	}

	private static GunSoundArchiveRef At(AmbientPendingBank p)
	{
		return new GunSoundArchiveRef(p.ArchiveDisk, p.ArchiveRel, p.Inner);
	}

	private static string? KeyIn<T>(Dictionary<string, T> d, string container)
	{
		if (!d.ContainsKey(container))
		{
			return d.Keys.FirstOrDefault((string k) => string.Equals(k, container, StringComparison.OrdinalIgnoreCase));
		}
		return container;
	}

	private static AmbientBankRecord? FindRecord(AmbientReplaceState s, string container)
	{
		string text = KeyIn(s.Banks, container);
		if (text == null)
		{
			return null;
		}
		return s.Banks[text];
	}

	private static AmbientPendingBank? FindPending(AmbientReplaceState s, string container)
	{
		string text = KeyIn(s.Pending, container);
		if (text == null)
		{
			return null;
		}
		return s.Pending[text];
	}

	private static void RemovePending(AmbientReplaceState s, string container)
	{
		string text = KeyIn(s.Pending, container);
		if (text != null)
		{
			s.Pending.Remove(text);
		}
	}

	private static void SetRecord(AmbientReplaceState state, string container, AmbientBankRecord rec, List<string> trash)
	{
		string key = KeyIn(state.Banks, container) ?? container;
		if (state.Banks.TryGetValue(key, out AmbientBankRecord value) && !string.Equals(value.Prev, rec.Prev, StringComparison.OrdinalIgnoreCase))
		{
			trash.Add(value.Prev);
		}
		state.Banks[key] = rec;
	}

	private static void DropRecord(AmbientReplaceState state, string container, List<string> trash)
	{
		string text = KeyIn(state.Banks, container);
		if (text != null && state.Banks.Remove(text, out AmbientBankRecord value))
		{
			trash.Add(value.Prev);
		}
	}

	private static void FlushTrash(string root, AmbientReplaceState state, List<string> trash, ISet<string>? keep)
	{
		if (trash.Count == 0)
		{
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(state.Banks.Values.Select((AmbientBankRecord b) => b.Prev).Concat(state.Pending.Values.Select((AmbientPendingBank p) => p.Prev)), StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (string item in trash.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (string.IsNullOrEmpty(item) || hashSet.Contains(item) || Path.GetFileName(item) != item)
			{
				continue;
			}
			if (keep != null && keep.Contains(item))
			{
				list.Add(item);
				continue;
			}
			try
			{
				string path = Path.Combine(BanksDir(root), item);
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch
			{
			}
		}
		trash.Clear();
		trash.AddRange(list);
	}

	private static void SweepBanks(string root, AmbientReplaceState state)
	{
		string[] array;
		try
		{
			string path = BanksDir(root);
			array = (Directory.Exists(path) ? Directory.GetFiles(path) : Array.Empty<string>());
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return;
		}
		if (array.Length == 0)
		{
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(state.Banks.Values.Select((AmbientBankRecord b) => b.Prev).Concat(state.Pending.Values.Select((AmbientPendingBank p) => p.Prev)), StringComparer.OrdinalIgnoreCase);
		string[] array2 = array;
		foreach (string path2 in array2)
		{
			string fileName = Path.GetFileName(path2);
			if (!hashSet.Contains(fileName) && (fileName.EndsWith(".awc", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".awc.tmp", StringComparison.OrdinalIgnoreCase)))
			{
				try
				{
					File.Delete(path2);
				}
				catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
				{
				}
			}
		}
	}

	public static bool Unfinished(AmbientReplaceState state)
	{
		if (state.Pending.Count <= 0 && !state.Banks.Values.Any((AmbientBankRecord b) => b.Rewrite))
		{
			return state.Retry.Count > 0;
		}
		return true;
	}

	public static HashSet<string> InGame(AmbientReplaceState state, Func<GunSoundArchiveRef, byte[]?> read)
	{
		return InGame(state, read, null);
	}

	public static HashSet<string> InGame(AmbientReplaceState state, Func<GunSoundArchiveRef, byte[]?> read, IEnumerable<string>? banks)
	{
		return InGameFiles(state, read, banks).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
	}

	public static Dictionary<string, string?> InGameFiles(AmbientReplaceState state, Func<GunSoundArchiveRef, byte[]?> read, IEnumerable<string>? banks = null)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = banks?.ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string item2 in state.Banks.Keys.Union(state.Pending.Keys, StringComparer.OrdinalIgnoreCase))
		{
			if (hashSet != null && !hashSet.Contains(item2))
			{
				continue;
			}
			AmbientBankRecord ambientBankRecord = FindRecord(state, item2);
			AmbientPendingBank ambientPendingBank = FindPending(state, item2);
			byte[] array;
			try
			{
				array = read((ambientPendingBank != null) ? At(ambientPendingBank) : At(ambientBankRecord));
			}
			catch
			{
				array = null;
			}
			if (ambientPendingBank != null)
			{
				Outcome item = Judge(null, ambientPendingBank, ambientBankRecord, array).Outcome;
				if ((uint)(item - 2) <= 1u)
				{
					continue;
				}
				if (item == Outcome.Landed)
				{
					if (ambientPendingBank.Restore)
					{
						continue;
					}
					foreach (string wave in ambientPendingBank.Waves)
					{
						dictionary[wave] = FileOf(ambientPendingBank.Files, wave);
					}
					continue;
				}
			}
			if (ambientBankRecord == null || array == null || !(Sha(array) == ambientBankRecord.Sha))
			{
				continue;
			}
			foreach (string wave2 in ambientBankRecord.Waves)
			{
				dictionary[wave2] = FileOf(ambientBankRecord.Files, wave2);
			}
		}
		return dictionary;
	}

	private static string? FileOf(Dictionary<string, string>? files, string key)
	{
		if (files != null)
		{
			if (!files.TryGetValue(key, out string value))
			{
				return files.FirstOrDefault((KeyValuePair<string, string> kv) => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
			}
			return value;
		}
		return null;
	}

	public static HashSet<string> Outdated(AmbientReplaceState state, IReadOnlyDictionary<string, string?> inGame)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = SilenceKeys(state);
		HashSet<string> hashSet3 = state.Retry.ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (var (k, ambientReplaceEntry2) in state.Waves)
		{
			string text2 = KeyOf(k);
			if (text2 == null || !inGame.TryGetValue(text2, out string value))
			{
				continue;
			}
			bool num;
			if (value != null)
			{
				num = !string.Equals(value, ambientReplaceEntry2.File, StringComparison.OrdinalIgnoreCase);
			}
			else
			{
				if (!hashSet3.Contains(BankOf(text2)))
				{
					continue;
				}
				num = !hashSet2.Contains(text2);
			}
			if (num)
			{
				hashSet.Add(text2);
			}
		}
		return hashSet;
	}

	public static void SetWave(AmbientReplaceState state, GunSoundWaveKey key, AmbientReplaceEntry entry)
	{
		string k = key.ToString();
		string text = KeyIn(state.Waves, k);
		AmbientReplaceEntry ambientReplaceEntry = ((text != null) ? state.Waves[text] : null);
		string text2 = KeyIn(state.Waves, k);
		if (text2 != null && text2 != k)
		{
			state.Waves.Remove(text2);
		}
		state.Waves[k] = entry;
		if ((ambientReplaceEntry == null || !string.Equals(ambientReplaceEntry.File, entry.File, StringComparison.OrdinalIgnoreCase)) && (FindRecord(state, key.Container)?.Waves ?? new List<string>()).Concat(FindPending(state, key.Container)?.Waves ?? new List<string>()).Any((string w) => string.Equals(KeyOf(w), k, StringComparison.OrdinalIgnoreCase)) && !state.Retry.Contains(key.Container, StringComparer.OrdinalIgnoreCase))
		{
			state.Retry.Add(key.Container);
		}
	}

	public static HashSet<string> BanksOf(IEnumerable<string> keys)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string key2 in keys)
		{
			if (GunSoundWaveKey.TryParse(key2 ?? "", out var key))
			{
				hashSet.Add(key.Container);
			}
		}
		return hashSet;
	}

	public static HashSet<string> OwnBanks(AmbientReplaceState state)
	{
		HashSet<string> quiet = SilenceKeys(state);
		HashSet<string> hashSet = BanksOf(state.Waves.Keys);
		string key;
		foreach (KeyValuePair<string, AmbientBankRecord> bank in state.Banks)
		{
			bank.Deconstruct(out key, out var value);
			string item = key;
			AmbientBankRecord ambientBankRecord = value;
			if (Own(ambientBankRecord.Waves, ambientBankRecord.Files))
			{
				hashSet.Add(item);
			}
		}
		foreach (KeyValuePair<string, AmbientPendingBank> item3 in state.Pending)
		{
			item3.Deconstruct(out key, out var value2);
			string item2 = key;
			AmbientPendingBank ambientPendingBank = value2;
			if (Own(ambientPendingBank.Waves, ambientPendingBank.Files))
			{
				hashSet.Add(item2);
			}
		}
		return hashSet;
		bool Own(List<string> waves, Dictionary<string, string>? files)
		{
			if (files == null)
			{
				return waves.Any((string w) =>
				{
					string text = KeyOf(w);
					return text != null && !quiet.Contains(text);
				});
			}
			return files.Count > 0;
		}
	}

	private static string? KeyOf(string k)
	{
		if (!GunSoundWaveKey.TryParse(k ?? "", out var key))
		{
			return null;
		}
		return key.ToString();
	}

	public static HashSet<string> SilenceKeys(AmbientReplaceState state)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in state.Silence)
		{
			string text = KeyOf(item);
			if (text != null)
			{
				hashSet.Add(text);
			}
		}
		return hashSet;
	}

	public static HashSet<string> Audible(IEnumerable<string> keys, AmbientReplaceResult r, AmbientReplaceState state)
	{
		HashSet<string> hashSet = SilenceKeys(state);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string key in keys)
		{
			string text = KeyOf(key);
			if (text != null && r.Committed.Contains(text) && !hashSet.Contains(text))
			{
				hashSet2.Add(text);
			}
		}
		return hashSet2;
	}

	public static bool OwnRestored(AmbientReplaceState after, AmbientReplaceResult r, IEnumerable<string> ownBefore, IEnumerable<string> installed, Func<GunSoundArchiveRef, byte[]?> read)
	{
		if (r.Unrecorded > 0)
		{
			return false;
		}
		List<string> list = ownBefore.Select(KeyOf).OfType<string>().ToList();
		List<string> list2 = installed.Select(KeyOf).OfType<string>().ToList();
		HashSet<string> touched = list.Concat(list2).Select(BankOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
		HashSet<string> ours = list.Concat(list2).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (r.UnknownBanks.Any((string b) => touched.Contains(b) && (Carries(FindPending(after, b)?.Waves) || Carries(FindRecord(after, b)?.Waves))))
		{
			return false;
		}
		foreach (string item2 in list)
		{
			if (!r.Committed.Contains(item2))
			{
				return false;
			}
		}
		HashSet<string> quiet = SilenceKeys(after);
		HashSet<string> hashSet = list2.Where((string k) => !r.Committed.Contains(k) && !quiet.Contains(k)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0)
		{
			return true;
		}
		foreach (string item3 in hashSet.Select(BankOf).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			AmbientBankRecord ambientBankRecord = FindRecord(after, item3);
			AmbientPendingBank ambientPendingBank = FindPending(after, item3);
			bool flag = ambientBankRecord?.Waves.Any(hashSet.Contains) ?? false;
			bool flag2 = ambientPendingBank != null && !ambientPendingBank.Restore && ambientPendingBank.Waves.Any(hashSet.Contains);
			if (!flag && !flag2)
			{
				continue;
			}
			byte[] array;
			try
			{
				array = read((ambientPendingBank != null) ? At(ambientPendingBank) : At(ambientBankRecord));
			}
			catch
			{
				array = null;
			}
			if (ambientPendingBank != null)
			{
				Outcome item = Judge(null, ambientPendingBank, ambientBankRecord, array).Outcome;
				if (item == Outcome.Unknown || ((item == Outcome.Landed) & flag2))
				{
					return false;
				}
				if (item == Outcome.Landed)
				{
					continue;
				}
			}
			if (flag && (array == null || Sha(array) == ambientBankRecord.Sha))
			{
				return false;
			}
		}
		return true;
		bool Carries(List<string>? waves)
		{
			return waves?.Any((string w) =>
			{
				string text = KeyOf(w);
				return text != null && ours.Contains(text);
			}) ?? false;
		}
	}

	public static bool SilenceKept(AmbientReplaceState state)
	{
		if (state.Silence.Count <= 0)
		{
			return SilenceHeld(state).Count > 0;
		}
		return true;
	}

	public static GunSoundArchiveRef? InGameFolder(AmbientReplaceState state, string gtaRoot, string container)
	{
		AmbientBankRecord ambientBankRecord = FindRecord(state, container);
		if (ambientBankRecord == null || string.IsNullOrWhiteSpace(ambientBankRecord.ArchiveRel) || string.IsNullOrWhiteSpace(gtaRoot))
		{
			return null;
		}
		string path = ambientBankRecord.ArchiveRel.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).Trim()
			.TrimStart(Path.DirectorySeparatorChar);
		return new GunSoundArchiveRef(Path.Combine(gtaRoot, path), ambientBankRecord.ArchiveRel, ambientBankRecord.Inner);
	}

	public static List<string> ArchivesOutside(AmbientReplaceState state, IEnumerable<string> protectedRel)
	{
		HashSet<string> guarded = protectedRel.Select(Norm).ToHashSet(StringComparer.OrdinalIgnoreCase);
		return (from r in (from r in state.Banks.Values.Select((AmbientBankRecord b) => b.ArchiveRel).Concat(state.Pending.Values.Select((AmbientPendingBank p) => p.ArchiveRel))
				where !string.IsNullOrWhiteSpace(r)
				select r).Select(Norm)
			where !guarded.Contains(r)
			select r).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string r) => r, StringComparer.OrdinalIgnoreCase).ToList();
		static string Norm(string rel)
		{
			return rel.Replace('/', '\\').Trim().TrimStart('\\');
		}
	}

	public static HashSet<string> SilenceHeld(AmbientReplaceState state)
	{
		HashSet<string> own = state.Waves.Keys.Select(KeyOf).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string key;
		foreach (KeyValuePair<string, AmbientBankRecord> bank in state.Banks)
		{
			bank.Deconstruct(out key, out var value);
			string item = key;
			AmbientBankRecord ambientBankRecord = value;
			if (Holds(ambientBankRecord.Waves, ambientBankRecord.Files))
			{
				hashSet.Add(item);
			}
		}
		foreach (KeyValuePair<string, AmbientPendingBank> item3 in state.Pending)
		{
			item3.Deconstruct(out key, out var value2);
			string item2 = key;
			AmbientPendingBank ambientPendingBank = value2;
			if (!ambientPendingBank.Restore && Holds(ambientPendingBank.Waves, ambientPendingBank.Files))
			{
				hashSet.Add(item2);
			}
		}
		return hashSet;
		bool Holds(List<string> waves, Dictionary<string, string>? files)
		{
			return waves.Any((string w) =>
			{
				if (files == null)
				{
					string text = KeyOf(w);
					if (text != null)
					{
						return !own.Contains(text);
					}
					return false;
				}
				return FileOf(files, w) == null;
			});
		}
	}

	public static HashSet<string> SilenceBanks(AmbientReplaceState state, IEnumerable<string> keys)
	{
		HashSet<string> hashSet = BanksOf(state.Silence.Concat(keys));
		hashSet.UnionWith(SilenceHeld(state));
		return hashSet;
	}

	public static bool SilenceShown(AmbientReplaceState state)
	{
		if (state.Silence.Count == 0)
		{
			return SilenceKept(state);
		}
		HashSet<string> hashSet = BanksOf(state.Silence);
		return !state.Retry.Any(hashSet.Contains);
	}

	private static string BankOf(string key)
	{
		if (!GunSoundWaveKey.TryParse(key, out var key2))
		{
			return "";
		}
		return key2.Container;
	}
}
