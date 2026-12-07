using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class BridgeResources
{
	private sealed class Entry
	{
		public required string Id;

		public required string Mime;

		public required long Size;

		public byte[]? Data;

		public string? Path;

		public bool Owned;

		public bool Spilling;

		public long Touched;

		public int Refs = 1;
	}

	public readonly record struct Stats(int Entries, long MemoryBytes, long DiskBytes, int Files);

	public const string Host = "res.huntergraphics.local";

	public const string Origin = "https://res.huntergraphics.local";

	private const string BlobPrefix = "https://res.huntergraphics.local/b/";

	private const string FilePrefix = "https://res.huntergraphics.local/f/";

	public const string UploadPath = "/upload";

	public const long UploadMax = 268435456L;

	private static readonly object _gate = new object();

	private static readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

	private static long _memBytes;

	private static long _diskBytes;

	private static long _tick;

	private static string? _spillDir;

	private static Func<string>? _spillRootOverride;

	public static long MemoryBudget { get; set; } = 402653184L;

	public static long DiskBudget { get; set; } = 4294967296L;

	public static bool Inline { get; set; } = Environment.GetEnvironmentVariable("MG_BRIDGE_INLINE") == "1";

	internal static void UseSpillRoot(Func<string> root)
	{
		lock (_gate)
		{
			_spillRootOverride = root;
			_spillDir = null;
		}
	}

	public static string Put(byte[] bytes, string mime)
	{
		ArgumentNullException.ThrowIfNull(bytes, "bytes");
		mime = NormalizeMime(mime);
		if (Inline)
		{
			return "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
		}
		string text = Convert.ToHexString(SHA256.HashData(bytes), 0, 16).ToLowerInvariant();
		string result = "https://res.huntergraphics.local/b/" + text + "." + ExtOf(mime);
		List<Entry> list = null;
		lock (_gate)
		{
			if (_entries.TryGetValue(text, out Entry value))
			{
				value.Touched = ++_tick;
				value.Refs++;
				return result;
			}
			_entries[text] = new Entry
			{
				Id = text,
				Mime = mime,
				Size = bytes.LongLength,
				Data = bytes,
				Touched = ++_tick
			};
			_memBytes += bytes.LongLength;
			if (_memBytes > MemoryBudget)
			{
				list = PickSpillLocked(text);
			}
		}
		if (list != null)
		{
			Spill(list);
		}
		return result;
	}

	public static string PutPng(byte[] png)
	{
		return Put(png, "image/png");
	}

	public static string? PutFile(string path, string? mime = null)
	{
		if (string.IsNullOrEmpty(path))
		{
			return null;
		}
		FileInfo fileInfo;
		try
		{
			fileInfo = new FileInfo(Path.GetFullPath(path));
		}
		catch
		{
			return null;
		}
		if (!fileInfo.Exists)
		{
			return null;
		}
		mime = NormalizeMime(mime ?? MimeOfPath(fileInfo.FullName));
		if (Inline)
		{
			try
			{
				return "data:" + mime + ";base64," + Convert.ToBase64String(File.ReadAllBytes(fileInfo.FullName));
			}
			catch
			{
				return null;
			}
		}
		string s = fileInfo.FullName.ToLowerInvariant() + "|" + fileInfo.Length + "|" + fileInfo.LastWriteTimeUtc.Ticks;
		string text = "f" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)), 0, 16).ToLowerInvariant();
		lock (_gate)
		{
			if (_entries.TryGetValue(text, out Entry value))
			{
				value.Touched = ++_tick;
				value.Refs++;
			}
			else
			{
				_entries[text] = new Entry
				{
					Id = text,
					Mime = mime,
					Size = fileInfo.Length,
					Path = fileInfo.FullName,
					Touched = ++_tick
				};
			}
		}
		return "https://res.huntergraphics.local/f/" + text + "." + ExtOf(mime);
	}

	public static bool TryRead(string? s, out byte[] bytes, out string mime)
	{
		bytes = Array.Empty<byte>();
		mime = "";
		if (string.IsNullOrEmpty(s))
		{
			return false;
		}
		if (IsResourceUrl(s))
		{
			if (!TryOpen(IdOf(s), out byte[] data, out string mime2, out bool _))
			{
				return false;
			}
			bytes = data;
			mime = mime2;
			return true;
		}
		if (!s.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		int num = s.IndexOf(',');
		if (num < 0)
		{
			return false;
		}
		ReadOnlySpan<char> span = s.AsSpan(5, num - 5);
		if (!span.EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		try
		{
			int num2 = num + 1;
			bytes = Convert.FromBase64String(s.Substring(num2, s.Length - num2));
		}
		catch (FormatException)
		{
			return false;
		}
		mime = span.Slice(0, span.Length - 7).ToString().ToLowerInvariant();
		return true;
	}

	public static bool IsResourceUrl(string? s)
	{
		if (s != null)
		{
			if (!s.StartsWith("https://res.huntergraphics.local/b/", StringComparison.OrdinalIgnoreCase))
			{
				return s.StartsWith("https://res.huntergraphics.local/f/", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static string? InlineIfResource(string? s)
	{
		if (!IsResourceUrl(s) || !TryRead(s, out byte[] bytes, out string mime))
		{
			return s;
		}
		return "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
	}

	public static string? TakeUploadInline(string? s)
	{
		if (!IsResourceUrl(s))
		{
			return s;
		}
		string result = InlineIfResource(s);
		Release(new string[1] { s });
		return result;
	}

	public static string? Externalize(string? s)
	{
		if (Inline || s == null || !s.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
		{
			return s;
		}
		if (!TryRead(s, out byte[] bytes, out string mime))
		{
			return s;
		}
		return Put(bytes, mime);
	}

	public static Dictionary<string, string> Externalize(IReadOnlyDictionary<string, string> map)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(map.Count, StringComparer.Ordinal);
		foreach (var (key, s) in map)
		{
			dictionary[key] = Externalize(s);
		}
		return dictionary;
	}

	public static byte[] TakeBytes(string s)
	{
		if (IsResourceUrl(s))
		{
			if (!TryRead(s, out byte[] bytes, out string _))
			{
				throw new FormatException("bridge resource is gone");
			}
			Release(new string[1] { s });
			return bytes;
		}
		string s2;
		if (!s.Contains(','))
		{
			s2 = s;
		}
		else
		{
			string mime = s;
			int num = s.IndexOf(',') + 1;
			s2 = mime.Substring(num, mime.Length - num);
		}
		return Convert.FromBase64String(s2);
	}

	public static string? PutUpload(Stream body, string? mime)
	{
		using MemoryStream memoryStream = new MemoryStream();
		byte[] array = new byte[81920];
		int num;
		while ((num = body.Read(array, 0, array.Length)) > 0)
		{
			if (memoryStream.Length + num > 268435456)
			{
				return null;
			}
			memoryStream.Write(array, 0, num);
		}
		if (memoryStream.Length == 0L)
		{
			return null;
		}
		return Put(memoryStream.ToArray(), mime ?? "application/octet-stream");
	}

	public static bool TryServe(string absolutePath, out byte[] data, out string mime, out bool immutable)
	{
		data = Array.Empty<byte>();
		mime = "";
		immutable = false;
		if (string.IsNullOrEmpty(absolutePath))
		{
			return false;
		}
		string text = absolutePath.TrimStart('/');
		if (!text.StartsWith("b/", StringComparison.Ordinal) && !text.StartsWith("f/", StringComparison.Ordinal))
		{
			return false;
		}
		if (!TryOpen(IdOf(text), out data, out mime, out var external))
		{
			return false;
		}
		immutable = !external;
		return true;
	}

	public static int Release(IEnumerable<string?> urls)
	{
		List<string> list = new List<string>();
		int num = 0;
		lock (_gate)
		{
			foreach (string url in urls)
			{
				if (!IsResourceUrl(url))
				{
					continue;
				}
				string key = IdOf(url);
				if (_entries.TryGetValue(key, out Entry value) && --value.Refs <= 0)
				{
					_entries.Remove(key);
					num++;
					if (value.Data != null)
					{
						_memBytes -= value.Size;
					}
					else if (value.Owned)
					{
						_diskBytes -= value.Size;
						list.Add(value.Path);
					}
				}
			}
		}
		foreach (string item in list)
		{
			TryDelete(item);
		}
		return num;
	}

	public static void Shutdown()
	{
		string spillDir;
		lock (_gate)
		{
			_entries.Clear();
			_memBytes = (_diskBytes = 0L);
			spillDir = _spillDir;
			_spillDir = null;
		}
		if (spillDir != null)
		{
			try
			{
				Directory.Delete(spillDir, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static Stats GetStats()
	{
		lock (_gate)
		{
			return new Stats(_entries.Count, _memBytes, _diskBytes, Enumerable.Count(_entries.Values, (Entry e) => e.Data == null));
		}
	}

	private static bool TryOpen(string id, out byte[] data, out string mime, out bool external)
	{
		data = Array.Empty<byte>();
		mime = "";
		external = false;
		string path;
		lock (_gate)
		{
			if (!_entries.TryGetValue(id, out Entry value))
			{
				return false;
			}
			value.Touched = ++_tick;
			mime = value.Mime;
			external = value.Path != null && !value.Owned;
			if (value.Data != null)
			{
				data = value.Data;
				return true;
			}
			path = value.Path;
		}
		try
		{
			data = File.ReadAllBytes(path);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static List<Entry> PickSpillLocked(string keep)
	{
		long num = _memBytes - MemoryBudget;
		List<Entry> list = new List<Entry>();
		foreach (Entry item in from e in _entries.Values
			where e.Data != null && !e.Spilling && e.Id != keep
			orderby e.Touched
			select e)
		{
			if (num <= 0)
			{
				break;
			}
			item.Spilling = true;
			list.Add(item);
			num -= item.Size;
		}
		return list;
	}

	private static void Spill(List<Entry> list)
	{
		string path;
		try
		{
			path = SpillDir();
		}
		catch (Exception)
		{
			lock (_gate)
			{
				foreach (Entry item in list)
				{
					item.Spilling = false;
				}
				return;
			}
		}
		foreach (Entry item2 in list)
		{
			string path2 = Path.Combine(path, item2.Id);
			byte[] data;
			lock (_gate)
			{
				data = item2.Data;
			}
			if (data == null)
			{
				continue;
			}
			try
			{
				if (!File.Exists(path2))
				{
					File.WriteAllBytes(path2, data);
				}
			}
			catch (Exception)
			{
				lock (_gate)
				{
					item2.Spilling = false;
				}
				continue;
			}
			lock (_gate)
			{
				item2.Spilling = false;
				if (!_entries.TryGetValue(item2.Id, out Entry value) || value != item2 || item2.Data == null)
				{
					TryDelete(path2);
					continue;
				}
				item2.Data = null;
				item2.Path = path2;
				item2.Owned = true;
				_memBytes -= item2.Size;
				_diskBytes += item2.Size;
			}
		}
		TrimDisk();
	}

	private static void TrimDisk()
	{
		List<string> list = new List<string>();
		lock (_gate)
		{
			if (_diskBytes <= DiskBudget)
			{
				return;
			}
			foreach (Entry item in (from e in _entries.Values
				where e.Owned && e.Data == null
				orderby e.Touched
				select e).ToList())
			{
				if (_diskBytes <= DiskBudget)
				{
					break;
				}
				_entries.Remove(item.Id);
				_diskBytes -= item.Size;
				list.Add(item.Path);
			}
		}
		foreach (string item2 in list)
		{
			TryDelete(item2);
		}
	}

	private static string SpillDir()
	{
		lock (_gate)
		{
			if (_spillDir != null)
			{
				return _spillDir;
			}
			string text = _spillRootOverride?.Invoke() ?? AppDataRoot.Dir("bridge_res");
			Directory.CreateDirectory(text);
			foreach (string item in Directory.EnumerateDirectories(text))
			{
				if (!int.TryParse(Path.GetFileName(item), out var result) || (result != Environment.ProcessId && !ProcessAlive(result)))
				{
					try
					{
						Directory.Delete(item, recursive: true);
					}
					catch
					{
					}
				}
			}
			_spillDir = Path.Combine(text, Environment.ProcessId.ToString());
			Directory.CreateDirectory(_spillDir);
			return _spillDir;
		}
	}

	private static bool ProcessAlive(int pid)
	{
		try
		{
			using Process process = Process.GetProcessById(pid);
			return !process.HasExited;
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
			File.Delete(path);
		}
		catch
		{
		}
	}

	private static string IdOf(string urlOrPath)
	{
		string text = urlOrPath;
		int num = text.IndexOfAny(new char[2] { '?', '#' });
		if (num >= 0)
		{
			text = text.Substring(0, num);
		}
		int num2 = text.LastIndexOf('/');
		if (num2 >= 0)
		{
			string text2 = text;
			int num3 = num2 + 1;
			text = text2.Substring(num3, text2.Length - num3);
		}
		int num4 = text.IndexOf('.');
		if (num4 >= 0)
		{
			text = text.Substring(0, num4);
		}
		return text.ToLowerInvariant();
	}

	private static string NormalizeMime(string? mime)
	{
		string text = (mime ?? "").Trim().ToLowerInvariant();
		int num = text.IndexOf(';');
		if (num >= 0)
		{
			text = text.Substring(0, num).Trim();
		}
		int length = text.Length;
		bool flag = ((length > 100 || length == 0) ? true : false);
		if (flag || text.Count((char c) => c == '/') != 1 || text.Any((char c) =>
		{
			bool flag2 = char.IsAsciiLetterOrDigit(c);
			if (!flag2)
			{
				bool flag3;
				switch (c)
				{
				case '+':
				case '-':
				case '.':
				case '/':
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			return !flag2;
		}))
		{
			return "application/octet-stream";
		}
		return text;
	}

	internal static string ExtOf(string mime)
	{
		switch (mime)
		{
		case "image/png":
			return "png";
		case "image/webp":
			return "webp";
		case "image/jpeg":
			return "jpg";
		case "image/gif":
			return "gif";
		case "image/svg+xml":
			return "svg";
		case "font/ttf":
			return "ttf";
		case "font/otf":
			return "otf";
		case "audio/wav":
		case "audio/x-wav":
			return "wav";
		case "model/gltf-binary":
			return "glb";
		case "application/json":
			return "json";
		default:
			return "bin";
		}
	}

	internal static string MimeOfPath(string path)
	{
		string text = Path.GetExtension(path).ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length != 4)
			{
				if (length == 5)
				{
					char c = text[2];
					if (c != 'e')
					{
						if (c != 'p')
						{
							if (c == 's' && text == ".json")
							{
								return "application/json";
							}
						}
						else if (text == ".jpeg")
						{
							goto IL_0148;
						}
					}
					else if (text == ".webp")
					{
						return "image/webp";
					}
				}
			}
			else
			{
				char c = text[1];
				if ((uint)c <= 111u)
				{
					if (c != 'g')
					{
						if (c != 'j')
						{
							if (c == 'o' && text == ".otf")
							{
								return "font/otf";
							}
						}
						else if (text == ".jpg")
						{
							goto IL_0148;
						}
					}
					else
					{
						if (text == ".gif")
						{
							return "image/gif";
						}
						if (text == ".glb")
						{
							return "model/gltf-binary";
						}
					}
				}
				else
				{
					switch (c)
					{
					case 'p':
						if (!(text == ".png"))
						{
							break;
						}
						return "image/png";
					case 't':
						if (!(text == ".ttf"))
						{
							break;
						}
						return "font/ttf";
					case 'w':
						if (!(text == ".wav"))
						{
							break;
						}
						return "audio/wav";
					}
				}
			}
		}
		return "application/octet-stream";
		IL_0148:
		return "image/jpeg";
	}
}
