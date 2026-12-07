using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Injector;

public static class TornRepairCheck
{
	public enum Verdict
	{
		Unknown,
		NotStock,
		Clean,
		Torn,
		Broken
	}

	public sealed record Result(Verdict Verdict, string Note, RpfFullScan.Report? Scan, TimeSpan Elapsed)
	{
		public IReadOnlyList<RpfFullScan.BrokenEntry> TornEntries => Scan?.Broken.Where((RpfFullScan.BrokenEntry b) => !b.Vanilla && b.SameRecordAsClean).ToList() ?? new List<RpfFullScan.BrokenEntry>();
	}

	private readonly record struct Rec(char Kind, uint Offset, uint Size, uint Extra, uint Gfx, bool Encrypted);

	public static string? TopLevelDifference(string liveRpf, string cleanRpf)
	{
		Dictionary<string, Rec> dictionary = ReadTop(liveRpf, new string[1] { Path.GetFileName(liveRpf) });
		Dictionary<string, Rec> dictionary2 = ReadTop(cleanRpf, new string[2]
		{
			Path.GetFileName(cleanRpf),
			Path.GetFileName(liveRpf)
		});
		foreach (var (text2, rec2) in dictionary)
		{
			if (!dictionary2.TryGetValue(text2, out var value))
			{
				return "+ " + text2 + " (нет в чистой копии)";
			}
			if (value != rec2)
			{
				return $"* {text2} (другая запись: {Describe(rec2)}, в чистой {Describe(value)})";
			}
		}
		foreach (string key in dictionary2.Keys)
		{
			if (!dictionary.ContainsKey(key))
			{
				return "- " + key + " (есть только в чистой копии)";
			}
		}
		return null;
	}

	public static Result Check(string liveRpf, string cleanRpf, TimeSpan scanBudget, Func<string, string?>? sha256 = null, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch clock = Stopwatch.StartNew();
		if (!File.Exists(liveRpf))
		{
			return Done(Verdict.Unknown, "update.rpf в игре нет");
		}
		if (!File.Exists(cleanRpf))
		{
			return Done(Verdict.Unknown, "чистой копии нет (" + cleanRpf + ")");
		}
		string text;
		try
		{
			text = TopLevelDifference(liveRpf, cleanRpf);
		}
		catch (Exception ex)
		{
			return Done(Verdict.Unknown, "оглавление не прочитано: " + ex.Message);
		}
		if (text != null)
		{
			return Done(Verdict.NotStock, "оглавление не как в чистой копии: " + text);
		}
		if (sha256 != null)
		{
			try
			{
				if (new FileInfo(liveRpf).Length == new FileInfo(cleanRpf).Length)
				{
					string text2 = sha256(cleanRpf);
					if (text2 != null && text2.Length > 0)
					{
						string text3 = sha256(liveRpf);
						if (text3 != null && text3.Length > 0 && string.Equals(text2, text3, StringComparison.OrdinalIgnoreCase))
						{
							return Done(Verdict.Clean, "побайтно равен чистой копии");
						}
					}
				}
			}
			catch
			{
			}
		}
		RpfFullScan.Report report = RpfFullScan.Scan(liveRpf, scanBudget, cleanRpf, ct);
		if (report.OpenError != null)
		{
			return Done(Verdict.Unknown, "проход не открыл архив: " + report.OpenError, report);
		}
		if (report.CleanArchive == null)
		{
			return Done(Verdict.Unknown, "проход без сверки с чистой копией: " + (report.CleanNote ?? "нет"), report);
		}
		int num = Enumerable.Count(report.Broken, (RpfFullScan.BrokenEntry b) => !b.Vanilla && b.SameRecordAsClean);
		if (num > 0)
		{
			return Done(Verdict.Torn, $"оглавление как в чистой копии, а записей игры на своём месте с чужими байтами {num}" + (report.TimedOut ? " (проход до конца не дошёл)" : ""), report);
		}
		if (report.TimedOut)
		{
			return Done(Verdict.Unknown, "проход до конца не дошёл, обрывка в проверенном нет", report);
		}
		if (report.BrokenTotal > 0)
		{
			return Done(Verdict.Broken, $"битых записей {report.BrokenTotal}, но не как обрывок ремонта (не на месте записи игры)", report);
		}
		return Done(Verdict.Clean, "оглавление как в чистой копии, всё читается", report);
		Result Done(Verdict v, string note, RpfFullScan.Report? scan = null)
		{
			return new Result(v, note, scan, clock.Elapsed);
		}
	}

