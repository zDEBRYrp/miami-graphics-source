using System;
using System.Collections.Concurrent;
using System.IO;

namespace MiamiGraphics.Core.System;

public static class ElevatedFolders
{
	public readonly record struct ProtectResult(bool Ok, bool WasProtectedBefore, string? Error)
	{
		public bool SafeToExecute
		{
			get
			{
				if (Ok)
				{
					return WasProtectedBefore;
				}
				return false;
			}
		}
	}

	public const string AppDirName = "app";

	public const string SetupExeName = "Miami Setup.exe";

	public const string InstallDirName = "Miami Graphics";

	private static readonly ConcurrentDictionary<string, DateTime> _deepVerified = new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

	public static bool AllowDevLookups { get; set; }

	public static string LocalDataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics");

	public static string? FindInstallRoot(string? exePath, out string reason)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(exePath))
			{
				reason = "путь exe неизвестен";
				return null;
			}
			string fullPath = Path.GetFullPath(exePath);
			if (fullPath.IndexOf("\\bin\\", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				reason = "сборка из bin\\ (разработка)";
				return null;
			}
			string directoryName = Path.GetDirectoryName(fullPath);
			if (directoryName == null || !string.Equals(Path.GetFileName(directoryName), "app", StringComparison.OrdinalIgnoreCase))
			{
				reason = "exe не в папке app\\";
				return null;
			}
			string directoryName2 = Path.GetDirectoryName(directoryName);
			if (directoryName2 == null || SafePath.IsFilesystemRoot(directoryName2))
			{
				reason = "app\\ лежит в корне диска";
				return null;
			}
			if (!string.Equals(Path.GetFileName(directoryName2), "Miami Graphics", StringComparison.OrdinalIgnoreCase))
			{
				reason = "корень называется не «Miami Graphics»";
				return null;
			}
			if (!File.Exists(Path.Combine(directoryName2, "Miami Setup.exe")))
			{
				reason = "рядом с app\\ нет «Miami Setup.exe»";
				return null;
			}
			if (Directory.Exists(Path.Combine(directoryName2, ".git")))
			{
				reason = "это репозиторий";
				return null;
			}
			if (IsSystemOrProfileFolder(directoryName2))
			{
				reason = "корень совпадает с системной/профильной папкой";
				return null;
			}
			reason = "установка";
			return directoryName2;
		}
		catch (Exception ex)
		{
			reason = "путь не разобран: " + ex.Message;
			return null;
		}
	}

	public static bool EnsureProtected(string dir, out bool wasProtected, out string? error)
	{
		error = null;
		wasProtected = ProtectedFolder.IsProtected(dir);
		if (wasProtected)
		{
			return true;
		}
		if (!ProtectedFolder.TryProtect(dir, out error))
		{
			return false;
		}
		if (ProtectedFolder.IsProtected(dir))
		{
			return true;
		}
		error = "защита поставлена, но проверка её не видит";
		return false;
	}

	public static ProtectResult EnsureProtected(string dir)
	{
		bool wasProtected;
		string error;
		return new ProtectResult(EnsureProtected(dir, out wasProtected, out error), wasProtected, error);
	}

	public static ProtectResult CheckForExec(string dir)
	{
		string text;
		try
		{
			if (SafePath.IsFilesystemRoot(dir))
			{
				return new ProtectResult(Ok: false, WasProtectedBefore: false, "корень диска");
			}
			text = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		}
		catch (Exception ex)
		{
			return new ProtectResult(Ok: false, WasProtectedBefore: false, "путь не разобран: " + ex.Message);
		}
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(text);
			if (!directoryInfo.Exists)
			{
				return new ProtectResult(Ok: false, WasProtectedBefore: false, "папки нет");
			}
			DateTime value;
			if (!ProtectedFolder.IsProtected(text))
			{
				_deepVerified.TryRemove(text, out value);
				return new ProtectResult(Ok: false, WasProtectedBefore: false, "папку не запирал лаунчер (записывать в неё может не только администратор)");
			}
			DateTime dateTime;
			try
			{
				dateTime = directoryInfo.CreationTimeUtc;
			}
			catch
			{
				dateTime = DateTime.MinValue;
			}
			if (_deepVerified.TryGetValue(text, out var value2) && value2 == dateTime && !IsReparsePoint(directoryInfo))
			{
				return new ProtectResult(Ok: true, WasProtectedBefore: true, null);
			}
			if (!ProtectedFolder.IsProtectedDeep(text, out string problem))
			{
				_deepVerified.TryRemove(text, out value);
				return new ProtectResult(Ok: false, WasProtectedBefore: false, problem);
			}
			_deepVerified[text] = dateTime;
			return new ProtectResult(Ok: true, WasProtectedBefore: true, null);
		}
		catch (Exception ex2)
		{
			return new ProtectResult(Ok: false, WasProtectedBefore: false, "проверка упала: " + ex2.GetType().Name + ": " + ex2.Message);
		}
	}

	public static bool IsTrustedToolPath(string? path, out string reason)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				reason = "путь пуст";
				return false;
			}
			if (!Path.IsPathFullyQualified(path))
			{
				if (AllowDevLookups)
				{
					reason = "dev-поиск разрешён";
					return true;
				}
				reason = "не полный путь: искался бы в PATH и текущем каталоге";
				return false;
			}
			string fullPath = Path.GetFullPath(path);
			if (IsUnder(fullPath, AppContext.BaseDirectory))
			{
				reason = "рядом с exe лаунчера";
				return true;
			}
			if (AllowDevLookups)
			{
				reason = "dev-поиск разрешён";
				return true;
			}
			string text = Path.GetFullPath(LocalDataRoot).TrimEnd(Path.DirectorySeparatorChar);
			if (IsUnder(fullPath, text))
			{
				string text2 = fullPath.Substring(text.Length).TrimStart(Path.DirectorySeparatorChar);
				string text3 = text2.Split(Path.DirectorySeparatorChar)[0];
				if (text3.Length == 0 || text3.Length == text2.Length)
				{
					reason = "лежит прямо в %LocalAppData%\\MiamiGraphics, не в запертой подпапке";
					return false;
				}
				ProtectResult protectResult = CheckForExec(Path.Combine(text, text3));
				reason = (protectResult.SafeToExecute ? "в запертой папке лаунчера" : ("папка " + text3 + ": " + protectResult.Error));
				return protectResult.SafeToExecute;
			}
			reason = "вне папок лаунчера";
			return false;
		}
		catch (Exception ex)
		{
			reason = "путь не разобран: " + ex.Message;
			return false;
		}
	}

	private static bool IsUnder(string fullPath, string dir)
	{
		string text = Path.GetFullPath(dir);
		if (!text.EndsWith(Path.DirectorySeparatorChar))
		{
			text += Path.DirectorySeparatorChar;
		}
		return fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsReparsePoint(FileSystemInfo fsi)
	{
		try
		{
			return (fsi.Attributes & FileAttributes.ReparsePoint) != 0;
		}
		catch
		{
			return true;
		}
	}

	private static bool IsSystemOrProfileFolder(string dir)
	{
		string text = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
		Environment.SpecialFolder[] array = new Environment.SpecialFolder[11]
		{
			Environment.SpecialFolder.Windows,
			Environment.SpecialFolder.System,
			Environment.SpecialFolder.SystemX86,
			Environment.SpecialFolder.ProgramFiles,
			Environment.SpecialFolder.ProgramFilesX86,
			Environment.SpecialFolder.UserProfile,
			Environment.SpecialFolder.Desktop,
			Environment.SpecialFolder.Personal,
			Environment.SpecialFolder.LocalApplicationData,
			Environment.SpecialFolder.ApplicationData,
			Environment.SpecialFolder.CommonApplicationData
		};
		for (int i = 0; i < array.Length; i++)
		{
			string folderPath = Environment.GetFolderPath(array[i]);
			if (!string.IsNullOrEmpty(folderPath))
			{
				folderPath = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar);
				if (string.Equals(text, folderPath, StringComparison.OrdinalIgnoreCase) || folderPath.StartsWith(text + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		return false;
	}
}
