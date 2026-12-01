using System;
using System.IO;
using System.Text;
using System.Threading;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapLog
{
	private const long MaxBytes = 5242880L;

	private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	private static readonly Mutex Gate = CreateGate();

	public static string Origin { get; set; } = "лаунчер";

	public static string LogPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "logs", "hotswap.log");

	public static string PrevLogPath => Path.Combine(Path.GetDirectoryName(LogPath), "hotswap.prev.log");

	private static Mutex CreateGate()
	{
		try
		{
			return new Mutex(initiallyOwned: false, "Local\\MiamiGraphicsHotSwapLog");
		}
		catch
		{
			return new Mutex(initiallyOwned: false);
		}
	}

	public static void Write(string scope, string message)
	{
		try
		{
			string value = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Origin}:{scope}] {message}";
			bool flag = false;
			try
			{
				flag = Gate.WaitOne(3000);
			}
			catch (AbandonedMutexException)
			{
				flag = true;
			}
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
				RotateIfNeeded();
				using FileStream stream = new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
				using StreamWriter streamWriter = new StreamWriter(stream, Utf8NoBom);
				streamWriter.WriteLine(value);
			}
			finally
			{
				if (flag)
				{
					try
					{
						Gate.ReleaseMutex();
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	public static void Write(string scope, string context, Exception ex)
	{
		try
		{
			Write(scope, $"{context}: {ex.GetType().Name}: {ex.Message}" + (string.IsNullOrEmpty(ex.StackTrace) ? "" : (Environment.NewLine + ex.StackTrace)));
		}
		catch
		{
		}
	}

	public static string ReadTail(int tailKb = 64)
	{
		try
		{
			if (!File.Exists(LogPath))
			{
				return "";
			}
			long num = (long)Math.Max(1, tailKb) * 1024L;
			using FileStream fileStream = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			bool flag = fileStream.Length > num;
			if (flag)
			{
				fileStream.Seek(-num, SeekOrigin.End);
			}
			using StreamReader streamReader = new StreamReader(fileStream, Encoding.UTF8);
			string text = streamReader.ReadToEnd();
			if (flag)
			{
				int num2 = text.IndexOf('\n');
				if (num2 >= 0 && num2 + 1 < text.Length)
				{
					string text2 = text;
					int num3 = num2 + 1;
					text = text2.Substring(num3, text2.Length - num3);
				}
			}
			return text;
		}
		catch
		{
			return "";
		}
	}

	private static void RotateIfNeeded()
	{
		try
		{
			FileInfo fileInfo = new FileInfo(LogPath);
			if (!fileInfo.Exists || fileInfo.Length <= 5242880)
			{
				return;
			}
			try
			{
				if (File.Exists(PrevLogPath))
				{
					File.Delete(PrevLogPath);
				}
			}
			catch
			{
			}
			File.Move(LogPath, PrevLogPath);
		}
		catch
		{
		}
	}
}
