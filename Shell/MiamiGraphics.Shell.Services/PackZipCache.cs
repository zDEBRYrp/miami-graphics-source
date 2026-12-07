using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Bridge;

namespace MiamiGraphics.Shell.Services;

public sealed class PackZipCache
{
	private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);

	private static readonly ConcurrentDictionary<string, (long Size, long MtimeTicks)> _verified = new ConcurrentDictionary<string, (long, long)>(StringComparer.OrdinalIgnoreCase);

	private static string CacheDir => ModCacheSettings.Dir("packzips");

	public static string? CachedPathOrNull(string expectedSha256)
	{
		if (string.IsNullOrWhiteSpace(expectedSha256))
		{
			return null;
		}
		string text = Path.Combine(CacheDir, expectedSha256.ToLowerInvariant() + ".zip");
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	private static (long Size, long MtimeTicks)? StampOf(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			return fileInfo.Exists ? new (long, long)?((fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks)) : (((long, long)?)null);
		}
		catch
		{
			return null;
		}
	}

	public async Task<string> EnsurePackZipAsync(string url, string expectedSha256, long? expectedSize, IProgress<(long received, long total)>? bytesProgress, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(url))
		{
			throw new ArgumentException("pack.zip url is empty", "url");
		}
		if (string.IsNullOrWhiteSpace(expectedSha256))
		{
			throw new ArgumentException("expectedSha256 is empty - refusing to cache without an integrity key", "expectedSha256");
		}
		string sha = expectedSha256.ToLowerInvariant();
		string dst = Path.Combine(CacheDir, sha + ".zip");
		await _ioLock.WaitAsync(ct);
		try
		{
			(long Size, long MtimeTicks)? stamp;
			int num;
			if (ModCacheSettings.ReuseEnabled && File.Exists(dst) && (!expectedSize.HasValue || new FileInfo(dst).Length == expectedSize.Value))
			{
				stamp = StampOf(dst);
				if (stamp.HasValue)
				{
					(long, long) valueOrDefault = stamp.GetValueOrDefault();
					if (_verified.TryGetValue(dst, out (long, long) value))
					{
						(long, long) tuple = value;
						(long, long) tuple2 = valueOrDefault;
						num = ((tuple.Item1 == tuple2.Item1 && tuple.Item2 == tuple2.Item2) ? 1 : 0);
						goto IL_024b;
					}
				}
				num = 0;
				goto IL_024b;
			}
			goto IL_03d4;
			IL_03d4:
			QuotaReservation quotaReservation = await Task.Run(() => DataQuota.TryReserve(expectedSize.GetValueOrDefault(), Loc.T("misc.gunpackDownload")), ct);
			if (!quotaReservation.Ok)
			{
				throw new InvalidOperationException(quotaReservation.Message);
			}
			string part = dst + ".part";
			try
			{
				if (File.Exists(part))
				{
					File.Delete(part);
				}
			}
			catch
			{
			}
			long lastEmit = 0L;
			await AppBridge.DownloadViaMirrorAsync(url, part, (long done, long total) =>
			{
				if (done - lastEmit >= 524288 || done == total)
				{
					lastEmit = done;
					bytesProgress?.Report((done, (total > 0) ? total : done));
				}
			}, ct);
			string text = await Task.Run(() => ComputeFileSha256(part), ct);
			if (!string.Equals(text, sha, StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					File.Delete(part);
				}
				catch
				{
				}
				throw new InvalidOperationException(Loc.T("error.packZipShaMismatch", ("want", sha.Substring(0, 16)), ("got", text.Substring(0, 16)), ("url", url)));
			}
			if (File.Exists(dst))
			{
				try
				{
					File.Delete(dst);
				}
				catch
				{
				}
			}
			File.Move(part, dst);
			return dst;
			IL_024b:
			bool verified = (byte)num != 0;
			string a = ((!verified) ? (await Task.Run(() => ComputeFileSha256(dst), ct)) : sha);
			if (string.Equals(a, sha, StringComparison.OrdinalIgnoreCase))
			{
				if (!verified && stamp.HasValue)
				{
					(long, long) valueOrDefault2 = stamp.GetValueOrDefault();
					_verified[dst] = valueOrDefault2;
				}
				DataQuota.Touch(dst);
				return dst;
			}
			goto IL_03d4;
		}
		finally
		{
			_ioLock.Release();
		}
	}

	public static Dictionary<string, byte[]> ExtractFiles(string packZipPath, IEnumerable<string> wantedFileNames)
	{
		HashSet<string> hashSet = new HashSet<string>(wantedFileNames, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0)
		{
			return dictionary;
		}
		if (!File.Exists(packZipPath))
		{
			return dictionary;
		}
		using FileStream stream = File.OpenRead(packZipPath);
		using ZipArchive zipArchive = new ZipArchive(stream, ZipArchiveMode.Read);
		foreach (ZipArchiveEntry entry in zipArchive.Entries)
		{
			if (string.IsNullOrEmpty(entry.Name) || !hashSet.Contains(entry.Name) || !SafePath.IsSafeRelative(entry.Name))
			{
				continue;
			}
			using Stream stream2 = entry.Open();
			using MemoryStream memoryStream = new MemoryStream();
			stream2.CopyTo(memoryStream);
			dictionary[entry.Name] = memoryStream.ToArray();
		}
		return dictionary;
	}

	private static string ComputeFileSha256(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: false);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}
}
