using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MiamiGraphics.Core.HotSwap;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundSfxRockstarMode
{
	public sealed record PatchedBank(string? ArchiveRel, string? ArchiveDisk, string Inner, string Sha256, IReadOnlyList<string>? Guns = null)
	{
		public string? Rel(string? gtaRoot)
		{
			string text = RelOf(ArchiveRel, ArchiveDisk, gtaRoot);
			if (text == null)
			{
				return null;
			}
			return HotSwapPaths.NormalizeRel(text);
		}
	}

	public enum Hold
	{
		Held,
		NothingOurs,
		NoCopy,
		CopyNotClean,
		NotAsWeLeftIt
	}

	public sealed record DlcHold(string Rel, Hold Verdict, string? CleanSource, string Why, IReadOnlyList<PatchedBank> Banks);

	public static List<string> ArchivesOutside(IEnumerable<(string? ArchiveRel, string? ArchiveDisk)> banks, string? gtaRoot, IEnumerable<string> protectedRel)
	{
		return HotSwapPaths.NotProtected(banks.Select(((string ArchiveRel, string ArchiveDisk) b) => RelOf(b.ArchiveRel, b.ArchiveDisk, gtaRoot)), protectedRel).OrderBy((string r) => r, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private static string? RelOf(string? archiveRel, string? archiveDisk, string? gtaRoot)
	{
		if (!string.IsNullOrWhiteSpace(archiveRel))
		{
			return archiveRel;
		}
		if (string.IsNullOrWhiteSpace(archiveDisk))
		{
			return null;
		}
		if (!string.IsNullOrWhiteSpace(gtaRoot))
		{
			try
			{
				string relativePath = Path.GetRelativePath(Path.GetFullPath(gtaRoot), Path.GetFullPath(archiveDisk));
				if (!Path.IsPathRooted(relativePath) && !relativePath.StartsWith("..", StringComparison.Ordinal))
				{
					return relativePath;
				}
			}
			catch (Exception ex) when ((ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) ? true : false)
			{
			}
		}
		return archiveDisk;
	}

	public static List<DlcHold> HoldDlcArchives(IEnumerable<PatchedBank> banks, string gtaRoot, IEnumerable<string> protectedRel, Func<string, string?> copyOf, Func<string, bool?> liveAsWeLeftIt, Func<string, string, byte[]?> readEntry)
	{
		HashSet<string> guarded = protectedRel.Select(HotSwapPaths.NormalizeRel).ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<DlcHold> list = new List<DlcHold>();
		foreach (IGrouping<string, PatchedBank> item in (from g in banks.Where((PatchedBank b) => !string.IsNullOrWhiteSpace(b.Inner)).GroupBy((PatchedBank b) => b.Rel(gtaRoot) ?? "", StringComparer.OrdinalIgnoreCase)
			where g.Key.Length > 0 && AwcHostBackups.Eligible(g.Key) && !guarded.Contains(g.Key)
			select g).OrderBy((IGrouping<string, PatchedBank> g) => g.Key, StringComparer.OrdinalIgnoreCase))
		{
			string key = item.Key;
			List<PatchedBank> list2 = item.ToList();
			string arg = HotSwapPaths.GamePath(gtaRoot, key);
			bool flag = false;
			bool flag2 = false;
			foreach (PatchedBank item2 in list2)
			{
				byte[] array = readEntry(arg, item2.Inner);
				if (array == null)
				{
					flag2 = true;
				}
				else if (ShaHex(array) == Norm(item2.Sha256))
				{
					flag = true;
					break;
				}
			}
			if (!flag && !flag2)
			{
				list.Add(new DlcHold(key, Hold.NothingOurs, null, "нашего банка в архиве нет (его переписал Rockstar Launcher)", list2));
				continue;
			}
			string text = copyOf(key);
			if (text == null)
			{
				list.Add(new DlcHold(key, Hold.NoCopy, null, "копии архива нет (звуки ставились прошлой версией или копия не снялась)", list2));
				continue;
			}
			string text2 = null;
			foreach (PatchedBank item3 in list2)
			{
				byte[] array2 = readEntry(text, item3.Inner);
				if (array2 == null || array2.Length <= 0)
				{
					text2 = "в копии нет " + item3.Inner;
					break;
				}
				if (ShaHex(array2) == Norm(item3.Sha256))
				{
					text2 = "в копии наш банк " + item3.Inner;
					break;
				}
			}
			if (text2 != null)
			{
				list.Add(new DlcHold(key, Hold.CopyNotClean, null, "копия не чистая: " + text2, list2));
			}
			else if (liveAsWeLeftIt(key) != true)
			{
				list.Add(new DlcHold(key, Hold.NotAsWeLeftIt, null, "архив с нашей последней записи переписан не нами (банк ставила прошлая версия) - к какому файлу копия, не сказать", list2));
			}
			else
			{
				list.Add(new DlcHold(key, Hold.Held, text, "наш банк в архиве, источник - копия " + text, list2));
			}
		}
		return list;
	}

	public static List<string> GunsIn(IEnumerable<PatchedBank> banks, string? gtaRoot, IEnumerable<string> rels, Func<PatchedBank, IReadOnlyList<string>>? gunsOfBank = null)
	{
		HashSet<string> hashSet = rels.Select(HotSwapPaths.NormalizeRel).ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (PatchedBank bank in banks)
		{
			string text = bank.Rel(gtaRoot);
			if (text == null || !hashSet.Contains(text))
			{
				continue;
			}
			IReadOnlyList<string> guns = bank.Guns;
			IReadOnlyList<string> readOnlyList = ((guns != null && guns.Count > 0) ? guns : (gunsOfBank?.Invoke(bank) ?? Array.Empty<string>()));
			if (readOnlyList.Count == 0)
			{
				readOnlyList = new string[1] { Path.GetFileNameWithoutExtension(bank.Inner.Replace('\\', '/').Split('/').Last()) };
			}
			foreach (string item in readOnlyList.Where((string x) => !string.IsNullOrWhiteSpace(x)))
			{
				if (!list.Contains(item, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(item);
				}
			}
		}
		return list;
	}

	private static string ShaHex(byte[] bytes)
	{
		return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
	}

	private static string Norm(string? sha)
	{
		return (sha ?? "").Trim().ToLowerInvariant();
	}
}
