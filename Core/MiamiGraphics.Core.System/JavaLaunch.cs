using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace MiamiGraphics.Core.System;

public static class JavaLaunch
{
	private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	private static int _starts;

	private static readonly HashSet<string> _logged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	internal static string? RootForTests { get; set; }

	public static int Starts => Volatile.Read(in _starts);

	public static bool IsJava(string? exe)
	{
		if (string.IsNullOrWhiteSpace(exe))
		{
			return false;
		}
		string fileName = Path.GetFileName(exe.Trim().Trim('"'));
		if (!fileName.Equals("java.exe", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("java", StringComparison.OrdinalIgnoreCase))
		{
			return fileName.Equals("javaw", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static void Apply(ProcessStartInfo psi)
	{
		if (!IsJava(psi.FileName))
		{
			return;
		}
		IReadOnlyList<string> readOnlyList = JvmOptions();
		if (psi.ArgumentList.Count > 0)
		{
			for (int i = 0; i < readOnlyList.Count; i++)
			{
				psi.ArgumentList.Insert(i, readOnlyList[i]);
			}
		}
		else
		{
			string text = string.Join(" ", readOnlyList.Select(QuoteArg));
			psi.Arguments = (string.IsNullOrWhiteSpace(psi.Arguments) ? text : (text + " " + psi.Arguments));
		}
		string text2 = FfdecHome();
		if (text2 != null)
		{
			psi.Environment["APPDATA"] = text2;
		}
		if (psi.RedirectStandardOutput)
		{
			psi.StandardOutputEncoding = Utf8;
		}
		if (psi.RedirectStandardError)
		{
			psi.StandardErrorEncoding = Utf8;
		}
	}

	public static void Started(ProcessStartInfo psi, Process? p, [CallerFilePath] string file = "", [CallerMemberName] string member = "")
	{
		try
		{
			if (!IsJava(psi.FileName))
			{
				return;
			}
			int value = Interlocked.Increment(ref _starts);
			int value2 = -1;
			try
			{
				if (p != null)
				{
					value2 = p.Id;
				}
			}
			catch
			{
			}
			Console.WriteLine($"[Java] start n={value} pid={value2} cmd={Command(psi)} from={Path.GetFileNameWithoutExtension(file)}.{member}");
		}
		catch
		{
		}
	}

	public static string Summary()
	{
		return $"[Java] starts={Starts}";
	}

	internal static string Command(ProcessStartInfo psi)
	{
		List<string> list = ((psi.ArgumentList.Count > 0) ? psi.ArgumentList.ToList() : SplitArgs(psi.Arguments ?? ""));
		int num = list.FindIndex((string a) => a == "-jar");
		for (int num2 = ((num >= 0) ? (num + 2) : 0); num2 < list.Count; num2++)
		{
			if (list[num2].StartsWith('-') && !list[num2].StartsWith("-D", StringComparison.Ordinal) && !list[num2].StartsWith("-X", StringComparison.Ordinal))
			{
				return list[num2];
			}
		}
		return "-";
	}

	private static List<string> SplitArgs(string s)
	{
		List<string> list = new List<string>();
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = false;
		foreach (char c in s)
		{
			if (c == '"')
			{
				flag = !flag;
			}
			else if (char.IsWhiteSpace(c) && !flag)
			{
				if (stringBuilder.Length > 0)
				{
					list.Add(stringBuilder.ToString());
					stringBuilder.Clear();
				}
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		if (stringBuilder.Length > 0)
		{
			list.Add(stringBuilder.ToString());
		}
		return list;
	}

	public static IReadOnlyList<string> JvmOptions()
	{
		List<string> list = new List<string> { "-Djava.awt.headless=true", "-Djna.nosys=true", "-Dsun.stdout.encoding=UTF-8", "-Dsun.stderr.encoding=UTF-8" };
		string text = TempDir();
		if (text != null)
		{
			list.Add("-Djava.io.tmpdir=" + text);
		}
		string text2 = text ?? Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
		if (AnsiPath.IsSafe(text2))
		{
			list.Add("-Djna.tmpdir=" + text2);
		}
		return list;
	}

	internal static string? TempDir()
	{
		string text = OwnDir("tmp");
		if (text != null)
		{
			return text;
		}
		try
		{
			string text2 = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
			if (AnsiPath.IsSafe(text2))
			{
				return null;
			}
			string text3 = AnsiPath.ForDllDir(text2).TrimEnd(Path.DirectorySeparatorChar);
			if (AnsiPath.IsSafe(text3))
			{
				return text3;
			}
			Log("временную папку JVM не перевести в ANSI, JNA/jansi из неё не загрузятся: " + text2);
		}
		catch (Exception ex)
		{
			Log($"временная папка JVM ({ex.GetType().Name}: {ex.Message})");
		}
		return null;
	}

	internal static string? FfdecHome()
	{
		string text = OwnDir("ffdec");
		if (text != null)
		{
			return text;
		}
		try
		{
			string text2 = Path.Combine(Path.GetTempPath(), "MiamiGraphics_ffdec");
			Directory.CreateDirectory(text2);
			return text2;
		}
		catch (Exception ex)
		{
			Log($"домашняя папка FFDec ({ex.GetType().Name}: {ex.Message})");
			return null;
		}
	}

	private static string? OwnDir(string name)
	{
		try
		{
			if (RootForTests != null)
			{
				string text = Path.Combine(RootForTests, name);
				Directory.CreateDirectory(text);
				return text;
			}
			if (!OperatingSystem.IsWindows() || !Environment.IsPrivilegedProcess)
			{
				return null;
			}
			string text2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiamiGraphics");
			string text3 = Path.Combine(text2, "java");
			string text4 = Path.Combine(text3, name);
			if (!AnsiPath.IsSafe(text4))
			{
				Log("папка JVM сама не в ANSI: " + text4);
				return null;
			}
			lock (AnsiPath.ProtectLock)
			{
				string error = null;
				string error2 = null;
				if (!ProtectedFolder.IsProtected(text2))
				{
					ProtectedFolder.TryProtect(text2, out error);
				}
				if (!ProtectedFolder.IsProtected(text3))
				{
					ProtectedFolder.TryProtect(text3, out error2);
				}
				if (!ProtectedFolder.IsProtected(text2) || !ProtectedFolder.IsProtected(text3))
				{
					Log("папка JVM не заперта (" + (error ?? error2 ?? "?") + "): " + text3);
					return null;
				}
				DirectoryInfo directoryInfo = new DirectoryInfo(text4);
				if (directoryInfo.Exists && (directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					Log("папка JVM - ссылка: " + text4);
					return null;
				}
				Directory.CreateDirectory(text4);
				return text4;
			}
		}
		catch (Exception ex)
		{
			Log($"папка JVM «{name}» ({ex.GetType().Name}: {ex.Message})");
			return null;
		}
	}

	internal static string QuoteArg(string a)
	{
		if (a.Length > 0 && a.IndexOfAny(new char[3] { ' ', '\t', '"' }) < 0)
		{
			return a;
		}
		StringBuilder stringBuilder = new StringBuilder("\"");
		int num = 0;
		foreach (char c in a)
		{
			switch (c)
			{
			case '\\':
				num++;
				break;
			case '"':
				stringBuilder.Append('\\', num * 2 + 1).Append('"');
				num = 0;
				break;
			default:
				stringBuilder.Append('\\', num).Append(c);
				num = 0;
				break;
			}
		}
		stringBuilder.Append('\\', num * 2).Append('"');
		return stringBuilder.ToString();
	}

	private static void Log(string msg)
	{
		lock (_logged)
		{
			if (!_logged.Add(msg))
			{
				return;
			}
		}
		Console.WriteLine("[java-launch] " + msg);
	}
}