	public static IReadOnlyList<string> Describe(Result r, int maxEntries = 8)
	{
		List<string> list = new List<string> { $"{r.Verdict}: {r.Note} ({r.Elapsed.TotalSeconds:0.0} с)" };
		if ((object)r.Scan == null)
		{
			return list;
		}
		list.Add("проход: " + RpfFullScan.Summary(r.Scan));
		IReadOnlyList<RpfFullScan.BrokenEntry> tornEntries = r.TornEntries;
		if (tornEntries.Count == 0)
		{
			return list;
		}
		List<long> list2 = (from b in tornEntries
			where b.FileOffset >= 0
			select b.FileOffset).ToList();
		if (list2.Count > 0)
		{
			list.Add($"обрывок лежит от {list2.Min() / 1048576:N0} МБ до {list2.Max() / 1048576:N0} МБ файла");
		}
		foreach (RpfFullScan.BrokenEntry item in tornEntries.Take(maxEntries))
		{
			list.Add($"  {item.Path} [{item.Size:N0} б{((item.FileOffset >= 0) ? $", смещение {item.FileOffset:N0}" : "")}] {item.Error}");
		}
		if (tornEntries.Count > maxEntries)
		{
			list.Add($"  … и ещё {tornEntries.Count - maxEntries}");
		}
		return list;
	}

	private static string Describe(Rec r)
	{
		return $"{((r.Kind == 'r') ? "рес" : "файл")} @{(long)r.Offset * 512L} {r.Size}/{r.Extra}{((r.Kind == 'r') ? $"/{r.Gfx:X8}" : "")}{(r.Encrypted ? " шифр" : "")}";
	}

	private static Dictionary<string, Rec> ReadTop(string path, string[] names)
	{
		List<IDisposable> list = new List<IDisposable>();
		try
		{
			using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			RageArchiveWrapper7 rageArchiveWrapper = RpfFullScan.OpenRoot(fs, names, list);
			Dictionary<string, Rec> dictionary = new Dictionary<string, Rec>(StringComparer.Ordinal);
			Collect(rageArchiveWrapper.archive_.Root, "", dictionary);
			return dictionary;
		}
		finally
		{
			foreach (IDisposable item in list)
			{
				try
				{
					item.Dispose();
				}
				catch
				{
				}
			}
		}
	}

	private static void Collect(RageArchiveDirectory7 dir, string prefix, Dictionary<string, Rec> map)
	{
		foreach (IRageArchiveEntry7 file in dir.Files)
		{
			string key = (prefix + file.Name).ToLowerInvariant();
			if (!(file is RageArchiveResourceFile7 rageArchiveResourceFile))
			{
				if (file is RageArchiveBinaryFile7 rageArchiveBinaryFile)
				{
					map[key] = new Rec('b', rageArchiveBinaryFile.FileOffset, rageArchiveBinaryFile.FileSize, rageArchiveBinaryFile.FileUncompressedSize, 0u, rageArchiveBinaryFile.IsEncrypted);
				}
			}
			else
			{
				map[key] = new Rec('r', rageArchiveResourceFile.FileOffset, rageArchiveResourceFile.FileSize, rageArchiveResourceFile.SystemFlags, rageArchiveResourceFile.GraphicsFlags, Encrypted: false);
			}
		}
		foreach (RageArchiveDirectory7 directory in dir.Directories)
		{
			Collect(directory, prefix + directory.Name + "/", map);
		}
	}
}
