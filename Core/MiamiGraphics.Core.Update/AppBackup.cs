using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Update;

public static class AppBackup
{
	public sealed record Marker([property: JsonPropertyName("version")] string Version, [property: JsonPropertyName("utc")] DateTime Utc);

	public const string PrevSuffix = ".prev";

	public const string MarkerFileName = ".mg_prev.json";

	private const long LinkThreshold = 1048576L;

	public static string PrevDirFor(string appDir)
	{
		return Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir)) + ".prev";
	}

	public static string? AppDirForPrev(string prevDir)
	{
		string text = Path.TrimEndingDirectorySeparator(Path.GetFullPath(prevDir));
		if (!text.EndsWith(".prev", StringComparison.OrdinalIgnoreCase) || text.Length <= ".prev".Length)
		{
			return null;
		}
		string text2 = text;
		int length = ".prev".Length;
		return text2.Substring(0, text2.Length - length);
	}

	public static string ReadAppVersion(string appDir)
	{
		try
		{
			string text = Path.Combine(appDir, "Miami Graphics.dll");
			if (!File.Exists(text))
			{
				return "";
			}
			return (FileVersionInfo.GetVersionInfo(text).ProductVersion ?? "").Split('+')[0].Trim();
		}
		catch
		{
			return "";
		}
	}

	public static Marker? ReadMarker(string prevDir)
	{
		try
		{
			string path = Path.Combine(prevDir, ".mg_prev.json");
			return File.Exists(path) ? JsonSerializer.Deserialize<Marker>(File.ReadAllText(path)) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void WriteMarker(string prevDir, string version)
	{
		File.WriteAllText(Path.Combine(prevDir, ".mg_prev.json"), JsonSerializer.Serialize(new Marker(version, DateTime.UtcNow)));
	}

	private static bool IsTransient(string path)
	{
		if (!path.EndsWith(".dold", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".dnew", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(path).Equals(".mg_write_probe.tmp", StringComparison.OrdinalIgnoreCase))
		{
			return Path.GetFileName(path).Equals(".mg_prev.json", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string? Create(string appDir, Action<string>? log = null)
	{
		string text = PrevDirFor(appDir);
		string text2 = text + ".tmp";
		try
		{
			if (!Directory.Exists(appDir))
			{
				return "нет папки приложения";
			}
			DeleteDir(text2);
			if (Directory.Exists(text) && !DeleteDir(text))
			{
				return "не удалось убрать прежний " + Path.GetFileName(text);
			}
			Directory.CreateDirectory(text2);
			int num = 0;
			int num2 = 0;
			foreach (string item in Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories))
			{
				if (!IsTransient(item))
				{
					string relativePath = Path.GetRelativePath(appDir, item);
					string text3 = Path.Combine(text2, relativePath);
					Directory.CreateDirectory(Path.GetDirectoryName(text3));
					if (ShouldLink(item) && TryHardLink(text3, item))
					{
						num++;
						continue;
					}
					File.Copy(item, text3, overwrite: true);
					num2++;
				}
			}
			WriteMarker(text2, ReadAppVersion(appDir));
			Directory.Move(text2, text);
			log?.Invoke($"резервная копия {Path.GetFileName(text)}: связано {num}, скопировано {num2}");
			return null;
		}
		catch (Exception ex)
		{
			DeleteDir(text2);
			return ex.GetType().Name + ": " + ex.Message;
		}
	}

	private static bool ShouldLink(string path)
	{
		if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		try
		{
			return new FileInfo(path).Length >= 1048576;
		}
		catch
		{
			return false;
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateHardLinkW", SetLastError = true)]
	private static extern bool CreateHardLinkNative(string lpFileName, string lpExistingFileName, nint lpSecurityAttributes);

	private static bool TryHardLink(string link, string existing)
	{
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		try
		{
			return CreateHardLinkNative(link, existing, IntPtr.Zero);
		}
		catch
		{
			return false;
		}
	}

	public static string? Restore(string appDir, bool allowDirSwap, Action<string>? log = null)
	{
		string text = PrevDirFor(appDir);
		if ((object)ReadMarker(text) == null)
		{
			return "нет полной резервной копии " + Path.GetFileName(text);
		}
		if (allowDirSwap)
		{
			string text2 = $"{Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir))}.bad{Environment.TickCount64:x}";
			try
			{
				if (Directory.Exists(appDir))
				{
					Directory.Move(appDir, text2);
				}
				try
				{
					Directory.Move(text, appDir);
					TryDelete(Path.Combine(appDir, ".mg_prev.json"));
					DeleteDir(text2);
					log?.Invoke("откат: папки переставлены");
					return null;
				}
				catch (Exception ex)
				{
					log?.Invoke("откат: app.prev не переставить (" + ex.Message + ") - кладу по файлам");
					if (!Directory.Exists(appDir) && Directory.Exists(text2))
					{
						Directory.Move(text2, appDir);
					}
				}
			}
			catch (Exception ex2)
			{
				log?.Invoke("откат: app не отодвинуть (" + ex2.Message + ") - кладу по файлам");
			}
		}
		return RestoreByFiles(text, appDir, log);
	}

	private static string? RestoreByFiles(string prev, string appDir, Action<string>? log)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		Directory.CreateDirectory(appDir);
		foreach (string item in Directory.EnumerateFiles(prev, "*", SearchOption.AllDirectories))
		{
			if (IsTransient(item))
			{
				continue;
			}
			string relativePath = Path.GetRelativePath(prev, item);
			hashSet.Add(relativePath);
			string text = Path.Combine(appDir, relativePath);
			try
			{
				if (!SameContent(item, text))
				{
					Directory.CreateDirectory(Path.GetDirectoryName(text));
					File.Copy(item, text + ".dnew", overwrite: true);
					if (File.Exists(text))
					{
						TryDelete(text + ".dold");
						File.Move(text, text + ".dold");
					}
					File.Move(text + ".dnew", text);
					TryDelete(text + ".dold");
					num++;
				}
			}
			catch (Exception ex)
			{
				TryDelete(text + ".dnew");
				list.Add(relativePath + ": " + ex.Message);
			}
		}
		foreach (string item2 in Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories).ToList())
		{
			if (IsTransient(item2))
			{
				continue;
			}
			string relativePath2 = Path.GetRelativePath(appDir, item2);
			if (hashSet.Contains(relativePath2))
			{
				continue;
			}
			try
			{
				File.Delete(item2);
				num2++;
			}
			catch
			{
				try
				{
					TryDelete(item2 + ".dold");
					File.Move(item2, item2 + ".dold");
					num2++;
				}
				catch (Exception ex2)
				{
					list.Add(relativePath2 + ": " + ex2.Message);
				}
			}
		}
		log?.Invoke($"откат по файлам: заменено {num}, убрано {num2}, ошибок {list.Count}");
		if (list.Count != 0)
		{
			return "не вернулись файлы: " + string.Join("; ", list.Take(5));
		}
		return null;
	}

	private static bool SameContent(string a, string b)
	{
		try
		{
			if (!File.Exists(b))
			{
				return false;
			}
			if (new FileInfo(a).Length != new FileInfo(b).Length)
			{
				return false;
			}
			return Enumerable.SequenceEqual(Sha256(a), Sha256(b));
		}
		catch
		{
			return false;
		}
	}

	private static byte[] Sha256(string path)
	{
		using FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1048576);
		return SHA256.HashData(source);
	}

	public static bool SweepStale(string appDir, TimeSpan minAge, Func<bool> watcherAlive, Action<string>? log = null)
	{
		try
		{
			string text = PrevDirFor(appDir);
			DeleteDir(text + ".tmp");
			if (!Directory.Exists(text))
			{
				return false;
			}
			if (watcherAlive())
			{
				return false;
			}
			Marker marker = ReadMarker(text);
			if (DateTime.UtcNow - (marker?.Utc ?? Directory.GetLastWriteTimeUtc(text)) < minAge)
			{
				return false;
			}
			bool flag = DeleteDir(text);
			log?.Invoke(flag ? ("убрал " + Path.GetFileName(text) + " (проба обновления давно закончилась)") : (Path.GetFileName(text) + " убрать не удалось - в другой раз"));
			return flag;
		}
		catch
		{
			return false;
		}
	}

	internal static bool DeleteDir(string dir)
	{
		try
		{
			if (!Directory.Exists(dir))
			{
				return true;
			}
			foreach (string item in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
			{
				try
				{
					File.SetAttributes(item, FileAttributes.Normal);
				}
				catch
				{
				}
			}
			Directory.Delete(dir, recursive: true);
			return true;
		}
		catch
		{
			return !Directory.Exists(dir);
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
