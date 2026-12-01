using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundSfxBuilder
{
	public sealed class Options
	{
		public Func<string, string?>? CleanSfx { get; init; }

		public Func<GunSoundArchiveRef, byte[]?>? CleanAwc { get; init; }

		public long ResidentGrowth { get; init; }

		public Action<string>? Log { get; init; }
	}

	private static readonly int[] RateCaps = new int[5] { 0, 32000, 24000, 22050, 16000 };

	private static readonly int[] FlushRetryMs = new int[5] { 50, 100, 200, 400, 800 };

	public static long BankLimit(string container, int vanillaBytes, Options? o = null)
	{
		if (!container.StartsWith("resident/", StringComparison.OrdinalIgnoreCase))
		{
			return Math.Max(vanillaBytes, 383588);
		}
		return vanillaBytes + (o?.ResidentGrowth ?? 0);
	}

	public static GunSoundSfxResult Build(GunSoundGameIndex index, IReadOnlyDictionary<GunSoundWaveKey, WavPcm> replacements, string outDir, Options? options = null)
	{
		if (options == null)
		{
			options = new Options();
		}
		GunSoundKeys.Ensure();
		GunSoundSfxResult gunSoundSfxResult = new GunSoundSfxResult();
		string sfxRoot = Path.GetFullPath(Path.Combine(index.GtaRoot, "x64", "audio", "sfx"));
		Dictionary<string, Dictionary<uint, WavPcm>> dictionary = new Dictionary<string, Dictionary<uint, WavPcm>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (gunSoundWaveKey2, value) in replacements)
		{
			if (!index.Containers.ContainsKey(gunSoundWaveKey2.Container))
			{
				gunSoundSfxResult.Warnings.Add(Loc.T("warn.gunSounds.bankNotInGame", ("bank", gunSoundWaveKey2.Container), ("wave", $"0x{gunSoundWaveKey2.StreamId:X8}")));
			}
			else
			{
				if (!dictionary.TryGetValue(gunSoundWaveKey2.Container, out var value2))
				{
					value2 = (dictionary[gunSoundWaveKey2.Container] = new Dictionary<uint, WavPcm>());
				}
				value2[gunSoundWaveKey2.StreamId] = value;
			}
		}
		foreach (IGrouping<string, (string, GunSoundArchiveRef)> item5 in dictionary.Keys.Select((string c) => (c: c, where: index.Containers[c])).GroupBy(((string c, GunSoundArchiveRef where) x) => (!IsSfxArchive(x.where, sfxRoot)) ? "" : Path.GetFileName(x.where.Disk), StringComparer.OrdinalIgnoreCase))
		{
			if (item5.Key.Length == 0)
			{
				foreach (var item6 in item5)
				{
					string item = item6.Item1;
					GunSoundArchiveRef item2 = item6.Item2;
					byte[] array = options.CleanAwc?.Invoke(item2) ?? GunSoundArchives.TryRead(item2);
					if (array == null)
					{
						SkipBank(gunSoundSfxResult, options, item, item2.ArchiveRel, item2.Inner, dictionary[item]);
						continue;
					}
					byte[] array2 = FitBank(item, array, dictionary[item], options, gunSoundSfxResult);
					options.Log?.Invoke($"{item}: волн {dictionary[item].Count}, {array.Length:N0} -> {array2.Length:N0} Б, точечно в {item2.ArchiveRel}::{item2.Inner}");
					gunSoundSfxResult.AwcPatches.Add(new GunSoundAwcPatch(item2.Disk, item2.ArchiveRel, item2.Inner, array2));
				}
				continue;
			}
			string disk = item5.First().Item2.Disk;
			string text = options.CleanSfx?.Invoke(item5.Key);
			string text2 = ((text != null && File.Exists(text)) ? text : disk);
			string text3 = StockArchive(index, item5.Key);
			if (!File.Exists(text2) && text3 != null)
			{
				text2 = text3;
			}
			if (!File.Exists(text2))
			{
				foreach (var (text4, gunSoundArchiveRef) in item5)
				{
					SkipBank(gunSoundSfxResult, options, text4, item5.Key, gunSoundArchiveRef.Inner, dictionary[text4]);
				}
				continue;
			}
			string text5 = Path.Combine(outDir, "x64", "audio", "sfx", item5.Key);
			Directory.CreateDirectory(Path.GetDirectoryName(text5));
			File.Copy(text2, text5, overwrite: true);
			int num = 0;
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text5))
			{
				foreach (var item7 in item5)
				{
					string item3 = item7.Item1;
					GunSoundArchiveRef item4 = item7.Item2;
					IArchiveBinaryFile archiveBinaryFile = GunSoundArchives.File(rageArchiveWrapper.Root, item4.Inner) as IArchiveBinaryFile;
					bool flag = false;
					byte[] array3;
					if (archiveBinaryFile != null)
					{
						array3 = GunSoundArchives.Read(archiveBinaryFile);
					}
					else
					{
						(IArchiveBinaryFile, byte[])? tuple2 = RestoreStockBank(rageArchiveWrapper.Root, index, item3, item5.Key, item4, text2, options);
						if (!tuple2.HasValue)
						{
							SkipBank(gunSoundSfxResult, options, item3, item5.Key, item4.Inner, dictionary[item3]);
							continue;
						}
						(IArchiveBinaryFile, byte[]) valueOrDefault = tuple2.GetValueOrDefault();
						(IArchiveBinaryFile, byte[]) tuple3 = valueOrDefault;
						archiveBinaryFile = tuple3.Item1;
						array3 = tuple3.Item2;
						flag = true;
					}
					byte[] array4 = FitBank(item3, array3, dictionary[item3], options, gunSoundSfxResult);
					options.Log?.Invoke($"{item3}: волн {dictionary[item3].Count}, {array3.Length:N0} -> {array4.Length:N0} Б, в {item5.Key}::{item4.Inner}" + (flag ? " (банк пака был без этой записи, стоковый)" : ""));
					archiveBinaryFile.Import(new MemoryStream(array4));
					archiveBinaryFile.IsCompressed = false;
					archiveBinaryFile.IsEncrypted = false;
					archiveBinaryFile.UncompressedSize = (uint)array4.Length;
					num++;
				}
				if (num > 0)
				{
					rageArchiveWrapper.Flush();
				}
			}
			if (num == 0)
			{
				try
				{
					File.Delete(text5);
				}
				catch
				{
				}
				continue;
			}
			if (!PatchCustomizationSupport.FixLiveArchiveChecksums(text5, Array.Empty<string>()))
			{
				throw new InvalidOperationException(Loc.T("error.gunSounds.archiveNotSealed", ("archive", item5.Key)));
			}
			gunSoundSfxResult.Files.Add(new GunSoundSfxFile(item5.Key, text5, text2));
			if (!File.Exists(disk))
			{
				gunSoundSfxResult.Warnings.Add(Loc.T("warn.gunSounds.sfxArchiveFromStock", ("archive", item5.Key)));
			}
			options.Log?.Invoke($"{item5.Key}: банков {num}, источник " + ((text2 == disk) ? "игра" : ((text2 == text3) ? "стоковая копия (архива нет в игре)" : "чистая копия")));
		}
		return gunSoundSfxResult;
	}

	private static string? StockArchive(GunSoundGameIndex index, string archiveName)
	{
		if (string.IsNullOrWhiteSpace(index.StockSfxDirectory))
		{
			return null;
		}
		string text = Path.Combine(index.StockSfxDirectory, Path.GetFileName(archiveName));
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	private static byte[]? StockBankBytes(GunSoundGameIndex index, string container, string archiveName, string inner, string? except = null)
	{
		if (index.StockSfxContainers.TryGetValue(container, out GunSoundArchiveRef value))
		{
			byte[] array = GunSoundArchives.TryRead(value);
			if (array != null)
			{
				return array;
			}
		}
		string text = StockArchive(index, archiveName);
		if (text == null || (except != null && string.Equals(Path.GetFullPath(text), Path.GetFullPath(except), StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		return GunSoundArchives.TryRead(new GunSoundArchiveRef(text, archiveName, inner));
	}

	private static void SkipBank(GunSoundSfxResult res, Options o, string container, string archive, string inner, Dictionary<uint, WavPcm> waves)
	{
		res.Skipped.Add(new GunSoundSfxSkippedBank(container, archive, inner, waves.Keys.ToList()));
		o.Log?.Invoke($"{container}: банк не прочитан ни из {archive}::{inner}, ни из стоковой копии - волн {waves.Count} пропущено");
	}

	public static Dictionary<string, Func<byte[]?>> BaseBanks(GunSoundGameIndex index, Func<string, string?>? cleanSfx, IEnumerable<(string ArchiveRel, string Inner, string BackupFile)>? awcBackups = null)
	{
		Dictionary<string, Func<byte[]>> dictionary = new Dictionary<string, Func<byte[]>>(StringComparer.OrdinalIgnoreCase);
		string fullPath = Path.GetFullPath(Path.Combine(index.GtaRoot, "x64", "audio", "sfx"));
		Dictionary<(string, string), string> dictionary2 = new Dictionary<(string, string), string>();
		foreach (var item in awcBackups ?? Array.Empty<(string, string, string)>())
		{
			dictionary2[(Norm(item.ArchiveRel), Norm(item.Inner))] = item.BackupFile;
		}
		Dictionary<string, string> dictionary3 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, GunSoundArchiveRef> container in index.Containers)
		{
			container.Deconstruct(out var key, out var value);
			string c = key;
			GunSoundArchiveRef where = value;
			string bak;
			if (IsSfxArchive(where, fullPath))
			{
				string name = Path.GetFileName(where.Disk);
				if (!dictionary3.TryGetValue(name, out var clean))
				{
					string key2 = name;
					string text = cleanSfx?.Invoke(name);
					key = (dictionary3[key2] = (clean = ((text != null && File.Exists(text)) ? text : null)));
				}
				if (clean != null)
				{
					GunSoundArchiveRef w = where with
					{
						Disk = clean
					};
					dictionary[c] = () => GunSoundArchives.TryRead(w) ?? StockBankBytes(index, c, name, where.Inner, clean);
				}
			}
			else if (dictionary2.TryGetValue((Norm(where.ArchiveRel), Norm(where.Inner)), out bak))
			{
				dictionary[c] = () => (!File.Exists(bak)) ? GunSoundArchives.TryRead(where) : File.ReadAllBytes(bak);
			}
		}
		GunSoundBankSpec.Remember(dictionary, new GunSoundBankSpec(new Dictionary<string, string>(dictionary3, StringComparer.OrdinalIgnoreCase), (awcBackups ?? Array.Empty<(string, string, string)>()).Select(((string ArchiveRel, string Inner, string BackupFile) b) => (ArchiveRel: b.ArchiveRel, Inner: b.Inner, BackupFile: b.BackupFile)).ToList()));
		return dictionary;
		static string Norm(string s)
		{
			return s.Replace('\\', '/').ToLowerInvariant();
		}
	}

	private static (IArchiveBinaryFile File, byte[] Bytes)? RestoreStockBank(IArchiveDirectory root, GunSoundGameIndex index, string container, string archiveName, GunSoundArchiveRef where, string source, Options o)
	{
		byte[] array = StockBankBytes(index, container, archiveName, where.Inner, source);
		if (array == null)
		{
			return null;
		}
		int num = where.Inner.LastIndexOf('/');
		IArchiveDirectory archiveDirectory = ((num < 0) ? root : GunSoundArchives.Dir(root, where.Inner.Substring(0, num)));
		if (archiveDirectory == null)
		{
			return null;
		}
		IArchiveBinaryFile archiveBinaryFile = archiveDirectory.CreateBinaryFile();
		string name;
		if (num >= 0)
		{
			string inner = where.Inner;
			int num2 = num + 1;
			name = inner.Substring(num2, inner.Length - num2);
		}
		else
		{
			name = where.Inner;
		}
		archiveBinaryFile.Name = name;
		archiveBinaryFile.Import(new MemoryStream(array));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)array.Length;
		o.Log?.Invoke($"{container}: в архиве нет банка - вернули стоковый ({array.Length:N0} Б)");
		return (archiveBinaryFile, array);
	}

	private static bool IsSfxArchive(GunSoundArchiveRef where, string sfxRoot)
	{
		if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(where.Disk)), sfxRoot, StringComparison.OrdinalIgnoreCase))
		{
			return !where.Inner.Contains(".rpf/", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static byte[] FitBank(string container, byte[] src, Dictionary<uint, WavPcm> waves, Options o, GunSoundSfxResult res)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		int count = res.Banks.Count;
		try
		{
			byte[] array;
			using (SoundWearShadow.Quiet())
			{
				array = FitBankInner(container, src, waves, o, res);
			}
			long residentGrowth = o.ResidentGrowth;
			object report;
			if (res.Banks.Count <= count)
			{
				report = null;
			}
			else
			{
				List<GunSoundSfxBankReport> banks = res.Banks;
				report = banks[banks.Count - 1];
			}
			SoundWearShadow.SoundFit(container, src, waves, residentGrowth, array, (GunSoundSfxBankReport?)report, null, stopwatch.ElapsedMilliseconds);
			return array;
		}
		catch (Exception ex)
		{
			SoundWearShadow.SoundFit(container, src, waves, o.ResidentGrowth, null, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static byte[] FitBankInner(string container, byte[] src, Dictionary<uint, WavPcm> waves, Options o, GunSoundSfxResult res)
	{
		long num = BankLimit(container, src.Length, o);
		GunSoundSfxBankReport gunSoundSfxBankReport = new GunSoundSfxBankReport
		{
			Container = container,
			VanillaBytes = src.Length,
			Limit = num
		};
		res.Banks.Add(gunSoundSfxBankReport);
		int num2 = 0;
		int[] rateCaps = RateCaps;
		for (int i = 0; i < rateCaps.Length; i++)
		{
			int num3 = rateCaps[i];
			byte[] array = AwcWaveReplacer.Replace(src, waves, out AwcReplaceReport report, container + ".awc", num3);
			gunSoundSfxBankReport.Waves = report;
			num2 = array.Length;
			if (array.Length <= num)
			{
				gunSoundSfxBankReport.Bytes = array.Length;
				gunSoundSfxBankReport.RateCap = num3;
				if (num3 > 0)
				{
					res.Warnings.Add(Loc.T("warn.gunSounds.bankResampled", ("bank", container), ("khz", ((double)num3 / 1000.0).ToString("0.#")), ("bytes", array.Length.ToString("N0"))));
				}
				{
					foreach (uint item in report.Missing)
					{
						res.Warnings.Add(Loc.T("warn.gunSounds.bankWaveMissing", ("bank", container), ("wave", $"0x{item:X8}")));
					}
					return array;
				}
			}
			o.Log?.Invoke($"{container}: {array.Length:N0} Б при пределе {num:N0} (частота {((num3 == 0) ? "исходная" : (num3 + " Гц"))})");
		}
		Dictionary<uint, WavPcm> dictionary = waves.ToDictionary((KeyValuePair<uint, WavPcm> kv) => kv.Key, (KeyValuePair<uint, WavPcm> kv) => (kv.Value.SampleRate <= 16000) ? kv.Value : kv.Value.Resample(16000));
		double keep = 1.0;
		for (int num4 = 0; num4 < 4; num4++)
		{
			int num5 = Math.Max(1, dictionary.Values.Sum((WavPcm w) => w.SampleCount * 2));
			keep *= Math.Clamp(1.0 - (double)(num2 - num) / (double)num5, 0.05, 0.95);
			Dictionary<uint, WavPcm> waves2 = dictionary.ToDictionary((KeyValuePair<uint, WavPcm> kv) => kv.Key, (KeyValuePair<uint, WavPcm> kv) => kv.Value.Truncate(Math.Max(20, (int)((double)kv.Value.DurationMs * keep)), 15.0));
			byte[] array2 = AwcWaveReplacer.Replace(src, waves2, out AwcReplaceReport report2, container + ".awc", 16000);
			gunSoundSfxBankReport.Waves = report2;
			num2 = array2.Length;
			if (array2.Length <= num)
			{
				gunSoundSfxBankReport.Bytes = array2.Length;
				gunSoundSfxBankReport.RateCap = 16000;
				gunSoundSfxBankReport.Trim = keep;
				res.Warnings.Add(Loc.T("warn.gunSounds.bankTrimmed", ("bank", container), ("share", keep.ToString("P0"))));
				return array2;
			}
		}
		throw new GunSoundBankBudgetException(container, num2, num);
	}

	public static byte[]? ReadEntry(GunSoundArchiveRef where)
	{
		return GunSoundArchives.TryRead(where);
	}

	public static byte[] ApplyAwcPatch(GunSoundAwcPatch patch)
	{
		byte[] old = null;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(patch.ArchiveDisk))
		{
			if (!ReplaceAt(rageArchiveWrapper.Root, patch.Inner.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries), 0, patch.Bytes, hashSet, ref old))
			{
				throw new FileNotFoundException(Loc.T("error.gunSounds.archiveEntryMissing", ("archive", patch.ArchiveRel), ("entry", patch.Inner)));
			}
			rageArchiveWrapper.Flush();
		}
		if (!PatchCustomizationSupport.FixLiveArchiveChecksums(patch.ArchiveDisk, hashSet))
		{
			throw new InvalidOperationException(Loc.T("error.gunSounds.archiveNotSealedAfter", ("archive", patch.ArchiveRel), ("entry", patch.Inner)));
		}
		return old ?? Array.Empty<byte>();
	}

	public static void ApplyAwcPatches(IReadOnlyList<GunSoundAwcPatch> patches, Action<string>? trace = null)
	{
		if (patches.Count == 0)
		{
			return;
		}
		string disk = patches[0].ArchiveDisk;
		if (patches.Any((GunSoundAwcPatch p) => !string.Equals(p.ArchiveDisk, disk, StringComparison.OrdinalIgnoreCase)))
		{
			throw new ArgumentException("patches of different archives", "patches");
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<(string[], byte[], string)> items = patches.Select((GunSoundAwcPatch p) => (Parts: p.Inner.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries), Bytes: p.Bytes, Inner: p.Inner)).ToList();
		Stopwatch stopwatch = Stopwatch.StartNew();
		long value = 0L;
		try
		{
			value = new FileInfo(disk).Length >> 20;
		}
		catch
		{
		}
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(disk))
		{
			string text = ReplaceMany(rageArchiveWrapper.Root, items, 0, hashSet);
			if (text != null)
			{
				throw new FileNotFoundException(Loc.T("error.gunSounds.archiveEntryMissing", ("archive", patches[0].ArchiveRel), ("entry", text)));
			}
			rageArchiveWrapper.Flush();
		}
		long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
		bool flag = PatchCustomizationSupport.FixLiveArchiveChecksums(disk, hashSet);
		trace?.Invoke($"{patches[0].ArchiveRel}: {value} МБ, банков {patches.Count}, запись {elapsedMilliseconds} мс, печать {stopwatch.ElapsedMilliseconds - elapsedMilliseconds} мс");
		if (flag)
		{
			return;
		}
		throw new InvalidOperationException(Loc.T("error.gunSounds.archiveNotSealedAfter", ("archive", patches[0].ArchiveRel), ("entry", patches[0].Inner)));
	}

	public static void FlushArchive(string archiveDisk)
	{
		int num = 0;
		while (true)
		{
			try
			{
				if (!File.Exists(archiveDisk))
				{
					break;
				}
				using FileStream fileStream = new FileStream(archiveDisk, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
				fileStream.Flush(flushToDisk: true);
				break;
			}
			catch (Exception ex) when ((ex is FileNotFoundException || ex is DirectoryNotFoundException) ? true : false)
			{
				break;
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
			{
				if (num >= FlushRetryMs.Length)
				{
					throw;
				}
				Thread.Sleep(FlushRetryMs[num]);
			}
			num++;
		}
	}

	private static string? ReplaceMany(IArchiveDirectory dir, List<(string[] Parts, byte[] Bytes, string Inner)> items, int i, ISet<string> touched)
	{
		foreach (IGrouping<string, (string[], byte[], string)> item in items.GroupBy(((string[] Parts, byte[] Bytes, string Inner) x) => x.Parts[i], StringComparer.OrdinalIgnoreCase))
		{
			string name = item.Key;
			foreach (var item2 in item.Where(((string[] Parts, byte[] Bytes, string Inner) x) => x.Parts.Length - 1 == i).ToList())
			{
				if (!(dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
				{
					return item2.Item3;
				}
				archiveBinaryFile.Import(new MemoryStream(item2.Item2));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)item2.Item2.Length;
			}
			List<(string[], byte[], string)> list = item.Where(((string[] Parts, byte[] Bytes, string Inner) x) => x.Parts.Length - 1 > i).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory != null)
			{
				string text = ReplaceMany(archiveDirectory, list, i + 1, touched);
				if (text != null)
				{
					return text;
				}
				continue;
			}
			if (name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile2)
			{
				using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archiveBinaryFile2.GetStream(), archiveBinaryFile2.Name, leaveOpen: true))
				{
					string text2 = ReplaceMany(rageArchiveWrapper.Root, list, i + 1, touched);
					if (text2 != null)
					{
						return text2;
					}
					rageArchiveWrapper.Flush();
					touched.Add(archiveBinaryFile2.Name);
				}
				continue;
			}
			return list[0].Item3;
		}
		return null;
	}

	private static bool ReplaceAt(IArchiveDirectory dir, string[] parts, int i, byte[] bytes, ISet<string> touched, ref byte[]? old)
	{
		string name = parts[i];
		if (i == parts.Length - 1)
		{
			if (!(dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
			{
				return false;
			}
			old = PatchCustomizationSupport.GetRealFileBytes(archiveBinaryFile);
			archiveBinaryFile.Import(new MemoryStream(bytes));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
			return true;
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return ReplaceAt(archiveDirectory, parts, i + 1, bytes, touched, ref old);
		}
		if (name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile2)
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archiveBinaryFile2.GetStream(), archiveBinaryFile2.Name, leaveOpen: true);
			if (!ReplaceAt(rageArchiveWrapper.Root, parts, i + 1, bytes, touched, ref old))
			{
				return false;
			}
			rageArchiveWrapper.Flush();
			touched.Add(archiveBinaryFile2.Name);
			return true;
		}
		return false;
	}
}
