using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Gunsmith;

public static class WeaponRpfMutator
{
	public const string WeaponRpfName = "miami_weapon.rpf";

	private const long ShrunkCacheCapBytes = 1073741824L;

	public const int BROKEN_STUB_MAX_SIZE = 4096;

	private static readonly string[] SourceNameCandidates = new string[3] { "miami_weapon.rpf", "weapon.rpf", "weapons.rpf" };

	public static Action<string, string>? LogInfo { get; set; }

	internal static long ShrinkTarget { get; set; } = 100663296L;

	public static byte[] Apply(byte[] sourceRpfBytes, IEnumerable<string> filenamesToRemove, IReadOnlyDictionary<string, byte[]> filesToAdd, IReadOnlyDictionary<string, byte[]>? filesToAddIfMissing = null, bool addMissing = true)
	{
		IReadOnlyList<string> removeList = (filenamesToRemove as IReadOnlyList<string>) ?? filenamesToRemove.ToList();
		if (WeaponsPrimary.Mutate(sourceRpfBytes, removeList, filesToAdd, filesToAddIfMissing, addMissing, out byte[] built) && built != null && built.Length > 0)
		{
			return built;
		}
		WeaponsCoreShadow.Ticket t = WeaponsCoreShadow.StartMutate(sourceRpfBytes ?? Array.Empty<byte>(), removeList, filesToAdd, filesToAddIfMissing, addMissing);
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			byte[] array = ShrinkPass(sourceRpfBytes, () => ApplyMg(sourceRpfBytes, removeList, filesToAdd, filesToAddIfMissing, addMissing));
			WeaponsCoreShadow.FinishBytes(t, array, null, stopwatch.ElapsedMilliseconds);
			return array;
		}
		catch (Exception ex)
		{
			WeaponsCoreShadow.FinishBytes(t, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static byte[] ApplyMg(byte[] sourceRpfBytes, IEnumerable<string> filenamesToRemove, IReadOnlyDictionary<string, byte[]> filesToAdd, IReadOnlyDictionary<string, byte[]>? filesToAddIfMissing, bool addMissing)
	{
		if (sourceRpfBytes == null || sourceRpfBytes.Length == 0)
		{
			throw new ArgumentException("source rpf bytes empty", "sourceRpfBytes");
		}
		HashSet<string> collection = new HashSet<string>(filenamesToRemove.Select(NormalizeName), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item3 in filesToAdd)
		{
			item3.Deconstruct(out key, out value);
			string name = key;
			byte[] array = value;
			string text = NormalizeName(name);
			if (!string.IsNullOrEmpty(text) && array != null && array.Length != 0)
			{
				dictionary[text] = array;
			}
		}
		HashSet<string> hashSet = new HashSet<string>(collection, StringComparer.OrdinalIgnoreCase);
		foreach (string key2 in dictionary.Keys)
		{
			hashSet.Add(key2);
		}
		HashSet<string> hashSet2 = new HashSet<string>(dictionary.Keys, StringComparer.OrdinalIgnoreCase);
		byte[] value2 = null;
		if (filesToAddIfMissing != null && filesToAddIfMissing.Count > 0)
		{
			filesToAddIfMissing.TryGetValue("w_sr_mr_mk2_barrel_1.ydr", out value2);
		}
		(RageArchiveWrapper7 arc, string dir) tuple = OpenSourceTolerant(sourceRpfBytes);
		RageArchiveWrapper7 item = tuple.arc;
		string item2 = tuple.dir;
		string text2 = MakeTemp("rpfmut_dst");
		try
		{
			using (item)
			{
				RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text2);
				try
				{
					rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
					int num = 0;
					int num2 = 0;
					int num3 = 0;
					int num4 = 0;
					IArchiveFile[] files = item.Root.GetFiles();
					foreach (IArchiveFile archiveFile in files)
					{
						string text3 = NormalizeName(archiveFile.Name);
						if (hashSet.Contains(text3))
						{
							if (dictionary.ContainsKey(text3))
							{
								num3++;
							}
							else
							{
								num2++;
							}
							continue;
						}
						if (value2 != null && archiveFile.Size <= 4096)
						{
							using MemoryStream memoryStream = new MemoryStream();
							archiveFile.Export(memoryStream);
							if (OverlayStubCheck.IsBrokenOverlayStub(archiveFile.Name, memoryStream.GetBuffer().AsSpan(0, (int)memoryStream.Length)))
							{
								byte[] data = (filesToAddIfMissing.TryGetValue(text3, out byte[] value3) ? value3 : value2);
								AddRawFile(rageArchiveWrapper.Root, archiveFile.Name, data);
								hashSet2.Add(text3);
								num4++;
								continue;
							}
						}
						CopyFile(archiveFile, rageArchiveWrapper.Root);
						hashSet2.Add(text3);
						num++;
					}
					int num5 = 0;
					IArchiveDirectory[] directories = item.Root.GetDirectories();
					foreach (IArchiveDirectory src in directories)
					{
						num5 += CopyDirectoryTree(src, rageArchiveWrapper.Root);
					}
					int num6 = 0;
					foreach (KeyValuePair<string, byte[]> item4 in dictionary)
					{
						item4.Deconstruct(out key, out value);
						string fileName = key;
						byte[] data2 = value;
						AddRawFile(rageArchiveWrapper.Root, fileName, data2);
						num6++;
					}
					int num7 = 0;
					if (addMissing && filesToAddIfMissing != null && filesToAddIfMissing.Count > 0)
					{
						foreach (KeyValuePair<string, byte[]> item5 in filesToAddIfMissing)
						{
							item5.Deconstruct(out key, out value);
							string name2 = key;
							byte[] array2 = value;
							string text4 = NormalizeName(name2);
							if (!string.IsNullOrEmpty(text4) && array2 != null && array2.Length != 0 && !hashSet2.Contains(text4))
							{
								AddRawFile(rageArchiveWrapper.Root, text4, array2);
								num7++;
							}
						}
					}
					rageArchiveWrapper.FileName = Path.GetFileName(text2);
					rageArchiveWrapper.Flush();
				}
				finally
				{
					rageArchiveWrapper.Dispose();
				}
			}
			ArchiveFixer.FixOrThrow(text2, "miami_weapon.rpf");
			return File.ReadAllBytes(text2);
		}
		finally
		{
			try
			{
				Directory.Delete(item2, recursive: true);
			}
			catch
			{
			}
			TryDelete(text2);
		}
	}

	public static byte[] NormalizeAndFix(byte[] weaponRpfBytes, IReadOnlyDictionary<string, byte[]>? filesToAddIfMissing = null, bool addMissing = true)
	{
		return Apply(weaponRpfBytes, Array.Empty<string>(), new Dictionary<string, byte[]>(), filesToAddIfMissing, addMissing);
	}

	public static byte[] RemoveFiles(byte[] sourceRpfBytes, IEnumerable<string> filenamesToRemove)
	{
		return ShrinkPass(sourceRpfBytes, () => RemoveFilesMg(sourceRpfBytes, filenamesToRemove));
	}

	private static byte[] RemoveFilesMg(byte[] sourceRpfBytes, IEnumerable<string> filenamesToRemove)
	{
		if (sourceRpfBytes == null || sourceRpfBytes.Length == 0)
		{
			throw new ArgumentException("source rpf bytes empty", "sourceRpfBytes");
		}
		HashSet<string> hashSet = new HashSet<string>(filenamesToRemove.Select(NormalizeName), StringComparer.OrdinalIgnoreCase);
		(RageArchiveWrapper7 arc, string dir) tuple = OpenSourceTolerant(sourceRpfBytes);
		RageArchiveWrapper7 item = tuple.arc;
		string item2 = tuple.dir;
		string text = MakeTemp("rpfmut_dst");
		try
		{
			using (item)
			{
				RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text);
				try
				{
					rageArchiveWrapper.archive_.Encryption = item.archive_.Encryption;
					int num = 0;
					int num2 = 0;
					IArchiveFile[] files = item.Root.GetFiles();
					foreach (IArchiveFile archiveFile in files)
					{
						string item3 = NormalizeName(archiveFile.Name);
						if (hashSet.Contains(item3))
						{
							num2++;
							continue;
						}
						CopyFile(archiveFile, rageArchiveWrapper.Root);
						num++;
					}
					rageArchiveWrapper.FileName = Path.GetFileName(text);
					rageArchiveWrapper.Flush();
				}
				finally
				{
					rageArchiveWrapper.Dispose();
				}
			}
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				Directory.Delete(item2, recursive: true);
			}
			catch
			{
			}
			TryDelete(text);
		}
	}

	public static byte[] AddFiles(byte[] sourceRpfBytes, IReadOnlyDictionary<string, byte[]> filesToAdd)
	{
		return ShrinkPass(sourceRpfBytes, () => AddFilesMg(sourceRpfBytes, filesToAdd));
	}

	private static byte[] AddFilesMg(byte[] sourceRpfBytes, IReadOnlyDictionary<string, byte[]> filesToAdd)
	{
		if (sourceRpfBytes == null || sourceRpfBytes.Length == 0)
		{
			throw new ArgumentException("source rpf bytes empty", "sourceRpfBytes");
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item3 in filesToAdd)
		{
			item3.Deconstruct(out key, out value);
			string name = key;
			byte[] array = value;
			string text = NormalizeName(name);
			if (!string.IsNullOrEmpty(text) && array != null && array.Length != 0)
			{
				dictionary[text] = array;
			}
		}
		if (dictionary.Count == 0)
		{
			return sourceRpfBytes;
		}
		(RageArchiveWrapper7 arc, string dir) tuple = OpenSourceTolerant(sourceRpfBytes);
		RageArchiveWrapper7 item = tuple.arc;
		string item2 = tuple.dir;
		string text2 = MakeTemp("rpfmut_dst");
		try
		{
			using (item)
			{
				RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text2);
				try
				{
					rageArchiveWrapper.archive_.Encryption = item.archive_.Encryption;
					int num = 0;
					int num2 = 0;
					IArchiveFile[] files = item.Root.GetFiles();
					foreach (IArchiveFile archiveFile in files)
					{
						string key2 = NormalizeName(archiveFile.Name);
						if (dictionary.ContainsKey(key2))
						{
							num2++;
							continue;
						}
						CopyFile(archiveFile, rageArchiveWrapper.Root);
						num++;
					}
					foreach (KeyValuePair<string, byte[]> item4 in dictionary)
					{
						item4.Deconstruct(out key, out value);
						string fileName = key;
						byte[] data = value;
						AddRawFile(rageArchiveWrapper.Root, fileName, data);
					}
					rageArchiveWrapper.FileName = Path.GetFileName(text2);
					rageArchiveWrapper.Flush();
				}
				finally
				{
					rageArchiveWrapper.Dispose();
				}
			}
			return File.ReadAllBytes(text2);
		}
		finally
		{
			try
			{
				Directory.Delete(item2, recursive: true);
			}
			catch
			{
			}
			TryDelete(text2);
		}
	}

	public static string Sha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(data)).ToLowerInvariant();
	}

	private static byte[] ShrinkPass(byte[] source, Func<byte[]> run)
	{
		GunsmithShadow.ShrinkTap t = GunsmithShadow.BeginShrinkPass(ShrinkTarget);
		try
		{
			byte[] result = run();
			GunsmithShadow.EndShrinkPass(t, source, null);
			return result;
		}
		catch (Exception ex)
		{
			GunsmithShadow.EndShrinkPass(t, source, ex.GetType().Name + ": " + ex.Message);
			throw;
		}
	}

	private static void CopyFile(IArchiveFile src, IArchiveDirectory destDir)
	{
		GunsmithShadow.NoteCopied(src.Name ?? "");
		if (src is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			if (RpfEntrySanity.RejectReason(archiveBinaryFile.Name, memoryStream.ToArray()) == null)
			{
				RpfBinaryCopy.Write(destDir, archiveBinaryFile.Name, memoryStream.ToArray(), archiveBinaryFile.IsEncrypted, archiveBinaryFile.IsCompressed, archiveBinaryFile.UncompressedSize);
			}
			return;
		}
		if (!(src is IArchiveResourceFile archiveResourceFile))
		{
			return;
		}
		IArchiveResourceFile archiveResourceFile2 = destDir.CreateResourceFile();
		archiveResourceFile2.Name = archiveResourceFile.Name;
		if (OversizedResourceShrinker.IsOversizedEntry(archiveResourceFile, ShrinkTarget))
		{
			byte[] array = ShrinkCached(archiveResourceFile);
			if (array != null)
			{
				archiveResourceFile2.Import(new MemoryStream(array));
				return;
			}
		}
		using MemoryStream memoryStream2 = new MemoryStream();
		archiveResourceFile.Export(memoryStream2);
		memoryStream2.Position = 0L;
		archiveResourceFile2.Import(memoryStream2);
	}

	private static byte[]? ShrinkCached(IArchiveFile rsc)
	{
		byte[] array;
		try
		{
			array = OversizedResourceShrinker.ReadEntryBytes(rsc);
		}
		catch
		{
			GunsmithShadow.NoteShrink(rsc.Name ?? "", -1L, null);
			return null;
		}
		long before = -1L;
		try
		{
			before = OversizedResourceShrinker.PayloadSizeFromHeader(array);
		}
		catch
		{
		}
		string text = Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "shrunk");
		string path = Path.Combine(text, Sha256(array).Substring(0, 32) + ((ShrinkTarget == 100663296) ? "" : ("-t" + ShrinkTarget)) + ".rsc");
		try
		{
			if (File.Exists(path))
			{
				File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
				byte[] array2 = File.ReadAllBytes(path);
				GunsmithShadow.NoteShrink(rsc.Name ?? "", before, array2);
				return array2;
			}
		}
		catch
		{
		}
		OversizedResourceShrinker.Outcome outcome;
		try
		{
			outcome = OversizedResourceShrinker.ShrinkIfNeeded(rsc.Name ?? "", array, ShrinkTarget, batch: true);
		}
		catch
		{
			GunsmithShadow.NoteShrink(rsc.Name ?? "", before, null);
			return null;
		}
		GunsmithShadow.NoteShrink(rsc.Name ?? "", before, outcome.Changed ? outcome.Bytes : null);
		if (!outcome.Changed)
		{
			return null;
		}
		LogInfo?.Invoke("gunpack", "ужато больше 100 МБ: " + OversizedResourceShrinker.Describe(rsc.Name ?? "", outcome));
		try
		{
			Directory.CreateDirectory(text);
			File.WriteAllBytes(path, outcome.Bytes);
			long num = 0L;
			foreach (FileInfo item in from f in new DirectoryInfo(text).GetFiles("*.rsc")
				orderby f.LastWriteTimeUtc descending
				select f)
			{
				if ((num += item.Length) > 1073741824)
				{
					item.Delete();
				}
			}
		}
		catch (Exception)
		{
		}
		return outcome.Bytes;
	}

	private static int CopyDirectoryTree(IArchiveDirectory src, IArchiveDirectory destParent)
	{
		IArchiveDirectory archiveDirectory = destParent.CreateDirectory();
		archiveDirectory.Name = src.Name;
		int num = 0;
		IArchiveFile[] files = src.GetFiles();
		for (int i = 0; i < files.Length; i++)
		{
			CopyFile(files[i], archiveDirectory);
			num++;
		}
		IArchiveDirectory[] directories = src.GetDirectories();
		foreach (IArchiveDirectory src2 in directories)
		{
			num += CopyDirectoryTree(src2, archiveDirectory);
		}
		return num;
	}

	private static void AddRawFile(IArchiveDirectory dir, string fileName, byte[] data)
	{
		if (RpfEntrySanity.RejectReason(fileName, data) != null)
		{
			return;
		}
		if (IsRsc7Resource(data))
		{
			IArchiveResourceFile archiveResourceFile = dir.CreateResourceFile();
			archiveResourceFile.Name = fileName;
			using MemoryStream stream = new MemoryStream(data);
			archiveResourceFile.Import(stream);
			return;
		}
		IArchiveBinaryFile archiveBinaryFile = dir.CreateBinaryFile();
		archiveBinaryFile.Name = fileName;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.UncompressedSize = data.LongLength;
		using MemoryStream stream2 = new MemoryStream(data);
		archiveBinaryFile.Import(stream2);
	}

	private static bool IsRsc7Resource(byte[] data)
	{
		return RpfEntrySanity.IsRsc7(data);
	}

	public static bool IsBrokenOverlayStub(ReadOnlySpan<byte> container)
	{
		return OverlayStubCheck.IsBrokenOverlayStub(container);
	}

	private static string NormalizeName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return string.Empty;
		}
		int num = name.LastIndexOfAny(new char[2] { '/', '\\' });
		if (num < 0)
		{
			return name;
		}
		return name.Substring(num + 1);
	}

	private static string WriteTemp(byte[] bytes, string tag)
	{
		string text = MakeTemp(tag);
		File.WriteAllBytes(text, bytes);
		return text;
	}

	public static List<(string Name, long Size)> RootFiles(byte[] rpfBytes)
	{
		var (rageArchiveWrapper, path) = OpenSourceTolerant(rpfBytes);
		try
		{
			using (rageArchiveWrapper)
			{
				return (from f in rageArchiveWrapper.Root.GetFiles()
					select (Name: f.Name, f.Size)).ToList();
			}
		}
		finally
		{
			try
			{
				Directory.Delete(path, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static List<(string Path, long Size)> AllEntries(byte[] rpfBytes)
	{
		var (rageArchiveWrapper, path) = OpenSourceTolerant(rpfBytes);
		try
		{
			using (rageArchiveWrapper)
			{
				List<(string Path, long Size)> res = new List<(string, long)>();
				Walk(rageArchiveWrapper.Root, "");
				return res;
				void Walk(IArchiveDirectory d, string prefix)
				{
					IArchiveFile[] files = d.GetFiles();
					foreach (IArchiveFile archiveFile in files)
					{
						res.Add((prefix + archiveFile.Name, archiveFile.Size));
					}
					IArchiveDirectory[] directories = d.GetDirectories();
					foreach (IArchiveDirectory archiveDirectory in directories)
					{
						Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
					}
				}
			}
		}
		finally
		{
			try
			{
				Directory.Delete(path, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static Dictionary<string, byte[]> ReadRootFiles(byte[] rpfBytes, Func<string, long, bool> want)
	{
		var (rageArchiveWrapper, path) = OpenSourceTolerant(rpfBytes);
		try
		{
			using (rageArchiveWrapper)
			{
				Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
				IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (want(archiveFile.Name, archiveFile.Size) && !dictionary.ContainsKey(archiveFile.Name))
					{
						using MemoryStream memoryStream = new MemoryStream();
						archiveFile.Export(memoryStream);
						dictionary[archiveFile.Name] = memoryStream.ToArray();
					}
				}
				return dictionary;
			}
		}
		finally
		{
			try
			{
				Directory.Delete(path, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static GunpackAttachmentsLook.Result ClassifyAttachments(byte[] rpfBytes)
	{
		var (rageArchiveWrapper, path) = OpenSourceTolerant(rpfBytes);
		try
		{
			using (rageArchiveWrapper)
			{
				Dictionary<string, IArchiveFile> byName = new Dictionary<string, IArchiveFile>(StringComparer.OrdinalIgnoreCase);
				IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (OverlayStubPolicy.IsAttachment(archiveFile.Name))
					{
						byName.TryAdd(archiveFile.Name, archiveFile);
					}
				}
				return GunpackAttachmentsLook.Classify(byName.Values.Select((IArchiveFile f) => (Name: f.Name, f.Size)), (string name) =>
				{
					if (!byName.TryGetValue(name, out IArchiveFile value))
					{
						return (byte[]?)null;
					}
					using MemoryStream memoryStream = new MemoryStream();
					value.Export(memoryStream);
					return memoryStream.ToArray();
				});
			}
		}
		finally
		{
			try
			{
				Directory.Delete(path, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static (RageArchiveWrapper7 arc, string dir) OpenSourceTolerant(byte[] bytes)
	{
		string text = Path.Combine(Path.GetTempPath(), "rpfmut_src_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		Directory.CreateDirectory(text);
		Exception ex = null;
		string[] sourceNameCandidates = SourceNameCandidates;
		foreach (string text2 in sourceNameCandidates)
		{
			string text3 = Path.Combine(text, text2);
			try
			{
				File.WriteAllBytes(text3, bytes);
				RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text3);
				if (rageArchiveWrapper.Root.GetFiles().Length == 0)
				{
					rageArchiveWrapper.Dispose();
					TryDelete(text3);
					continue;
				}
				GunsmithShadow.NoteShrinkSource(text2);
				return (arc: rageArchiveWrapper, dir: text);
			}
			catch (Exception ex2)
			{
				ex = ex2;
				TryDelete(text3);
			}
		}
		try
		{
			Directory.Delete(text, recursive: true);
		}
		catch
		{
		}
		throw ex ?? new Exception("RPF7 has no directory entries - file is malformed or uses an unsupported format.");
	}

	private static string MakeTemp(string tag)
	{
		return Path.Combine(Path.GetTempPath(), tag + "_" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".rpf");
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}
}
