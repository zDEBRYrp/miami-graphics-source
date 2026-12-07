using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.HotSwap;

public static class ReduxPresence
{
	private sealed class Stored
	{
		public string ReduxId { get; set; } = "";

		public List<string> Markers { get; set; } = new List<string>();

		public List<string>? Replaced { get; set; }
	}

	public const int MaxMarkers = 24;

	public const int MinInformative = 3;

	private static readonly string[] OurPrefixes = new string[4] { "dlc_patch/", "x64/patch/data/effects/", "common/data/ui/frontend.xml", "common/data/timecycle/" };

	private static readonly object WipedGate = new object();

	private static string? _wipedKey;

	private static bool _wipedValue;

	private static bool IsMarkerPath(string? p)
	{
		if (p != null && p.Length > 0 && p.Contains('/') && !OurPrefixes.Any((string x) => p.StartsWith(x, StringComparison.OrdinalIgnoreCase)) && !p.Split('/').Any((string s) => s.StartsWith("miami_", StringComparison.OrdinalIgnoreCase)))
		{
			return !ReduxGameDataGuard.IsStale(p);
		}
		return false;
	}

	private static List<string> Spread(List<string> all, int max)
	{
		if (max <= 0)
		{
			return new List<string>();
		}
		if (all.Count <= max)
		{
			return all;
		}
		double step = (double)all.Count / (double)max;
		return (from i in Enumerable.Range(0, max)
			select all[(int)((double)i * step)]).ToList();
	}

