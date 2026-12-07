using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class FileShaCache
{
	private sealed class Entry
	{
		public long Size { get; set; }

		public long MtimeTicks { get; set; }

		public string Sha { get; set; } = "";

		public long TouchedAt { get; set; }
	}

	private sealed class Deferral
	{
		public string Marker = "";

		public long TouchedTicks;

		public long Id;
	}

	private sealed class DeferScope(string key, long id) : IDisposable
	{
		private int _done;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _done, 1) != 0)
			{
				return;
			}
			lock (_gate)
			{
				if (_deferred.TryGetValue(key, out Deferral value) && value.Id == id)
				{
					_deferred.Remove(key);
				}
			}
		}
	}

	private const int MaxEntries = 64;

	private static readonly object _gate = new object();

	private static Dictionary<string, Entry>? _entries;

	private static readonly Dictionary<string, Deferral> _deferred = new Dictionary<string, Deferral>(StringComparer.Ordinal);

	private static long _deferSeq;

	private static string CachePath => Path.Combine(AppDataRoot.Dir(), "file_sha_cache.json");

	public static TimeSpan DeferIdleLimit { get; set; } = TimeSpan.FromMinutes(20.0);

	public static string ComputeSha256Cached(string path)
	{
		return ComputeSha256Cached(path, null);
	}

	public static string ComputeSha256Cached(string path, Action<long, long>? bytesProgress)
	{
		FileInfo fileInfo = new FileInfo(path);
		long length = fileInfo.Length;
		long ticks = fileInfo.LastWriteTimeUtc.Ticks;
		string key = Path.GetFullPath(path).ToLowerInvariant();
		string text = DeferredMarker(key);
		if (text != null)
		{
			bytesProgress?.Invoke(length, length);
			return text;
		}
		lock (_gate)
		{
			LoadIfNeeded();
			if (_entries.TryGetValue(key, out Entry value) && value.Size == length && value.MtimeTicks == ticks)
			{
				value.TouchedAt = DateTime.UtcNow.Ticks;
				bytesProgress?.Invoke(length, length);
				return value.Sha;
			}
		}
		Stopwatch.StartNew();
		string text2;
		using (SHA256 sHA = SHA256.Create())
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: false);
			if (bytesProgress == null)
			{
				text2 = Convert.ToHexString(sHA.ComputeHash(fileStream)).ToLowerInvariant();
			}
			else
			{
				byte[] array = new byte[4194304];
				long num = 0L;
				long num2 = 0L;
				bytesProgress(0L, length);
				int num3;
				while ((num3 = fileStream.Read(array, 0, 4194304)) > 0)
				{
					sHA.TransformBlock(array, 0, num3, null, 0);
					num += num3;
					if (num - num2 >= 16777216 || num >= length)
					{
						num2 = num;
						bytesProgress(num, length);
					}
				}
				sHA.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
				text2 = Convert.ToHexString(sHA.Hash).ToLowerInvariant();
			}
		}
		lock (_gate)
		{
			LoadIfNeeded();
			_entries[key] = new Entry
			{
				Size = length,
				MtimeTicks = ticks,
				Sha = text2,
				TouchedAt = DateTime.UtcNow.Ticks
			};
			TrimAndSave();
			return text2;
		}
	}

	public static string? TryGetCached(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists)
			{
				return null;
			}
			long length = fileInfo.Length;
			long ticks = fileInfo.LastWriteTimeUtc.Ticks;
			string key = Path.GetFullPath(path).ToLowerInvariant();
			lock (_gate)
			{
				LoadIfNeeded();
				Entry value;
				return (_entries.TryGetValue(key, out value) && value.Size == length && value.MtimeTicks == ticks) ? value.Sha : null;
			}
		}
		catch
		{
			return null;
		}
	}

	public static void Seed(string path, long size, long mtimeTicks, string sha)
	{
		string key = Path.GetFullPath(path).ToLowerInvariant();
		lock (_gate)
		{
			LoadIfNeeded();
			_entries[key] = new Entry
			{
				Size = size,
				MtimeTicks = mtimeTicks,
				Sha = sha,
				TouchedAt = DateTime.UtcNow.Ticks
			};
			TrimAndSave();
		}
	}

	public static IDisposable Defer(string path, string marker)
	{
		if (string.IsNullOrEmpty(marker))
		{
			throw new ArgumentException("marker", "marker");
		}
		string key = Path.GetFullPath(path).ToLowerInvariant();
		lock (_gate)
		{
			Deferral deferral = new Deferral
			{
				Marker = marker,
				TouchedTicks = DateTime.UtcNow.Ticks,
				Id = ++_deferSeq
			};
			_deferred[key] = deferral;
			return new DeferScope(key, deferral.Id);
		}
	}

	public static bool IsDeferred(string path)
	{
		return DeferredMarker(Path.GetFullPath(path).ToLowerInvariant(), touch: false) != null;
	}

	private static string? DeferredMarker(string key, bool touch = true)
	{
		lock (_gate)
		{
			if (!_deferred.TryGetValue(key, out Deferral value))
			{
				return null;
			}
			long ticks = DateTime.UtcNow.Ticks;
			if (ticks - value.TouchedTicks > DeferIdleLimit.Ticks)
			{
				_deferred.Remove(key);
				return null;
			}
			if (touch)
			{
				value.TouchedTicks = ticks;
			}
			return value.Marker;
		}
	}

	private static void LoadIfNeeded()
	{
		if (_entries != null)
		{
			return;
		}
		try
		{
			if (File.Exists(CachePath))
			{
				_entries = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(CachePath));
			}
		}
		catch (Exception)
		{
		}
		if (_entries == null)
		{
			_entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
		}
	}

	private static void TrimAndSave()
	{
		try
		{
			if (_entries.Count > 64)
			{
				foreach (string item in (from kv in _entries.OrderBy((KeyValuePair<string, Entry> kv) => kv.Value.TouchedAt).Take(_entries.Count - 64)
					select kv.Key).ToList())
				{
					_entries.Remove(item);
				}
			}
			Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
			File.WriteAllText(CachePath, JsonSerializer.Serialize(_entries, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		catch (Exception)
		{
		}
	}
}
