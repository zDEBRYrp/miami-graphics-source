using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace MiamiGraphics.Shell.Services;

public static class SessionLog
{
	private const long MaxBytes = 3145728L;

	private const int BackupCount = 3;

	private static readonly object _gate = new object();

	public static string LogDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "logs");

	public static string LogFile { get; } = Path.Combine(LogDir, "miami-launcher.log");

	public static void Info(string tag, string message)
	{
		Write("INFO", tag, message);
	}

	public static void Warn(string tag, string message)
	{
		Write("WARN", tag, message);
	}

	public static void Error(string tag, string message, Exception? ex = null)
	{
		if (ex == null)
		{
			Write("ERR ", tag, message);
			return;
		}
		Write("ERR ", tag, $"{message} :: {ex.GetType().Name}: {ex.Message}\n{ex}");
	}

	public static void SessionStart(string[]? args = null)
	{
		try
		{
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			string text = executingAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
			string value = ((!string.IsNullOrWhiteSpace(text)) ? text : (executingAssembly.GetName().Version?.ToString(3) ?? "0.0.0"));
			StringBuilder stringBuilder = new StringBuilder();
			StringBuilder stringBuilder2 = stringBuilder.Append('\n').AppendLine("==================================================================");
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(33, 1, stringBuilder2);
			handler.AppendLiteral("  SESSION START   Miami Graphics ");
			handler.AppendFormatted(value);
			StringBuilder stringBuilder3 = stringBuilder2.AppendLine(ref handler);
			StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(17, 2, stringBuilder3);
			handler2.AppendLiteral("  os        : ");
			handler2.AppendFormatted(RuntimeInformation.OSDescription);
			handler2.AppendLiteral(" (");
			handler2.AppendFormatted(RuntimeInformation.OSArchitecture);
			handler2.AppendLiteral(")");
			StringBuilder stringBuilder4 = stringBuilder3.AppendLine(ref handler2);
			StringBuilder.AppendInterpolatedStringHandler handler3 = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder4);
			handler3.AppendLiteral("  runtime   : ");
			handler3.AppendFormatted(RuntimeInformation.FrameworkDescription);
			StringBuilder stringBuilder5 = stringBuilder4.AppendLine(ref handler3);
			StringBuilder.AppendInterpolatedStringHandler handler4 = new StringBuilder.AppendInterpolatedStringHandler(23, 2, stringBuilder5);
			handler4.AppendLiteral("  machine   : ");
			handler4.AppendFormatted(Safe(() => Environment.MachineName));
			handler4.AppendLiteral("   user: ");
			handler4.AppendFormatted(Safe(() => Environment.UserName));
			StringBuilder stringBuilder6 = stringBuilder5.AppendLine(ref handler4);
			StringBuilder.AppendInterpolatedStringHandler handler5 = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder6);
			handler5.AppendLiteral("  elevated  : ");
			handler5.AppendFormatted(IsElevated());
			StringBuilder stringBuilder7 = stringBuilder6.AppendLine(ref handler5);
			StringBuilder.AppendInterpolatedStringHandler handler6 = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder7);
			handler6.AppendLiteral("  pid       : ");
			handler6.AppendFormatted(Safe(() => Environment.ProcessId.ToString()));
			StringBuilder stringBuilder8 = stringBuilder7.AppendLine(ref handler6);
			StringBuilder.AppendInterpolatedStringHandler handler7 = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder8);
			handler7.AppendLiteral("  args      : ");
			handler7.AppendFormatted((args != null && args.Length > 0) ? string.Join(' ', args) : "(none)");
			stringBuilder8.AppendLine(ref handler7).Append("==================================================================");
			Write("INFO", "session", stringBuilder.ToString());
		}
		catch
		{
		}
	}

	public static void SessionEnd(string reason)
	{
		Write("INFO", "session", "SESSION END (" + reason + ")");
	}

	public static string Tail(int maxChars)
	{
		string text4;
		try
		{
			using FileStream fileStream = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			int num = (int)Math.Min(fileStream.Length, (long)maxChars * 3L);
			fileStream.Seek(-num, SeekOrigin.End);
			byte[] array = new byte[num];
			int count = fileStream.Read(array, 0, num);
			string text = Encoding.UTF8.GetString(array, 0, count);
			if (text.Length > maxChars)
			{
				string text2 = text;
				int length = text2.Length;
				int num2 = length - maxChars;
				text = text2.Substring(num2, length - num2);
			}
			int num3 = text.IndexOf("\n", StringComparison.Ordinal);
			string text3;
			if (num3 <= 0 || num3 >= 200)
			{
				text3 = text;
			}
			else
			{
				text4 = text;
				int num2 = num3 + 1;
				text3 = text4.Substring(num2, text4.Length - num2);
			}
			text4 = text3;
		}
		catch
		{
			text4 = "";
		}
		return text4;
	}

	private static void Write(string level, string tag, string message)
	{
		try
		{
			string text = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  {level}  [{tag}]  {message}";
			lock (_gate)
			{
				Directory.CreateDirectory(LogDir);
				RotateIfNeeded();
				File.AppendAllText(LogFile, text + Environment.NewLine, Encoding.UTF8);
			}
		}
		catch
		{
			try
			{
			}
			catch
			{
			}
		}
	}

	private static void RotateIfNeeded()
	{
		try
		{
			FileInfo fileInfo = new FileInfo(LogFile);
			if (!fileInfo.Exists || fileInfo.Length < 3145728)
			{
				return;
			}
			string path = $"{LogFile}.{3}";
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			for (int num = 2; num >= 1; num--)
			{
				string text = $"{LogFile}.{num}";
				if (File.Exists(text))
				{
					File.Move(text, $"{LogFile}.{num + 1}", overwrite: true);
				}
			}
			File.Move(LogFile, LogFile + ".1", overwrite: true);
		}
		catch
		{
		}
	}

	private static bool IsElevated()
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return false;
		}
	}

	private static string Safe(Func<string> f)
	{
		try
		{
			return f();
		}
		catch
		{
			return "?";
		}
	}
}
