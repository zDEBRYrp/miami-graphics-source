using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Shell.Bridge;

namespace MiamiGraphics.Shell.Services;

public static class VerifiedDownload
{
	public const string MarkerFileName = ".mg_verified_sha256";

	private const int HashChunk = 4194304;

	public static string Normalize(string? sha)
	{
		return (sha ?? string.Empty).Trim().ToLowerInvariant();
	}

	public static bool Matches(string? expected, string? actual)
	{
		string text = Normalize(expected);
		string text2 = Normalize(actual);
		if (text.Length > 0)
		{
			return text == text2;
		}
		return false;
	}

	public static string ComputeSha256(string path, Action<long, long>? progress = null)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: false);
		if (progress == null)
		{
			return Convert.ToHexString(sHA.ComputeHash(fileStream)).ToLowerInvariant();
		}
		long length = fileStream.Length;
		byte[] array = new byte[4194304];
		long num = 0L;
		long num2 = 0L;
		progress(0L, length);
		int num3;
		while ((num3 = fileStream.Read(array, 0, 4194304)) > 0)
		{
			sHA.TransformBlock(array, 0, num3, null, 0);
			num += num3;
			if (num - num2 >= 16777216 || num >= length)
			{
				num2 = num;
				progress(num, length);
			}
		}
		sHA.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
		return Convert.ToHexString(sHA.Hash).ToLowerInvariant();
	}

	public static bool IsSha256Hex(string? sha)
	{
		string text = Normalize(sha);
		if (text.Length != 64)
		{
			return false;
		}
		string text2 = text;
		foreach (char c in text2)
		{
			if ((c < '0' || c > '9') && (c < 'a' || c > 'f'))
			{
				return false;
			}
		}
		return true;
	}

	public static void RequireReference(string? expectedSha, string label)
	{
		if (IsSha256Hex(expectedSha))
		{
			return;
		}
		string message = Loc.T("error.referenceShaMissing", ("file", label));
		DownloadLog.Write("integrity", "отказ: у «" + label + "» нет эталонной SHA-256 в каталоге");
		throw new IntegrityException(message);
	}

	public static async Task FetchAsync(string url, string destPath, string? expectedSha, string label, Action<long, long>? bytesProgress = null, Action<long, long>? hashProgress = null, bool referenceRequired = true, CancellationToken ct = default(CancellationToken))
	{
		if (referenceRequired)
		{
			RequireReference(expectedSha, label);
		}
		string directoryName = Path.GetDirectoryName(destPath);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string partPath = destPath + ".part";
		TryDelete(partPath);
		try
		{
			await AppBridge.DownloadViaMirrorAsync(url, partPath, bytesProgress, ct);
		}
		catch
		{
			TryDelete(partPath);
			throw;
		}
		string expected = Normalize(expectedSha);
		if (expected.Length > 0)
		{
			string text;
			try
			{
				text = await Task.Run(() => ComputeSha256(partPath, hashProgress), ct);
			}
			catch
			{
				TryDelete(partPath);
				throw;
			}
			if (!Matches(expected, text))
			{
				TryDelete(partPath);
				DownloadLog.Write("integrity", $"ОТКАЗ по хешу: «{label}» - ждали {expected.Substring(0, 16)}…, получили {text.Substring(0, 16)}… (источник {url})");
				throw new IntegrityException(Loc.T("error.integrityCheckFailed", ("file", label)));
			}
		}
		else
		{
			DownloadLog.Write("integrity", "внимание: «" + label + "» принят БЕЗ сверки - в каталоге нет эталонной SHA-256");
		}
		TryDelete(destPath);
		File.Move(partPath, destPath);
	}

	public static bool MatchesPinned(string path, IReadOnlyList<(string Sha256, long Size)> accepted)
	{
		try
		{
			long size = new FileInfo(path).Length;
			if (!accepted.Any(((string Sha256, long Size) a) => a.Size == size))
			{
				return false;
			}
			string actual = ComputeSha256(path);
			return accepted.Any(((string Sha256, long Size) a) => a.Size == size && Matches(a.Sha256, actual));
		}
		catch
		{
			return false;
		}
	}

	public static async Task FetchCheckedAsync(string url, string destPath, Func<string, bool> accept, string label, Action<long, long>? bytesProgress = null, CancellationToken ct = default(CancellationToken))
	{
		string directoryName = Path.GetDirectoryName(destPath);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string partPath = destPath + ".part";
		TryDelete(partPath);
		try
		{
			await AppBridge.DownloadViaMirrorAsync(url, partPath, bytesProgress, ct);
			await Task.Run(() =>
			{
				RequireAccepted(partPath, accept, label, url);
			}, ct);
		}
		catch
		{
			TryDelete(partPath);
			throw;
		}
		TryDelete(destPath);
		File.Move(partPath, destPath);
	}

	public static Task FetchPinnedAsync(string url, string destPath, IReadOnlyList<(string Sha256, long Size)> accepted, string label, Action<long, long>? bytesProgress = null, CancellationToken ct = default(CancellationToken))
	{
		return FetchCheckedAsync(url, destPath, (string p) => MatchesPinned(p, accepted), label, bytesProgress, ct);
	}

	public static void RequireAccepted(string path, Func<string, bool> accept, string label, string? source = null)
	{
		bool flag;
		try
		{
			flag = accept(path);
		}
		catch
		{
			flag = false;
		}
		if (flag)
		{
			return;
		}
		DownloadLog.Write("integrity", $"ОТКАЗ: «{label}» не совпал с закреплённым эталоном или подписью издателя (источник {source ?? Path.GetFileName(path)})");
		throw new IntegrityException(Loc.T("error.integrityCheckFailed", ("file", label)));
	}

	public static async Task<bool> EnsureFileAsync(string url, string destPath, string? expectedSha, string label, Action<long, long>? bytesProgress = null, Action<long, long>? hashProgress = null, bool referenceRequired = true, CancellationToken ct = default(CancellationToken))
	{
		if (referenceRequired)
		{
			RequireReference(expectedSha, label);
		}
		if (File.Exists(destPath) && CachedFileOk(destPath, expectedSha, label))
		{
			return true;
		}
		await FetchAsync(url, destPath, expectedSha, label, bytesProgress, hashProgress, referenceRequired, ct);
		return false;
	}

	public static bool CachedFileOk(string path, string? expectedSha, string label)
	{
		if (Normalize(expectedSha).Length == 0)
		{
			return false;
		}
		try
		{
			if (!File.Exists(path))
			{
				return false;
			}
			string actual = ComputeSha256(path);
			if (Matches(expectedSha, actual))
			{
				return true;
			}
			DownloadLog.Write("integrity", "кеш «" + label + "» не сошёлся по хешу - удалён, качаю заново");
			TryDelete(path);
			return false;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static bool CachedFileOkByStamp(string path, string? expectedSha, string label)
	{
		if (Normalize(expectedSha).Length == 0)
		{
			return false;
		}
		try
		{
			if (!File.Exists(path))
			{
				return false;
			}
			string actual = FileShaCache.ComputeSha256Cached(path);
			if (Matches(expectedSha, actual))
			{
				return true;
			}
			DownloadLog.Write("integrity", "кеш «" + label + "» не сошёлся по хешу - удалён, качаю заново");
			TryDelete(path);
			return false;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static void WriteDirMarker(string dir, string? verifiedSha)
	{
		try
		{
			string text = Normalize(verifiedSha);
			if (text.Length != 0 && Directory.Exists(dir))
			{
				File.WriteAllText(Path.Combine(dir, ".mg_verified_sha256"), text);
			}
		}
		catch (Exception)
		{
		}
	}

	public static void WriteSidecarMarker(string dir, string? verifiedSha)
	{
		try
		{
			string text = Normalize(verifiedSha);
			if (text.Length != 0)
			{
				File.WriteAllText(dir + ".sha256", text);
			}
		}
		catch (Exception)
		{
		}
	}

	public static bool SidecarMarkerMatches(string dir, string? expectedSha)
	{
		try
		{
			string text = Normalize(expectedSha);
			if (text.Length == 0 || !Directory.Exists(dir))
			{
				return false;
			}
			string path = dir + ".sha256";
			if (!File.Exists(path))
			{
				return false;
			}
			return Matches(text, File.ReadAllText(path));
		}
		catch
		{
			return false;
		}
	}

	public static bool DirMarkerMatches(string dir, string? expectedSha)
	{
		try
		{
			string text = Normalize(expectedSha);
			if (text.Length == 0 || !Directory.Exists(dir))
			{
				return false;
			}
			string path = Path.Combine(dir, ".mg_verified_sha256");
			if (!File.Exists(path))
			{
				return false;
			}
			return Matches(text, File.ReadAllText(path));
		}
		catch
		{
			return false;
		}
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