	public static List<string> PickMarkers(DiffManifest? manifest)
	{
		if (manifest?.Actions == null)
		{
			return new List<string>();
		}
		return Spread((from a in manifest.Actions
			where a != null && a.Type == ActionType.Import
			select ReduxGameDataGuard.InUpdateRpf(a.TargetPath) into p
			where p != null && p.Length > 0 && !p.Contains(".rpf/", StringComparison.OrdinalIgnoreCase) && IsMarkerPath(p)
			select (p)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string p) => p, StringComparer.Ordinal).ToList(), 24);
	}

	public static string TopEntry(string path)
	{
		int num = path.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			return path.Substring(0, num + ".rpf".Length);
		}
		return path;
	}

	public static List<string> WrittenEntries(DiffManifest? manifest)
	{
		if (manifest?.Actions == null)
		{
			return new List<string>();
		}
		return (from a in manifest.Actions.Where((PatchAction a) =>
			{
				ActionType? actionType = a?.Type;
				if (actionType.HasValue)
				{
					ActionType valueOrDefault = actionType.GetValueOrDefault();
					if ((uint)valueOrDefault <= 1u)
					{
						return true;
					}
				}
				return false;
			})
			select ReduxGameDataGuard.InUpdateRpf(a.TargetPath) into p
			where p != null && p.Length > 0
			select TopEntry(p)).Where(IsMarkerPath).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string p) => p, StringComparer.Ordinal)
			.ToList();
	}

	public static ReduxMarkerSet PickWritten(IReadOnlyList<string> entries, Func<string, string?> liveSig, Func<string, string?> cleanSig)
	{
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		foreach (string entry in entries)
		{
			string text = liveSig(entry);
			if (text != null)
			{
				string text2 = cleanSig(entry);
				if (text2 == null)
				{
					list.Add(entry);
				}
				else if (!string.Equals(text, text2, StringComparison.Ordinal))
				{
					list2.Add(entry);
				}
			}
		}
		int max = Math.Min(list2.Count, Math.Max(12, 24 - list.Count));
		List<string> list3 = Spread(list2, max);
		return new ReduxMarkerSet(Spread(list, 24 - list3.Count), list3);
	}

	public static ReduxMarkerSet PickWritten(DiffManifest? manifest, string liveRpf, string cleanRpf)
	{
		List<string> list = WrittenEntries(manifest);
		if (list.Count == 0)
		{
			return new ReduxMarkerSet(Array.Empty<string>(), Array.Empty<string>());
		}
		RageArchiveWrapper7 live = RageArchiveWrapper7.OpenRead(liveRpf);
		try
		{
			RageArchiveWrapper7 clean = RageArchiveWrapper7.OpenRead(cleanRpf);
			try
			{
				return PickWritten(list, (string e) => EntrySig(live.Root, e), (string e) => EntrySig(clean.Root, e));
			}
			finally
			{
				if (clean != null)
				{
					((IDisposable)clean).Dispose();
				}
			}
		}
		finally
		{
			if (live != null)
			{
				((IDisposable)live).Dispose();
			}
		}
	}

	public static int LeftoverAllowed(int replaced)
	{
		if (replaced > 0)
		{
			return Math.Max(1, replaced / 4);
		}
		return 0;
	}

	public static ReduxPresenceResult Decide(ReduxMarkerSet markers, Func<string, string?> liveSig, Func<string, string?> cleanSig)
	{
		StringComparer cmp = StringComparer.OrdinalIgnoreCase;
		List<(string m, string live, string clean)> added = (from m in markers.Added.Distinct(cmp)
			select (m: m, live: liveSig(m), clean: cleanSig(m)) into x
			where x.clean == null
			select x).ToList();
		List<(string, string, string)> list = (from m in markers.Replaced.Distinct(cmp)
			where !added.Any(((string m, string live, string clean) x) => cmp.Equals(x.m, m))
			select (m: m, live: liveSig(m), clean: cleanSig(m))).ToList();
		int num = Enumerable.Count(added, ((string m, string live, string clean) x) => x.live != null);
		int num2 = Enumerable.Count(list, ((string m, string live, string clean) x) => x.live != null && !string.Equals(x.live, x.clean, StringComparison.Ordinal));
		int num3 = added.Count + list.Count;
		return new ReduxPresenceResult((num3 < 3) ? ReduxPresenceVerdict.Unknown : ((num <= 0) ? ((num2 <= LeftoverAllowed(list.Count)) ? ReduxPresenceVerdict.Missing : ReduxPresenceVerdict.Present) : ReduxPresenceVerdict.Present), num3, num + num2);
	}

	public static ReduxPresenceResult Decide(IReadOnlyList<string> markers, Func<string, bool> liveHas, Func<string, bool> cleanHas)
	{
		return Decide(ReduxMarkerSet.OfAdded(markers), (string m) => (!liveHas(m)) ? null : "+", (string m) => (!cleanHas(m)) ? null : "+");
	}

	public static bool ShouldRefuse(string? reduxId, bool wiped, ReduxPresenceVerdict verdict)
	{
		if (verdict != ReduxPresenceVerdict.Missing)
		{
			if (wiped)
			{
				return !MayStayStock(reduxId);
			}
			return false;
		}
		return true;
	}

	public static bool HasCatalogManifest(string? reduxId)
	{
		if (!MayStayStock(reduxId))
		{
			return !reduxId.StartsWith("svoy:", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool MayStayStock(string? reduxId)
	{
		if (!string.IsNullOrWhiteSpace(reduxId) && !reduxId.Equals("@clean", StringComparison.OrdinalIgnoreCase))
		{
			return reduxId.Equals("vanilla", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static ReduxPresenceResult Check(string liveRpf, string? cleanRpf, ReduxMarkerSet? markers)
	{
		if ((object)markers == null || markers.Count < 3 || cleanRpf == null || !File.Exists(cleanRpf) || !File.Exists(liveRpf))
		{
			return new ReduxPresenceResult(ReduxPresenceVerdict.Unknown, 0, 0);
		}
		try
		{
			RageArchiveWrapper7 live = RageArchiveWrapper7.OpenRead(liveRpf);
			try
			{
				RageArchiveWrapper7 clean = RageArchiveWrapper7.OpenRead(cleanRpf);
				try
				{
					return Decide(markers, (string m) => EntrySig(live.Root, m), (string m) => EntrySig(clean.Root, m));
				}
				finally
				{
					if (clean != null)
					{
						((IDisposable)clean).Dispose();
					}
				}
			}
			finally
			{
				if (live != null)
				{
					((IDisposable)live).Dispose();
				}
			}
		}
		catch (Exception)
		{
			return new ReduxPresenceResult(ReduxPresenceVerdict.Unknown, 0, 0);
		}
	}

	public static ReduxPresenceResult Check(string liveRpf, string? cleanRpf, IReadOnlyList<string>? markers)
	{
		return Check(liveRpf, cleanRpf, (markers == null) ? null : ReduxMarkerSet.OfAdded(markers));
	}

	public static bool IsWiped(string liveRpf, string cleanRpf, ReduxMarkerSet? markers)
	{
		FileInfo fileInfo = new FileInfo(liveRpf);
		FileInfo fileInfo2 = new FileInfo(cleanRpf);
		if (!fileInfo.Exists || !fileInfo2.Exists)
		{
			return false;
		}
		if (fileInfo.Length == fileInfo2.Length)
		{
			string text = HotSwapFileOps.ContentSig(liveRpf);
			if (text.Length > 0 && string.Equals(text, HotSwapFileOps.ContentSig(cleanRpf), StringComparison.Ordinal))
			{
				return true;
			}
		}
		if ((object)markers == null || markers.Count < 3)
		{
			return false;
		}
		string text2 = string.Join("|", fileInfo.FullName, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, fileInfo2.FullName, fileInfo2.Length, fileInfo2.LastWriteTimeUtc.Ticks, string.Join(",", markers.Added), string.Join(",", markers.Replaced));
		lock (WipedGate)
		{
			if (string.Equals(_wipedKey, text2, StringComparison.Ordinal))
			{
				return _wipedValue;
			}
		}
		bool flag = Check(liveRpf, cleanRpf, markers).Verdict == ReduxPresenceVerdict.Missing;
		lock (WipedGate)
		{
			_wipedKey = text2;
			_wipedValue = flag;
			return flag;
		}
	}

	public static string? EntrySig(IArchiveDirectory root, string path)
	{
		string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => string.Equals(d.Name, parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		string last = parts[^1];
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => string.Equals(f.Name, last, StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			if (!(archiveFile is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper))
			{
				if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
				{
					return $"bin:{archiveBinaryFile.CompressedSize}:{archiveBinaryFile.UncompressedSize}";
				}
				return $"file:{archiveFile.Size}";
			}
			return $"res:{rageArchiveResourceFileWrapper.Size}:{rageArchiveResourceFileWrapper.SystemFlags:X8}:{rageArchiveResourceFileWrapper.GraphicsFlags:X8}";
		}
		if (!archiveDirectory.GetDirectories().Any((IArchiveDirectory d) => string.Equals(d.Name, last, StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		return "dir";
	}

	public static void Save(string path, string reduxId, IReadOnlyList<string> markers)
	{
		Save(path, reduxId, ReduxMarkerSet.OfAdded(markers));
	}

	public static void Save(string path, string reduxId, ReduxMarkerSet markers)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(path, JsonSerializer.Serialize(new Stored
			{
				ReduxId = reduxId,
				Markers = markers.Added.ToList(),
				Replaced = ((markers.Replaced.Count > 0) ? markers.Replaced.ToList() : null)
			}));
		}
		catch
		{
		}
	}

	public static ReduxMarkerSet? Load(string path, string? reduxId)
	{
		if (string.IsNullOrWhiteSpace(reduxId))
		{
			return null;
		}
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			Stored stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(path));
			return (stored != null && string.Equals(stored.ReduxId, reduxId, StringComparison.OrdinalIgnoreCase)) ? new ReduxMarkerSet(stored.Markers ?? new List<string>(), stored.Replaced ?? new List<string>()) : null;
		}
		catch
		{
			return null;
		}
	}
}
