using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using MiamiGraphics.Core.Parser;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.Resources.GTA5;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class RpfEntryDigest
{
	public sealed record Entry(string Path, string Kind, bool Packed, uint F8, uint F12, string Sha, string Form);

	public sealed class Comparison
	{
		public List<string> Diffs { get; } = new List<string>();

		public int Entries { get; set; }

		public int FormNotes { get; set; }

		public string? Detail { get; set; }

		public bool Equal => Diffs.Count == 0;
	}

	public static List<Entry> Of(string rpfPath)
	{
		List<Entry> list = new List<Entry>();
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(rpfPath);
		Walk(rageArchiveWrapper.Root, "", list);
		list.Sort((Entry a, Entry b) => string.CompareOrdinal(a.Path, b.Path));
		return list;
	}

	private static void Walk(IArchiveDirectory d, string prefix, List<Entry> list)
	{
		IArchiveFile[] files = d.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string path = prefix + (archiveFile.Name ?? "").ToLowerInvariant();
			if (archiveFile is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper)
			{
				var (b, text) = Payload(rageArchiveResourceFileWrapper.ExportRawBytes(out var systemFlags, out var graphicsFlags), systemFlags, graphicsFlags);
				list.Add(new Entry(path, "resource", text.Contains("deflate"), systemFlags, graphicsFlags, Sha(b), text));
			}
			else if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				byte[] realFileBytes = ContentXmlAnalyzer.GetRealFileBytes(archiveBinaryFile);
				list.Add(new Entry(path, "binary", archiveBinaryFile.IsCompressed, (uint)archiveBinaryFile.UncompressedSize, archiveBinaryFile.IsEncrypted ? 1u : 0u, Sha(realFileBytes ?? Array.Empty<byte>()), "binary"));
			}
		}
		IArchiveDirectory[] directories = d.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string text2 = prefix + (archiveDirectory.Name ?? "").ToLowerInvariant();
			list.Add(new Entry(text2, "dir", Packed: false, 0u, 0u, "", "dir"));
			Walk(archiveDirectory, text2 + "/", list);
		}
	}

	internal static (byte[] Payload, string Form) Payload(byte[] raw, uint sys, uint gfx)
	{
		long expected = ResourceFile_GTA5_pc.PayloadSizeFromFlags(sys, gfx);
		if (raw.Length > 16 && BitConverter.ToUInt32(raw, 0) == 927159122)
		{
			byte[] array = TryInflate(raw, 16, expected);
			if (array != null)
			{
				return (Payload: array, Form: "rsc7+deflate");
			}
			return (Payload: raw.AsSpan(16).ToArray(), Form: "rsc7+raw");
		}
		byte[] array2 = TryInflate(raw, 0, expected);
		if (array2 == null)
		{
			return (Payload: raw, Form: "raw");
		}
		return (Payload: array2, Form: "deflate");
	}

	private static byte[]? TryInflate(byte[] src, int offset, long expected)
	{
		try
		{
			using DeflateStream deflateStream = new DeflateStream(new MemoryStream(src, offset, src.Length - offset), CompressionMode.Decompress);
			using MemoryStream memoryStream = new MemoryStream();
			deflateStream.CopyTo(memoryStream);
			if (memoryStream.Length == 0L || (expected > 0 && memoryStream.Length != expected))
			{
				return null;
			}
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	public static Comparison Compare(IReadOnlyList<Entry> mg, IReadOnlyList<Entry> core)
	{
		Comparison comparison = new Comparison
		{
			Entries = mg.Count
		};
		Dictionary<string, Entry> dictionary = (from e in mg
			group e by e.Path).ToDictionary((IGrouping<string, Entry> g) => g.Key, (IGrouping<string, Entry> g) => g.First(), StringComparer.Ordinal);
		Dictionary<string, Entry> dictionary2 = (from e in core
			group e by e.Path).ToDictionary((IGrouping<string, Entry> g) => g.Key, (IGrouping<string, Entry> g) => g.First(), StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (string item in dictionary.Keys.Except(dictionary2.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			comparison.Diffs.Add("only_mg:" + item);
			list.Add("только у MG " + item);
		}
		foreach (string item2 in dictionary2.Keys.Except(dictionary.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			comparison.Diffs.Add("only_core:" + item2);
			list.Add("только у ядра " + item2);
		}
		foreach (string item3 in dictionary.Keys.Intersect(dictionary2.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			Entry entry = dictionary[item3];
			Entry entry2 = dictionary2[item3];
			List<string> list2 = new List<string>();
			if (entry.Kind != entry2.Kind)
			{
				list2.Add("вид " + entry.Kind + "/" + entry2.Kind);
			}
			if (entry.Packed != entry2.Packed)
			{
				list2.Add($"сжата {entry.Packed}/{entry2.Packed}");
			}
			if (entry.F8 != entry2.F8)
			{
				list2.Add($"f8 {entry.F8:X8}/{entry2.F8:X8}");
			}
			if (entry.F12 != entry2.F12)
			{
				list2.Add($"f12 {entry.F12:X8}/{entry2.F12:X8}");
			}
			if (entry.Sha != entry2.Sha)
			{
				list2.Add("sha " + Short(entry.Sha) + "/" + Short(entry2.Sha));
			}
			if (list2.Count > 0)
			{
				comparison.Diffs.Add(((entry.Sha != entry2.Sha) ? "sha:" : "flags:") + item3);
				list.Add(item3 + ": " + string.Join(", ", list2) + " (MG/ядро)");
			}
			else if (entry.Form != entry2.Form)
			{
				comparison.FormNotes++;
			}
		}
		if (list.Count > 0)
		{
			comparison.Detail = string.Join("; ", list.Take(4)) + ((list.Count > 4) ? $"; ещё {list.Count - 4}" : "");
		}
		return comparison;
	}

	private static string Short(string sha)
	{
		if (sha.Length <= 12)
		{
			return sha;
		}
		return sha.Substring(0, 12);
	}
}
