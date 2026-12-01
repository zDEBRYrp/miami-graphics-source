#define TRACE
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace MiamiGraphics.Core.System;

public static class AtomicFile
{
	public const string TempSuffix = ".tmp";

	public const string PrevSuffix = ".prev";

	private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	public static Action<string>? Log;

	internal static Action<string>? AfterTempFlushedForTests;

	public static void WriteAllText(string path, string contents, int budgetMs = 10000)
	{
		WriteAllBytes(path, Utf8NoBom.GetBytes(contents), budgetMs);
	}

	public static void WriteJson<T>(string path, T value, JsonSerializerOptions? options = null, int budgetMs = 10000)
	{
		WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(value, options), budgetMs);
	}

	public static void WriteAllBytes(string path, byte[] data, int budgetMs = 10000)
	{
		string full = Path.GetFullPath(path);
		string directoryName = Path.GetDirectoryName(full);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string tmp = full + ".tmp";
		Stopwatch stopwatch = Stopwatch.StartNew();
		Retry(() =>
		{
			using FileStream fileStream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
			fileStream.Write(data, 0, data.Length);
			fileStream.Flush(flushToDisk: true);
		}, tmp, budgetMs, stopwatch);
		AfterTempFlushedForTests?.Invoke(full);
		int budgetMs2 = (int)Math.Max(budgetMs - stopwatch.ElapsedMilliseconds, 1000L);
		if (File.Exists(full))
		{
			try
			{
				Retry(() =>
				{
					File.Replace(tmp, full, full + ".prev", ignoreMetadataErrors: true);
				}, full, budgetMs2, Stopwatch.StartNew());
				return;
			}
			catch (Exception ex) when (!(ex is FileBusyException) && File.Exists(tmp))
			{
				Write($"{Path.GetFileName(full)}: File.Replace не прошёл ({ex.GetType().Name}: {ex.Message}), ставлю переименованием");
				try
				{
					File.Copy(full, full + ".prev", overwrite: true);
				}
				catch
				{
				}
			}
		}
		FileSwap.MoveOverwriteWhenReleased(tmp, full, budgetMs2);
	}

	public static T? ReadJson<T>(string path, JsonSerializerOptions? options = null) where T : class
	{
		string source;
		return ReadJson<T>(path, options, out source);
	}

	public static T? ReadJson<T>(string path, JsonSerializerOptions? options, out string? source) where T : class
	{
		source = null;
		string fullPath = Path.GetFullPath(path);
		if (!File.Exists(fullPath))
		{
			return null;
		}
		string text = null;
		string[] array = new string[2]
		{
			fullPath,
			fullPath + ".prev"
		};
		foreach (string text2 in array)
		{
			byte[] array2;
			try
			{
				if (!File.Exists(text2))
				{
					continue;
				}
				array2 = File.ReadAllBytes(text2);
				goto IL_00cb;
			}
			catch (Exception ex)
			{
				Write($"{Path.GetFileName(text2)}: не читается ({ex.GetType().Name}: {ex.Message})");
			}
			continue;
			IL_00cb:
			if (array2.Length == 0 || IsAllZero(array2))
			{
				if (text == null)
				{
					text = text2;
				}
				continue;
			}
			try
			{
				T val = JsonSerializer.Deserialize<T>(array2, options);
				if (val == null)
				{
					if (text == null)
					{
						text = text2;
					}
					continue;
				}
				source = text2;
				if (!string.Equals(text2, fullPath, StringComparison.OrdinalIgnoreCase))
				{
					Write(Path.GetFileName(fullPath) + ": битый, взята прежняя версия " + Path.GetFileName(text2));
				}
				return val;
			}
			catch (JsonException)
			{
				if (text == null)
				{
					text = text2;
				}
			}
		}
		if (text != null)
		{
			Write(Path.GetFileName(fullPath) + ": годной копии нет (битый " + Path.GetFileName(text) + ")");
		}
		return null;
	}

	public static void FlushToDisk(string path, int budgetMs = 60000)
	{
		Retry(() =>
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
			fileStream.Flush(flushToDisk: true);
		}, path, budgetMs, Stopwatch.StartNew());
	}

	public static void FlushDirectoryToDisk(string dir)
	{
		foreach (string item in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
		{
			FlushToDisk(item);
		}
	}

	public static bool JsonLooksIntact(string path)
	{
		bool flag2;
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			byte[] array = new byte[256];
			int num = fileStream.Read(array, 0, array.Length);
			int num2 = ((num >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191) ? 3 : 0);
			bool flag;
			while (true)
			{
				flag = num2 < num;
				if (flag)
				{
					byte b = array[num2];
					flag2 = (((uint)(b - 9) <= 1u || b == 13 || b == 32) ? true : false);
					flag = flag2;
				}
				if (!flag)
				{
					break;
				}
				num2++;
			}
			flag = num2 < num;
			if (flag)
			{
				byte b = array[num2];
				flag2 = ((b == 91 || b == 123) ? true : false);
				flag = flag2;
			}
			flag2 = flag;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			flag2 = false;
		}
		return flag2;
	}

	public static void Delete(string path)
	{
		string fullPath = Path.GetFullPath(path);
		string[] array = new string[3]
		{
			fullPath,
			fullPath + ".tmp",
			fullPath + ".prev"
		};
		foreach (string path2 in array)
		{
			if (File.Exists(path2))
			{
				File.Delete(path2);
			}
		}
	}

	private static bool IsAllZero(byte[] bytes)
	{
		for (int i = 0; i < bytes.Length; i++)
		{
			if (bytes[i] != 0)
			{
				return false;
			}
		}
		return true;
	}

	private static void Retry(Action op, string file, int budgetMs, Stopwatch sw)
	{
		int num = 100;
		while (true)
		{
			try
			{
				op();
				break;
			}
			catch (Exception ex) when (FileSwap.IsTransientLock(ex))
			{
				if (sw.ElapsedMilliseconds + num >= budgetMs)
				{
					throw new FileBusyException(ex, file, "");
				}
				Thread.Sleep(num);
			}
			num = Math.Min(num * 2, 2000);
		}
	}

	private static void Write(string line)
	{
		Action<string> log = Log;
		if (log == null)
		{
			Trace.WriteLine("[atomic-file] " + line);
			return;
		}
		try
		{
			log(line);
		}
		catch
		{
		}
	}
}
