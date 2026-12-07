using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;

namespace MiamiGraphics.Installer.Services;

public static class StubLog
{
	private static readonly object Gate = new object();

	private static bool _headerWritten;

	private const long MaxBytes = 2097152L;

	private const int KeepBytes = 524288;

	public static string? Path
	{
		get
		{
			try
			{
				string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
				if (string.IsNullOrWhiteSpace(folderPath))
				{
					return null;
				}
				return System.IO.Path.Combine(folderPath, "MiamiGraphics", "installer.log");
			}
			catch
			{
				return null;
			}
		}
	}

	public static void Write(string tag, string text)
	{
		Line("[" + tag + "] " + text);
	}

	public static void Write(string tag, string text, Exception ex)
	{
		Write(tag, $"{text}: {ex.GetType().Name}: {ex.Message}");
	}

	public static void Line(string line)
	{
		try
		{
			lock (Gate)
			{
				string path = Path;
				if (path != null)
				{
					Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
					TrimIfHuge(path);
					if (!_headerWritten)
					{
						_headerWritten = true;
						File.AppendAllText(path, Header(), Encoding.UTF8);
					}
					File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}", Encoding.UTF8);
				}
			}
		}
		catch
		{
		}
	}

	private static string Header()
	{
		string value = "?";
		string value2 = "?";
		try
		{
			value = Environment.ProcessPath ?? "?";
		}
		catch
		{
		}
		try
		{
			value2 = typeof(StubLog).Assembly.GetName().Version?.ToString() ?? "?";
		}
		catch
		{
		}
		bool value3 = false;
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			value3 = new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("==================================================================");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(22, 2, stringBuilder2);
		handler.AppendLiteral("  INSTALLER START  ");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss");
		handler.AppendLiteral("  v");
		handler.AppendFormatted(value2);
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder2);
		handler.AppendLiteral("  exe       : ");
		handler.AppendFormatted(value);
		stringBuilder4.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(34, 3, stringBuilder2);
		handler.AppendLiteral("  os        : ");
		handler.AppendFormatted(Environment.OSVersion);
		handler.AppendLiteral("  user: ");
		handler.AppendFormatted(Environment.UserName);
		handler.AppendLiteral("  elevated: ");
		handler.AppendFormatted(value3);
		stringBuilder5.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder2);
		handler.AppendLiteral("  args      : ");
		handler.AppendFormatted(string.Join(" ", Environment.GetCommandLineArgs().Skip(1)));
		stringBuilder6.AppendLine(ref handler);
		stringBuilder.AppendLine("==================================================================");
		return stringBuilder.ToString();
	}

	private static void TrimIfHuge(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (fileInfo.Exists && fileInfo.Length > 2097152)
			{
				byte[] array = File.ReadAllBytes(path);
				byte[] bytes = array.AsSpan(array.Length - 524288).ToArray();
				File.WriteAllBytes(path, bytes);
			}
		}
		catch
		{
		}
	}
}
