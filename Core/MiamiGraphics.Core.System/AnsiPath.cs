using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.System;

public static class AnsiPath
{
	private static readonly object _lock = new object();

	private static bool _swept;

	private static readonly HashSet<string> _logged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private const uint CpUtf8 = 65001u;

	private const uint CpGb18030 = 54936u;

	private const uint WcNoBestFitChars = 1024u;

	private const uint IoReparseTagMountPoint = 2684354563u;

	private const uint FsctlSetReparsePoint = 589988u;

	private const uint GenericWrite = 1073741824u;

	private const uint OpenExisting = 3u;

	private const uint FileFlagBackupSemantics = 33554432u;

	private const uint FileFlagOpenReparsePoint = 2097152u;

	internal static uint? AcpForTests { get; set; }

	internal static object ProtectLock => _lock;

	internal static string? JunctionRootForTests { get; set; }

	internal static bool NoShortNamesForTests { get; set; }

	internal static string JunctionRoot => JunctionRootForTests ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiamiGraphics", "jlink");

	public static string ForArg(string arg)
	{
		return ForPath(arg, 1);
	}

	public static string ForDllDir(string dir)
	{
		return ForPath(dir, 0, allowShort: false);
	}

	public static string ForExe(string exe)
	{
		string fileName = Path.GetFileName(exe);
		if (!fileName.Equals("java.exe", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase))
		{
			return exe;
		}
		return ForPath(exe, 2, allowShort: false);
	}

