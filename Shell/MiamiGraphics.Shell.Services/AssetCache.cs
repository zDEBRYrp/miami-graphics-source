using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Shell.Services;

public sealed class AssetCache
{
	private const long MaxCacheBytes = 2147483648L;

	private static readonly string DiagLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "cache.log");

	private const long DiagLogMax = 8388608L;

	private static readonly object _diagLock = new object();

	private static bool _diagRotated;

	private const string CacheDirName = "cache";

	private const string AssetsSubdir = "assets";

	private readonly ConcurrentDictionary<string, byte> _knownKeys = new ConcurrentDictionary<string, byte>();

	private readonly ConcurrentDictionary<string, byte> _known404 = new ConcurrentDictionary<string, byte>();

	private static string _root => ModCacheSettings.Dir("assets");

	private static void Diag(string s)
	{
		try
		{
			lock (_diagLock)
			{
				if (!_diagRotated)
				{
					_diagRotated = true;
					FileInfo fileInfo = new FileInfo(DiagLog);
					if (fileInfo.Exists && fileInfo.Length > 8388608)
					{
						File.Move(DiagLog, DiagLog + ".old", overwrite: true);
					}
				}
				File.AppendAllText(DiagLog, DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n");
			}
		}
		catch
		{
		}
	}

	public static void DiagPublic(string s)
	{
		Diag(s);
	}

	public AssetCache()
	{
		Directory.CreateDirectory(_root);
	}

	public void WarmInMemoryIndex()
	{
		if (!Directory.Exists(_root))
		{
			return;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		DateTime utcNow = DateTime.UtcNow;
		try
		{
			foreach (string item in Directory.EnumerateFiles(_root))
			{
				string fileName = Path.GetFileName(item);
				if (fileName.EndsWith(".meta", StringComparison.Ordinal))
				{
					continue;
				}
				if (fileName.EndsWith(".tmp", StringComparison.Ordinal))
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
					continue;
				}
				AssetMissMarkers.Kind kind = AssetMissMarkers.KindOf(fileName);
				if (kind == AssetMissMarkers.Kind.Marker && !AssetMissMarkers.IsExpired(SafeLastWriteUtc(item), utcNow))
				{
					_known404.TryAdd(AssetMissMarkers.KeyOf(fileName), 0);
					num3++;
				}
				else if (kind != AssetMissMarkers.Kind.NotMarker)
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
					num4++;
				}
				else if (!File.Exists(item + ".meta"))
				{
					num2++;
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
				}
				else
				{
					_knownKeys.TryAdd(fileName, 0);
					num++;
				}
			}
		}
		catch (Exception)
		{
		}
		Diag($"WarmInMemoryIndex DONE count={num} orphans={num2} missLive={num3} missDropped={num4}");
	}

	private static DateTime SafeLastWriteUtc(string path)
	{
		try
		{
			return File.GetLastWriteTimeUtc(path);
		}
		catch
		{
			return DateTime.UtcNow;
		}
	}

	public (byte[] Body, string ContentType)? TryGet(string url)
	{
		string text = KeyFromUrl(url);
		if (!_knownKeys.ContainsKey(text))
		{
			Diag($"TryGet MISS-NOKEY  key={text} index={_knownKeys.Count} url={url}");
			return null;
		}
		string text2 = Path.Combine(_root, text);
		try
		{
			if (!File.Exists(text2))
			{
				_knownKeys.TryRemove(text, out var _);
				Diag("TryGet MISS-NOFILE key=" + text + " url=" + url);
				return null;
			}
			byte[] item = File.ReadAllBytes(text2);
			string item2 = TryReadMeta(text2) ?? "application/octet-stream";
			try
			{
				File.SetLastAccessTimeUtc(text2, DateTime.UtcNow);
			}
			catch
			{
			}
			return (item, item2);
		}
		catch (Exception ex)
		{
			Diag($"TryGet ERR        key={text} {ex.Message} url={url}");
			return null;
		}
	}

	public bool Contains(string url)
	{
		string key = KeyFromUrl(url);
		if (_knownKeys.ContainsKey(key))
		{
			return true;
		}
		if (_known404.ContainsKey(key))
		{
			return true;
		}
		return false;
	}

	public bool IsHit(string url)
	{
		string key = KeyFromUrl(url);
		return _knownKeys.ContainsKey(key);
	}

	public void PutNotFoundMarker(string url)
	{
		string key = KeyFromUrl(url);
		string path = Path.Combine(_root, AssetMissMarkers.FileNameFor(key));
		try
		{
			File.WriteAllBytes(path, Array.Empty<byte>());
			_known404[key] = 0;
		}
		catch (Exception)
		{
		}
	}

	public (int IndexSize, bool Has) DiagContains(string url)
	{
		string key = KeyFromUrl(url);
		bool item = _knownKeys.ContainsKey(key);
		return (IndexSize: _knownKeys.Count, Has: item);
	}

	public void Put(string url, byte[] body, string contentType)
	{
		if (body.Length == 0)
		{
			return;
		}
		string text = KeyFromUrl(url);
		string text2 = Path.Combine(_root, text);
		string text3 = text2 + ".tmp";
		string text4 = text2 + ".meta.tmp";
		string destFileName = text2 + ".meta";
		try
		{
			File.WriteAllBytes(text3, body);
			File.WriteAllText(text4, contentType, Encoding.UTF8);
			File.Move(text4, destFileName, overwrite: true);
			File.Move(text3, text2, overwrite: true);
			_knownKeys[text] = 0;
			if (_known404.TryRemove(text, out var _))
			{
				try
				{
					File.Delete(Path.Combine(_root, AssetMissMarkers.FileNameFor(text)));
					return;
				}
				catch
				{
					return;
				}
			}
		}
		catch (Exception)
		{
			try
			{
				if (File.Exists(text3))
				{
					File.Delete(text3);
				}
			}
			catch
			{
			}
			try
			{
				if (File.Exists(text4))
				{
					File.Delete(text4);
				}
			}
			catch
			{
			}
		}
	}

	public void EvictIfOversize()
	{
		try
		{
			var list = (from f in new DirectoryInfo(_root).EnumerateFiles()
				where !f.Name.EndsWith(".meta", StringComparison.Ordinal) && !f.Name.EndsWith(".tmp", StringComparison.Ordinal)
				select new
				{
					File = f,
					Size = f.Length,
					Atime = f.LastAccessTimeUtc
				}).ToList();
			long num = 0L;
			foreach (var item in list)
			{
				num += item.Size;
			}
			if (num <= 2147483648u)
			{
				return;
			}
			foreach (var item2 in list.OrderBy(f => f.Atime).ToList())
			{
				if (num <= 2147483648u)
				{
					break;
				}
				try
				{
					item2.File.Delete();
					FileInfo fileInfo = new FileInfo(item2.File.FullName + ".meta");
					if (fileInfo.Exists)
					{
						fileInfo.Delete();
					}
					_knownKeys.TryRemove(item2.File.Name, out var _);
					num -= item2.Size;
				}
				catch (Exception)
				{
				}
			}
		}
		catch (Exception)
		{
		}
	}

	public void Invalidate(string url)
	{
		if (string.IsNullOrEmpty(url))
		{
			return;
		}
		string text = KeyFromUrl(url);
		string text2 = Path.Combine(_root, text);
		try
		{
			if (File.Exists(text2))
			{
				File.Delete(text2);
			}
			string path = text2 + ".meta";
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			_knownKeys.TryRemove(text, out var _);
		}
		catch (Exception)
		{
		}
	}

	private static string KeyFromUrl(string url)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).Substring(0, 32).ToLowerInvariant();
	}

	private static string? TryReadMeta(string assetPath)
	{
		string path = assetPath + ".meta";
		try
		{
			return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).Trim() : null;
		}
		catch
		{
			return null;
		}
	}
}
