using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MiamiGraphics.Core.I18n;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;
using RageLib.Resources.GTA5;

namespace MiamiGraphics.Core.Injector;

public static class RpfIntegrityProbe
{
	public sealed record Entry(string Path, bool IsResource, long Offset, long StoredSize, long PayloadSize, bool Encrypted = false);

	public sealed record Verdict(bool Ok, string Reason, int EntryCount, Entry? Offender, IReadOnlyList<Entry> Largest)
	{
		public static Verdict Fail(string reason, int count = 0, Entry? offender = null, IReadOnlyList<Entry>? largest = null)
		{
			return new Verdict(Ok: false, reason, count, offender, largest ?? Array.Empty<Entry>());
		}
	}

	public const long GameEntryLimitBytes = 104857600L;

	private const int BlockSize = 512;

	private const uint Rpf7Ident = 1380992567u;

	public const long SoundCutMaxBytes = 4096L;

	public static Verdict CheckFile(string path, int sampleTail = 24, string? nameAsInGame = null)
	{
		if (KeysMissing(out Verdict skipped))
		{
			return skipped;
		}
		try
		{
			string text = (string.IsNullOrEmpty(nameAsInGame) ? Path.GetFileName(path) : nameAsInGame);
			RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(path, text);
			if (!rpfCheck.IsRpf7)
			{
				return Verdict.Fail(Loc.T("error.probe.notRpf7", ("detail", rpfCheck.Detail)));
			}
			if (!rpfCheck.GameCanRead)
			{
				return Verdict.Fail(Loc.T("error.probe.tocUnreadable", ("detail", rpfCheck.Detail)));
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(fileStream, text, leaveOpen: true);
			List<Entry> entries = Collect(rageArchiveWrapper.archive_.Root, "");
			return Audit(fileStream, entries, sampleTail, checkLimit: false);
		}
		catch (Exception ex)
		{
			return Verdict.Fail(ex.GetType().Name + ": " + ex.Message);
		}
	}

	public static bool IsSoundCut(string path, string? nameAsInGame = null)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length > 4096 || fileInfo.Length < 512)
			{
				return false;
			}
			if (KeysMissing(out Verdict _))
			{
				return false;
			}
			string text = (string.IsNullOrEmpty(nameAsInGame) ? fileInfo.Name : nameAsInGame);
			RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(path, text);
			if (!rpfCheck.IsRpf7 || !rpfCheck.GameCanRead)
			{
				return false;
			}
			using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, text, leaveOpen: true);
			return Collect(rageArchiveWrapper.archive_.Root, "").Count == 0;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static Verdict CheckBytes(byte[] data, string nameAsInGame)
	{
		if (KeysMissing(out Verdict skipped))
		{
			return skipped;
		}
		try
		{
			RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(data, nameAsInGame);
			if (!rpfCheck.IsRpf7)
			{
				return Verdict.Fail(Loc.T("error.probe.notRpf7", ("detail", rpfCheck.Detail)));
			}
			if (!rpfCheck.GameCanRead)
			{
				return Verdict.Fail(Loc.T("error.probe.tocUnreadable", ("detail", rpfCheck.Detail)));
			}
			using MemoryStream memoryStream = new MemoryStream(data, writable: false);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, nameAsInGame, leaveOpen: true);
			List<Entry> entries = Collect(rageArchiveWrapper.archive_.Root, "");
			return Audit(memoryStream, entries, int.MaxValue, checkLimit: true);
		}
		catch (Exception ex)
		{
			return Verdict.Fail(ex.GetType().Name + ": " + ex.Message);
		}
	}

	public static string Describe(Verdict v, int top = 5)
	{
		string text = string.Join(", ", from e in v.Largest.Take(top)
			select e.Path + " (" + Mb(e.PayloadSize) + ")");
		string text2 = $"{v.EntryCount} записей";
		string obj = ((text.Length > 0) ? (", самые тяжёлые: " + text) : "");
		string? text3;
		if (v.Ok)
		{
			text3 = ((v.Reason.Length > 0) ? ("; " + v.Reason) : "");
		}
		else
		{
			text3 = "; ОТКАЗ: " + v.Reason;
		}
		return text2 + obj + text3;
	}

	public static string Mb(long bytes)
	{
		return $"{(double)bytes / 1048576.0:F1} МБ";
	}

	private static string MbUi(long bytes)
	{
		return Loc.T("misc.sizeMb", ("value", ((double)bytes / 1048576.0).ToString("F1")));
	}

	private static bool KeysMissing(out Verdict skipped)
	{
		byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
		if (pC_NG_KEYS != null && pC_NG_KEYS.Length > 0)
		{
			skipped = null;
			return false;
		}
		skipped = new Verdict(Ok: true, "NG-ключи не загружены - проверка содержимого пропущена", 0, null, Array.Empty<Entry>());
		return true;
	}

	private static List<Entry> Collect(RageArchiveDirectory7 dir, string prefix)
	{
		List<Entry> res = new List<Entry>();
		Walk(dir, prefix);
		return res;
		void Walk(RageArchiveDirectory7 d, string p)
		{
			foreach (IRageArchiveEntry7 file in d.Files)
			{
				if (!(file is RageArchiveResourceFile7 rageArchiveResourceFile))
				{
					if (file is RageArchiveBinaryFile7 rageArchiveBinaryFile)
					{
						long storedSize = ((rageArchiveBinaryFile.FileSize != 0) ? rageArchiveBinaryFile.FileSize : rageArchiveBinaryFile.FileUncompressedSize);
						res.Add(new Entry(p + rageArchiveBinaryFile.Name, IsResource: false, (long)rageArchiveBinaryFile.FileOffset * 512L, storedSize, rageArchiveBinaryFile.FileUncompressedSize, rageArchiveBinaryFile.IsEncrypted));
					}
				}
				else
				{
					res.Add(new Entry(p + rageArchiveResourceFile.Name, IsResource: true, (long)rageArchiveResourceFile.FileOffset * 512L, rageArchiveResourceFile.FileSize, ResourceFile_GTA5_pc.PayloadSizeFromFlags(rageArchiveResourceFile.SystemFlags, rageArchiveResourceFile.GraphicsFlags)));
				}
			}
			foreach (RageArchiveDirectory7 directory in d.Directories)
			{
				Walk(directory, p + directory.Name + "/");
			}
		}
	}

	private static Verdict Audit(Stream s, List<Entry> entries, int sampleTail, bool checkLimit)
	{
		if (entries.Count == 0)
		{
			return Verdict.Fail(Loc.T("error.probe.noEntries"));
		}
		List<Entry> list = entries.OrderByDescending((Entry e) => e.PayloadSize).Take(8).ToList();
		if (checkLimit)
		{
			Entry entry = list.FirstOrDefault((Entry e) => e.PayloadSize > 104857600);
			if ((object)entry != null)
			{
				return Verdict.Fail(Loc.T("error.probe.entryOverLimit", ("path", entry.Path), ("v", MbUi(entry.PayloadSize)), ("v2", MbUi(104857600L))), entries.Count, entry, list);
			}
		}
		long length = s.Length;
		List<Entry> list2 = entries.OrderByDescending((Entry e) => e.Offset).Take(sampleTail).Concat(entries.OrderBy((Entry e) => e.Offset).Take(4))
			.Distinct()
			.ToList();
		byte[] array = new byte[65536];
		foreach (Entry item in list2)
		{
			if (item.Offset < 0 || item.Offset + item.StoredSize > length)
			{
				return Verdict.Fail(Loc.T("error.probe.entryBeyondEof", ("path", item.Path), ("offset", item.Offset), ("storedSize", item.StoredSize), ("len", length)), entries.Count, item, list);
			}
			if (item.StoredSize == 0L)
			{
				continue;
			}
			s.Position = item.Offset;
			int num = (int)Math.Min(array.Length, item.StoredSize);
			int num2 = ReadFully(s, array, num);
			if (num2 < num)
			{
				return Verdict.Fail(Loc.T("error.probe.entryFileTooShort", ("path", item.Path)), entries.Count, item, list);
			}
			if (num2 >= 4096 && AllZero(array, 0, 4096))
			{
				return Verdict.Fail(Loc.T("error.probe.entryZeroHead", ("path", item.Path)), entries.Count, item, list);
			}
			if ((item.IsResource || item.Encrypted || item.StoredSize != item.PayloadSize || item.Path.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)) && item.StoredSize > 2L * (long)array.Length)
			{
				s.Position = item.Offset + item.StoredSize - array.Length;
				if (ReadFully(s, array, array.Length) == array.Length && AllZero(array, 0, array.Length))
				{
					return Verdict.Fail(Loc.T("error.probe.entryZeroTail", ("path", item.Path)), entries.Count, item, list);
				}
				s.Position = item.Offset;
				num2 = ReadFully(s, array, num);
			}
			if (item.IsResource)
			{
				if (num2 > 24 && !InflatesSome(array, 16, num2 - 16))
				{
					return Verdict.Fail(Loc.T("error.probe.resourceNotInflatable", ("path", item.Path)), entries.Count, item, list);
				}
			}
			else if (item.Path.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				if (num2 >= 4 && BitConverter.ToUInt32(array, 0) != 1380992567)
				{
					return Verdict.Fail(Loc.T("error.probe.nestedNotRpf7", ("path", item.Path)), entries.Count, item, list);
				}
			}
			else if (!item.Encrypted && item.StoredSize != item.PayloadSize && item.PayloadSize > 0 && !InflatesSome(array, 0, num2))
			{
				return Verdict.Fail(Loc.T("error.probe.fileNotInflatable", ("path", item.Path)), entries.Count, item, list);
			}
		}
		return new Verdict(Ok: true, "", entries.Count, list.FirstOrDefault(), list);
	}

	private static bool AllZero(byte[] buf, int offset, int count)
	{
		for (int i = offset; i < offset + count; i++)
		{
			if (buf[i] != 0)
			{
				return false;
			}
		}
		return true;
	}

	private static int ReadFully(Stream s, byte[] buf, int want)
	{
		int i;
		int num;
		for (i = 0; i < want; i += num)
		{
			num = s.Read(buf, i, want - i);
			if (num <= 0)
			{
				break;
			}
		}
		return i;
	}

	private static bool InflatesSome(byte[] buf, int offset, int count)
	{
		if (count <= 0)
		{
			return true;
		}
		try
		{
			using MemoryStream stream = new MemoryStream(buf, offset, count, writable: false);
			using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
			byte[] array = new byte[4096];
			return deflateStream.Read(array, 0, array.Length) > 0;
		}
		catch
		{
			return false;
		}
	}
}
