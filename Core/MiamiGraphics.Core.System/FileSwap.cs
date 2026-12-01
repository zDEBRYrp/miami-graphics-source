using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace MiamiGraphics.Core.System;

public static class FileSwap
{
	public sealed record BusyNote(string File, string Holders, DateTime AtUtc);

	public static Func<string, string>? DescribeHolders;

	public static Action<string>? Log;

	private static readonly object Gate = new object();

	private static BusyNote? _last;

	public static BusyNote? RecentBusy(TimeSpan within)
	{
		lock (Gate)
		{
			BusyNote last = _last;
			return ((object)last != null && DateTime.UtcNow - last.AtUtc <= within) ? last : null;
		}
	}

	public static void ForgetBusy()
	{
		lock (Gate)
		{
			_last = null;
		}
	}

	public static void MoveOverwriteWhenReleased(string source, string dest, int budgetMs = 60000)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text = null;
		int num = 250;
		while (true)
		{
			try
			{
				File.Move(source, dest, overwrite: true);
				if (text != null)
				{
					Write($"{Path.GetFileName(dest)}: файл держал другой процесс ({Or(text)}), заменён через {(double)stopwatch.ElapsedMilliseconds / 1000.0:0.0} с");
				}
				break;
			}
			catch (Exception ex) when (IsTransientLock(ex))
			{
				if (text == null)
				{
					text = Holders(source, dest);
					Write($"{Path.GetFileName(source)} -> {Path.GetFileName(dest)}: занято ({Or(text)}), жду до {budgetMs / 1000} с");
				}
				if (stopwatch.ElapsedMilliseconds + num >= budgetMs)
				{
					var (text2, text3) = Culprit(source, dest);
					Remember(text2, text3);
					Write($"{Path.GetFileName(source)} -> {Path.GetFileName(dest)}: не отпустили за {(double)stopwatch.ElapsedMilliseconds / 1000.0:0.0} с; держат {Path.GetFileName(text2)}: {Or(text3)}; {ex.GetType().Name}: {ex.Message}");
					throw new FileBusyException(ex, text2, text3);
				}
				Thread.Sleep(num);
			}
			num = Math.Min(num * 2, 2000);
		}
	}

	public static void WriteAllTextAtomic(string path, string contents, int budgetMs = 10000)
	{
		string directoryName = Path.GetDirectoryName(path);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string text = path + ".tmp";
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool flag = false;
		int num = 250;
		while (true)
		{
			try
			{
				using (FileStream fileStream = new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None))
				{
					byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(contents);
					fileStream.Write(bytes, 0, bytes.Length);
					fileStream.Flush(flushToDisk: true);
				}
				if (flag)
				{
					Write($"{Path.GetFileName(text)}: записан через {(double)stopwatch.ElapsedMilliseconds / 1000.0:0.0} с");
				}
			}
			catch (Exception ex) when (IsTransientLock(ex))
			{
				if (!flag)
				{
					flag = true;
					Write($"{Path.GetFileName(text)}: занят ({Or(Describe(text))}), жду до {(double)budgetMs / 1000.0:0.#} с");
				}
				if (stopwatch.ElapsedMilliseconds + num >= budgetMs)
				{
					string text2 = Describe(text);
					Remember(text, text2);
					Write($"{Path.GetFileName(text)}: не отпустили за {(double)stopwatch.ElapsedMilliseconds / 1000.0:0.0} с; держит: {Or(text2)}; {ex.GetType().Name}: {ex.Message}");
					throw new FileBusyException(ex, text, text2);
				}
				Thread.Sleep(num);
				goto IL_0240;
			}
			break;
			IL_0240:
			num = Math.Min(num * 2, 2000);
		}
		MoveOverwriteWhenReleased(text, path, (int)Math.Max(budgetMs - stopwatch.ElapsedMilliseconds, 1000L));
	}

	public static bool DeleteWhenReleased(string path, int budgetMs = 5000)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		int num = 250;
		while (true)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				return true;
			}
			catch (Exception ex) when (IsTransientLock(ex))
			{
				if (stopwatch.ElapsedMilliseconds + num >= budgetMs)
				{
					string who = Describe(path);
					Remember(path, who);
					Write($"{Path.GetFileName(path)}: удалить не вышло за {(double)stopwatch.ElapsedMilliseconds / 1000.0:0.0} с, держит: {Or(who)}; {ex.GetType().Name}: {ex.Message}");
					return false;
				}
				Thread.Sleep(num);
			}
			catch (Exception ex2)
			{
				Write($"{Path.GetFileName(path)}: удалить не вышло: {ex2.GetType().Name}: {ex2.Message}");
				return false;
			}
			num = Math.Min(num * 2, 2000);
		}
	}

	public static bool IsTransientLock(Exception ex)
	{
		bool flag = ex is UnauthorizedAccessException;
		if (!flag)
		{
			bool flag2 = ex is IOException;
			if (flag2)
			{
				int num = ex.HResult & 0xFFFF;
				bool flag3 = (uint)(num - 32) <= 1u;
				flag2 = flag3;
			}
			flag = flag2;
		}
		return flag;
	}

	private static (string file, string who) Culprit(string source, string dest)
	{
		string text = Describe(source);
		if (text.Length > 0)
		{
			return (file: source, who: text);
		}
		string text2 = Describe(dest);
		if (text2.Length > 0)
		{
			return (file: dest, who: text2);
		}
		return (file: source, who: "");
	}

	private static string Holders(string source, string dest)
	{
		List<string> list = new List<string>();
		string[] array = new string[2] { source, dest };
		foreach (string path in array)
		{
			string text = Describe(path);
			if (text.Length > 0)
			{
				list.Add(Path.GetFileName(path) + ": " + text);
			}
		}
		return string.Join("; ", list);
	}

	private static string Describe(string path)
	{
		Func<string, string> describeHolders = DescribeHolders;
		if (describeHolders == null || !File.Exists(path))
		{
			return "";
		}
		try
		{
			return describeHolders(path) ?? "";
		}
		catch
		{
			return "";
		}
	}

	private static void Remember(string file, string who)
	{
		lock (Gate)
		{
			_last = new BusyNote(file, who, DateTime.UtcNow);
		}
	}

	private static string Or(string who)
	{
		if (who.Length <= 0)
		{
			return "держатель не определился";
		}
		return who;
	}

	private static void Write(string line)
	{
		Action<string> log = Log;
		if (log == null)
		{
			Console.WriteLine("[file-swap] " + line);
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