	public static bool IsSafe(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return true;
		}
		bool flag = true;
		for (int i = 0; i < s.Length; i++)
		{
			if (s[i] >= '\u0080')
			{
				flag = false;
				break;
			}
		}
		if (flag || !OperatingSystem.IsWindows())
		{
			return true;
		}
		try
		{
			uint num = Acp();
			if (num == 65001 || num == 54936)
			{
				return false;
			}
			int usedDefaultChar;
			return WideCharToMultiByte(num, 1024u, s, s.Length, null, 0, IntPtr.Zero, out usedDefaultChar) > 0 && usedDefaultChar == 0;
		}
		catch
		{
			return false;
		}
	}

	private static uint Acp()
	{
		return AcpForTests ?? GetACP();
	}

	private static string ForPath(string arg, int levelsUp, bool allowShort = true)
	{
		if (IsSafe(arg) || !OperatingSystem.IsWindows())
		{
			return arg;
		}
		try
		{
			if (!Path.IsPathFullyQualified(arg))
			{
				return arg;
			}
			string fullPath = Path.GetFullPath(arg);
			string text = ((NoShortNamesForTests || !allowShort) ? null : ShortPath(fullPath));
			if (text != null && IsSafe(text))
			{
				return text;
			}
			string text2 = ViaJunction(fullPath, levelsUp);
			if (text2 != null)
			{
				return text2;
			}
			Log($"путь не перевести в ANSI ({Acp()}), передаю как есть: {fullPath}");
		}
		catch (Exception ex)
		{
			Log($"путь не переведён ({ex.GetType().Name}: {ex.Message}): {arg}");
		}
		return arg;
	}

	internal static string? ShortPath(string full)
	{
		string text = full;
		string text2 = "";
		while (!File.Exists(text) && !Directory.Exists(text))
		{
			string directoryName = Path.GetDirectoryName(text);
			if (string.IsNullOrEmpty(directoryName))
			{
				return null;
			}
			string fileName = Path.GetFileName(text);
			text2 = ((text2.Length == 0) ? fileName : (fileName + Path.DirectorySeparatorChar + text2));
			text = directoryName;
		}
		char[] array = new char[1024];
		uint shortPathNameW = GetShortPathNameW(text, array, (uint)array.Length);
		if (shortPathNameW == 0 || shortPathNameW >= array.Length)
		{
			return null;
		}
		string text3 = new string(array, 0, (int)shortPathNameW);
		if (text2.Length != 0)
		{
			return Path.Combine(text3, text2);
		}
		return text3;
	}

	private static string? ViaJunction(string full, int levelsUp)
	{
		string pathRoot = Path.GetPathRoot(full);
		if (string.IsNullOrEmpty(pathRoot) || pathRoot.Length != 3 || pathRoot[1] != ':')
		{
			return null;
		}
		string text = full;
		string text2 = "";
		for (int i = 0; i < levelsUp || !Directory.Exists(text); i++)
		{
			string directoryName = Path.GetDirectoryName(text);
			if (string.IsNullOrEmpty(directoryName) || directoryName.Length <= pathRoot.Length)
			{
				return null;
			}
			string fileName = Path.GetFileName(text);
			text2 = ((text2.Length == 0) ? fileName : (fileName + Path.DirectorySeparatorChar + text2));
			text = directoryName;
		}
		if (!IsSafe(text2))
		{
			return null;
		}
		string text3 = EnsureJunction(text);
		if (text3 != null)
		{
			if (text2.Length != 0)
			{
				return Path.Combine(text3, text2);
			}
			return text3;
		}
		return null;
	}

	private static string? EnsureJunction(string target)
	{
		lock (_lock)
		{
			string junctionRoot = JunctionRoot;
			if (!IsSafe(junctionRoot))
			{
				Log("папка junction'ов сама не в ANSI: " + junctionRoot);
				return null;
			}
			string directoryName = Path.GetDirectoryName(junctionRoot);
			if (Environment.IsPrivilegedProcess && JunctionRootForTests == null)
			{
				string error = null;
				string error2 = null;
				if (!ProtectedFolder.IsProtected(directoryName))
				{
					ProtectedFolder.TryProtect(directoryName, out error);
				}
				if (!ProtectedFolder.IsProtected(junctionRoot))
				{
					ProtectedFolder.TryProtect(junctionRoot, out error2);
				}
				if (!ProtectedFolder.IsProtected(directoryName) || !ProtectedFolder.IsProtected(junctionRoot))
				{
					Log("папка junction'ов не заперта (" + (error ?? error2 ?? "?") + "): " + junctionRoot);
					return null;
				}
			}
			else
			{
				Directory.CreateDirectory(junctionRoot);
			}
			if (IsLink(new DirectoryInfo(junctionRoot)))
			{
				Log("папка junction'ов - сама ссылка: " + junctionRoot);
				return null;
			}
			if (!_swept)
			{
				_swept = true;
				SweepDangling(junctionRoot);
			}
			string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(target).ToUpperInvariant())));
			string text2 = Path.Combine(junctionRoot, text.Substring(0, 16).ToLowerInvariant());
			DirectoryInfo directoryInfo = new DirectoryInfo(text2);
			if (directoryInfo.Exists)
			{
				if (IsLink(directoryInfo) && SameTarget(directoryInfo, target))
				{
					return text2;
				}
				if (!IsLink(directoryInfo) && directoryInfo.GetFileSystemInfos().Length != 0)
				{
					Log("на месте junction лежит непустая папка: " + text2);
					return null;
				}
				Directory.Delete(text2, recursive: false);
			}
			Directory.CreateDirectory(text2);
			try
			{
				SetJunction(text2, target);
			}
			catch
			{
				try
				{
					Directory.Delete(text2, recursive: false);
				}
				catch
				{
				}
				throw;
			}
			directoryInfo.Refresh();
			if (!IsLink(directoryInfo) || !SameTarget(directoryInfo, target))
			{
				Log("junction не встал: " + text2);
				return null;
			}
			Log("junction " + text2 + " -> " + target);
			return text2;
		}
	}

	private static void SweepDangling(string jroot)
	{
		try
		{
			DirectoryInfo[] directories = new DirectoryInfo(jroot).GetDirectories();
			foreach (DirectoryInfo directoryInfo in directories)
			{
				try
				{
					if (IsLink(directoryInfo))
					{
						string linkTarget = directoryInfo.LinkTarget;
						if (linkTarget == null || !Directory.Exists(Normalize(linkTarget)))
						{
							Directory.Delete(directoryInfo.FullName, recursive: false);
						}
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	private static bool IsLink(FileSystemInfo fsi)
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

	private static bool SameTarget(DirectoryInfo link, string target)
	{
		string linkTarget = link.LinkTarget;
		if (linkTarget != null)
		{
			return string.Equals(Normalize(linkTarget), Normalize(target), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static string Normalize(string p)
	{
		if (p.StartsWith("\\??\\", StringComparison.Ordinal))
		{
			string text = p;
			p = text.Substring(4, text.Length - 4);
		}
		return p.TrimEnd(Path.DirectorySeparatorChar);
	}

	private static void SetJunction(string link, string target)
	{
		byte[] bytes = Encoding.Unicode.GetBytes("\\??\\" + Normalize(target));
		byte[] bytes2 = Encoding.Unicode.GetBytes(Normalize(target));
		int num = bytes.Length + 2 + bytes2.Length + 2;
		int num2 = 8 + num;
		byte[] array = new byte[8 + num2];
		BitConverter.GetBytes(2684354563u).CopyTo(array, 0);
		BitConverter.GetBytes((ushort)num2).CopyTo(array, 4);
		BitConverter.GetBytes((ushort)0).CopyTo(array, 8);
		BitConverter.GetBytes((ushort)bytes.Length).CopyTo(array, 10);
		BitConverter.GetBytes((ushort)(bytes.Length + 2)).CopyTo(array, 12);
		BitConverter.GetBytes((ushort)bytes2.Length).CopyTo(array, 14);
		bytes.CopyTo(array, 16);
		bytes2.CopyTo(array, 16 + bytes.Length + 2);
		using SafeFileHandle safeFileHandle = CreateFileW(link, 1073741824u, 0u, IntPtr.Zero, 3u, 35651584u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			throw new IOException("CreateFile " + link, Marshal.GetHRForLastWin32Error());
		}
		if (!DeviceIoControl(safeFileHandle, 589988u, array, array.Length, IntPtr.Zero, 0, out var _, IntPtr.Zero))
		{
			throw new IOException("FSCTL_SET_REPARSE_POINT " + link, Marshal.GetHRForLastWin32Error());
		}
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
		Console.WriteLine("[ansi-path] " + msg);
	}

	[DllImport("kernel32.dll")]
	private static extern uint GetACP();

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern int WideCharToMultiByte(uint codePage, uint flags, [MarshalAs(UnmanagedType.LPWStr)] string wide, int cchWide, byte[]? multi, int cbMulti, nint defaultChar, out int usedDefaultChar);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetShortPathNameW(string longPath, [Out] char[] shortPath, uint cchBuffer);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, nint outBuf, int outSize, out int returned, nint overlapped);
}
