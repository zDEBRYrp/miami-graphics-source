using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Installer.Services;

internal static class InstallRootGuard
{
	public sealed class RootPin : IDisposable
	{
		private readonly SafeFileHandle _handle;

		public string Path { get; }

		internal RootPin(SafeFileHandle handle, string path)
		{
			_handle = handle;
			Path = path;
		}

		public void Dispose()
		{
			_handle.Dispose();
		}
	}

	public const string RootFolderName = "Miami Graphics";

	private const string MachineKeyPath = "SOFTWARE\\MiamiGraphics";

	private const string MachineValueName = "InstallLocation";

	private const uint FileListDirectory = 1u;

	private const uint FileReadAttributes = 128u;

	private const uint FileFlagBackupSemantics = 33554432u;

	public static bool IsPlausibleInstallRoot(string? loc)
	{
		string reason;
		return IsPlausibleInstallRoot(loc, out reason);
	}

	public static bool IsPlausibleInstallRoot(string? loc, out string reason)
	{
		reason = "";
		if (string.IsNullOrWhiteSpace(loc))
		{
			reason = "пустой путь";
			return false;
		}
		try
		{
			if (!IsCmdSafePath(loc))
			{
				reason = "недопустимые символы в пути";
				return false;
			}
			if (loc.StartsWith("\\\\", StringComparison.Ordinal) || !Path.IsPathFullyQualified(loc))
			{
				reason = "сетевой или неполный путь";
				return false;
			}
			string text = Normalize(loc);
			if (!Directory.Exists(text))
			{
				reason = "папки нет";
				return false;
			}
			string text2 = Path.GetPathRoot(text)?.TrimEnd(Path.DirectorySeparatorChar);
			if (string.IsNullOrEmpty(text2) || string.Equals(text, text2, StringComparison.OrdinalIgnoreCase))
			{
				reason = "корень диска";
				return false;
			}
			if (!string.Equals(Path.GetFileName(text), "Miami Graphics", StringComparison.OrdinalIgnoreCase))
			{
				reason = "папка называется не «Miami Graphics»";
				return false;
			}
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
					folderPath = Normalize(folderPath);
					if (string.Equals(text, folderPath, StringComparison.OrdinalIgnoreCase) || folderPath.StartsWith(text + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
					{
						reason = "системная или профильная папка";
						return false;
					}
				}
			}
			if (!File.Exists(Path.Combine(text, "Miami Setup.exe")) && !File.Exists(Path.Combine(text, "app", "Miami Graphics.exe")))
			{
				reason = "внутри нет установки Miami Graphics";
				return false;
			}
			using RootPin rootPin = TryPin(text, out reason);
			return rootPin != null;
		}
		catch (Exception ex)
		{
			reason = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	public static bool IsTrustedWithoutMachineRecord(string loc)
	{
		try
		{
			string text = Normalize(loc);
			if (!IsUnderProgramFiles(text))
			{
				return false;
			}
			string directoryName = Path.GetDirectoryName(text);
			return directoryName != null && ProtectedFolder.IsProtected(directoryName);
		}
		catch
		{
			return false;
		}
	}

	public static bool IsUnderProgramFiles(string loc)
	{
		try
		{
			string text = Normalize(loc);
			Environment.SpecialFolder[] array = new Environment.SpecialFolder[2]
			{
				Environment.SpecialFolder.ProgramFiles,
				Environment.SpecialFolder.ProgramFilesX86
			};
			for (int i = 0; i < array.Length; i++)
			{
				string folderPath = Environment.GetFolderPath(array[i]);
				if (!string.IsNullOrEmpty(folderPath) && text.StartsWith(Normalize(folderPath) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	public static bool IsCmdSafePath(string? path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return false;
		}
		foreach (char c in path)
		{
			if (char.IsControl(c))
			{
				return false;
			}
			bool flag;
			switch (c)
			{
			case '!':
			case '"':
			case '%':
			case '&':
			case '<':
			case '>':
			case '^':
			case '|':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				return false;
			}
		}
		return true;
	}

	public static bool IsReparsePoint(string path)
	{
		try
		{
			return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
		}
		catch
		{
			return false;
		}
	}

	public static string Normalize(string path)
	{
		return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
	}

	public static string? ReadMachineInstallRoot()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\MiamiGraphics");
			return (registryKey2?.GetValue("InstallLocation") is string text && !string.IsNullOrWhiteSpace(text)) ? text : null;
		}
		catch (Exception ex)
		{
			StubLog.Line("[install-root] HKLM read: " + ex.Message);
			return null;
		}
	}

	public static void WriteMachineInstallRoot(string root)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.CreateSubKey("SOFTWARE\\MiamiGraphics", writable: true);
			registryKey2?.SetValue("InstallLocation", Normalize(root), RegistryValueKind.String);
		}
		catch (Exception ex)
		{
			StubLog.Line("[install-root] HKLM write: " + ex.Message);
		}
	}

	public static void DeleteMachineInstallRoot()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\MiamiGraphics", writable: true);
			registryKey2?.DeleteValue("InstallLocation", throwOnMissingValue: false);
			bool num = registryKey2 != null && registryKey2.ValueCount == 0 && registryKey2.SubKeyCount == 0;
			registryKey2?.Dispose();
			if (num)
			{
				registryKey.DeleteSubKey("SOFTWARE\\MiamiGraphics", throwOnMissingSubKey: false);
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[install-root] HKLM delete: " + ex.Message);
		}
	}

	public static RootPin? TryPin(string dir, out string reason)
	{
		reason = "";
		string text;
		try
		{
			text = Normalize(dir);
		}
		catch (Exception ex)
		{
			reason = "кривой путь: " + ex.Message;
			return null;
		}
		SafeFileHandle safeFileHandle = CreateFileW(text, 129u, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, 33554432u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			reason = $"не открылась (win32 {Marshal.GetLastWin32Error()})";
			safeFileHandle.Dispose();
			return null;
		}
		string text2 = FinalPath(safeFileHandle);
		if (text2 == null)
		{
			reason = $"реальный путь не получен (win32 {Marshal.GetLastWin32Error()})";
			safeFileHandle.Dispose();
			return null;
		}
		if (!string.Equals(text2, text, StringComparison.OrdinalIgnoreCase))
		{
			reason = "путь ведёт через ссылку: " + text + " -> " + text2;
			safeFileHandle.Dispose();
			return null;
		}
		return new RootPin(safeFileHandle, text);
	}

	public static bool DeleteTreeNoFollow(string path, Action<string> log, Action<string>? onLockedFile = null)
	{
		string text;
		try
		{
			text = Normalize(path);
		}
		catch (Exception ex)
		{
			log($"rm {path}: кривой путь ({ex.Message})");
			return false;
		}
		FileAttributes attributes;
		try
		{
			attributes = File.GetAttributes(text);
		}
		catch (FileNotFoundException)
		{
			return true;
		}
		catch (DirectoryNotFoundException)
		{
			return true;
		}
		catch (Exception ex4)
		{
			log("rm " + text + ": " + ex4.Message);
			return false;
		}
		return DeleteEntryNoFollow(text, attributes, log, onLockedFile, 0);
	}

	private static bool DeleteEntryNoFollow(string path, FileAttributes attrs, Action<string> log, Action<string>? onLockedFile, int depth)
	{
		try
		{
			if ((attrs & FileAttributes.ReparsePoint) != 0)
			{
				if ((attrs & FileAttributes.Directory) != 0)
				{
					Directory.Delete(path, recursive: false);
				}
				else
				{
					File.Delete(path);
				}
				return true;
			}
			if ((attrs & FileAttributes.Directory) == 0)
			{
				return DeleteFileNoFollow(path, log, onLockedFile);
			}
			if (depth > 64)
			{
				log("rm " + path + ": слишком глубокое дерево - не трогаю");
				return false;
			}
			bool flag = true;
			string reason;
			using (RootPin rootPin = TryPin(path, out reason))
			{
				if (rootPin == null)
				{
					log($"rm {path}: не трогаю ({reason})");
					return false;
				}
				EnumerationOptions enumerationOptions = new EnumerationOptions
				{
					RecurseSubdirectories = false,
					AttributesToSkip = FileAttributes.None,
					IgnoreInaccessible = false,
					ReturnSpecialDirectories = false
				};
				List<FileSystemInfo> list;
				try
				{
					list = new DirectoryInfo(rootPin.Path).EnumerateFileSystemInfos("*", enumerationOptions).ToList();
				}
				catch (Exception ex)
				{
					log("rm " + path + ": перечисление - " + ex.Message);
					return false;
				}
				foreach (FileSystemInfo item in list)
				{
					flag &= DeleteEntryNoFollow(item.FullName, item.Attributes, log, onLockedFile, depth + 1);
				}
			}
			if (!flag)
			{
				return false;
			}
			try
			{
				FileAttributes attributes = File.GetAttributes(path);
				if ((attributes & FileAttributes.ReparsePoint) == 0 && (attributes & FileAttributes.ReadOnly) != 0)
				{
					File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
				}
			}
			catch
			{
			}
			Directory.Delete(path, recursive: false);
			return true;
		}
		catch (FileNotFoundException)
		{
			return true;
		}
		catch (DirectoryNotFoundException)
		{
			return true;
		}
		catch (Exception ex4)
		{
			log("rm " + path + ": " + ex4.Message);
			return false;
		}
	}

	private static bool DeleteFileNoFollow(string path, Action<string> log, Action<string>? onLockedFile)
	{
		try
		{
			File.Delete(path);
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			try
			{
				if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
				{
					File.SetAttributes(path, FileAttributes.Normal);
					File.Delete(path);
					return true;
				}
			}
			catch
			{
			}
		}
		catch (FileNotFoundException)
		{
			return true;
		}
		catch (DirectoryNotFoundException)
		{
			return true;
		}
		catch (IOException)
		{
		}
		if (onLockedFile == null)
		{
			log("rm " + path + ": не удалился");
			return false;
		}
		try
		{
			onLockedFile(path);
		}
		catch (Exception ex5)
		{
			log("rm " + path + ": " + ex5.Message);
		}
		return !File.Exists(path);
	}

	private static string? FinalPath(SafeFileHandle h)
	{
		char[] array = new char[1024];
		uint finalPathNameByHandleW = GetFinalPathNameByHandleW(h, array, (uint)array.Length, 0u);
		if (finalPathNameByHandleW == 0)
		{
			return null;
		}
		if (finalPathNameByHandleW >= array.Length)
		{
			array = new char[finalPathNameByHandleW + 1];
			finalPathNameByHandleW = GetFinalPathNameByHandleW(h, array, (uint)array.Length, 0u);
			if (finalPathNameByHandleW == 0 || finalPathNameByHandleW >= array.Length)
			{
				return null;
			}
		}
		string text = new string(array, 0, (int)finalPathNameByHandleW);
		if (text.StartsWith("\\\\?\\UNC\\", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (text.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			text = text.Substring(4);
		}
		return text.TrimEnd(Path.DirectorySeparatorChar);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string lpFileName, uint dwDesiredAccess, FileShare dwShareMode, nint lpSecurityAttributes, FileMode dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetFinalPathNameByHandleW(SafeFileHandle hFile, [Out] char[] lpszFilePath, uint cchFilePath, uint dwFlags);
}
