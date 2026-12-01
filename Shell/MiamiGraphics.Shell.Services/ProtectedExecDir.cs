using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using MiamiGraphics.Core.System;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Shell.Services;

internal static class ProtectedExecDir
{
	internal sealed class Hold : IDisposable
	{
		private SafeFileHandle? _parent;

		private SafeFileHandle? _dir;

		public string Path { get; }

		public string DirId { get; }

		public bool IsAlive
		{
			get
			{
				SafeFileHandle dir = _dir;
				if (dir != null && !dir.IsClosed)
				{
					return !dir.IsInvalid;
				}
				return false;
			}
		}

		private Hold(string path, string dirId, SafeFileHandle? parent, SafeFileHandle dir)
		{
			Path = path;
			DirId = dirId;
			_parent = parent;
			_dir = dir;
		}

		internal static Hold? Open(string full, out string why)
		{
			SafeFileHandle safeFileHandle = null;
			SafeFileHandle safeFileHandle2 = null;
			try
			{
				string directoryName = System.IO.Path.GetDirectoryName(full);
				if (!string.IsNullOrEmpty(directoryName) && !SafePath.IsFilesystemRoot(directoryName))
				{
					safeFileHandle = OpenDir(directoryName, out var info, out var error);
					if (safeFileHandle == null)
					{
						why = $"родительская папка не открылась (код {error})";
						return null;
					}
					if ((info.FileAttributes & 0x400) != 0)
					{
						why = "родительская папка - ссылка (junction/symlink)";
						return null;
					}
				}
				safeFileHandle2 = OpenDir(full, out var info2, out var error2);
				if (safeFileHandle2 == null)
				{
					why = $"папка не открылась (код {error2})";
					return null;
				}
				if ((info2.FileAttributes & 0x10) == 0)
				{
					why = "это не папка";
					return null;
				}
				if ((info2.FileAttributes & 0x400) != 0)
				{
					why = "папка - ссылка (junction/symlink)";
					return null;
				}
				if (_elevated.Value && !LeadsTo(safeFileHandle2, full, out string real))
				{
					why = "путь к папке проходит через ссылку (junction/symlink/subst), на деле ведёт в " + real;
					return null;
				}
				string dirId = $"{info2.VolumeSerialNumber:X8}-{info2.FileIndexHigh:X8}{info2.FileIndexLow:X8}";
				Hold result = new Hold(full, dirId, safeFileHandle, safeFileHandle2);
				safeFileHandle = null;
				safeFileHandle2 = null;
				why = "";
				return result;
			}
			finally
			{
				safeFileHandle?.Dispose();
				safeFileHandle2?.Dispose();
			}
		}

		public void Dispose()
		{
			_dir?.Dispose();
			_dir = null;
			_parent?.Dispose();
			_parent = null;
		}
	}

	internal sealed class Scratch : IDisposable
	{
		private readonly string _what;

		private Hold? _hold;

		public string Path { get; }

		internal Scratch(string path, string what, Hold hold)
		{
			Path = path;
			_what = what;
			_hold = hold;
		}

		public void Dispose()
		{
			if (_hold != null)
			{
				_hold.Dispose();
				_hold = null;
				Wipe(Path, _what + " (временная папка)");
			}
		}
	}

	private struct ByHandleFileInformation
	{
		public uint FileAttributes;

		public FILETIME CreationTime;

		public FILETIME LastAccessTime;

		public FILETIME LastWriteTime;

		public uint VolumeSerialNumber;

		public uint FileSizeHigh;

		public uint FileSizeLow;

		public uint NumberOfLinks;

		public uint FileIndexHigh;

		public uint FileIndexLow;
	}

	private const string MarkerName = ".mg-exec-dir";

	private const string MarkerHeader = "MiamiGraphics protected exec dir v1";

	private static readonly HashSet<string> _logged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly Lazy<bool> _elevated = new Lazy<bool>(DetectElevated);

	private static readonly SecurityIdentifier SidAdmins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

	private static readonly SecurityIdentifier SidSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

	private const uint FileListDirectory = 1u;

	private const uint FileReadAttributes = 128u;

	private const uint Synchronize = 1048576u;

	private const uint FileShareRead = 1u;

	private const uint FileShareWrite = 2u;

	private const uint OpenExisting = 3u;

	private const uint FileFlagBackupSemantics = 33554432u;

	private const uint FileFlagOpenReparsePoint = 2097152u;

	private const uint FileAttributeDirectory = 16u;

	private const uint FileAttributeReparsePoint = 1024u;

	public static bool Ensure(string dir, string what)
	{
		return IsTrusted(dir, what);
	}

	public static bool IsTrusted(string dir, string what)
	{
		string why;
		return IsTrusted(dir, what, out why);
	}

	public static bool IsTrusted(string dir, string what, out string why)
	{
		using Hold hold = HoldTrusted(dir, what, out why);
		return hold != null;
	}

	public static Hold? HoldTrusted(string dir, string what)
	{
		string why;
		return HoldTrusted(dir, what, out why);
	}

	public static Hold? HoldTrusted(string dir, string what, out string why)
	{
		why = "";
		string text;
		try
		{
			text = Normalize(dir);
		}
		catch (Exception ex)
		{
			why = "путь не разобран (" + ex.Message + ")";
			WarnOnce(dir + "|path", $"{what}: путь не разобран ({ex.Message}): {dir}");
			return null;
		}
		if (!Directory.Exists(text))
		{
			why = "папки нет";
			return null;
		}
		Hold hold = null;
		try
		{
			hold = Hold.Open(text, out why);
			if (hold == null)
			{
				WarnOnce(text + "|" + why, $"{what}: из папки не запускаю - {why}: {text}");
				return null;
			}
			if (!_elevated.Value)
			{
				InfoOnce("nonadmin", "лаунчер без прав администратора - защита папок с инструментами не нужна и не ставится");
				Hold result = hold;
				hold = null;
				return result;
			}
			ElevatedFolders.ProtectResult protectResult = ElevatedFolders.CheckForExec(text);
			if (!protectResult.SafeToExecute)
			{
				why = "её не запирал лаунчер (" + protectResult.Error + ")";
				WarnOnce(text + "|acl|" + protectResult.Error, $"{what}: из папки не запускаю - её не запирал лаунчер ({protectResult.Error}); нужна переустановка: {text}");
				return null;
			}
			if (!MarkerMatches(text, hold.DirId, out why))
			{
				WarnOnce(text + "|marker|" + why, $"{what}: из папки не запускаю - {why}; нужна переустановка: {text}");
				return null;
			}
			Hold result2 = hold;
			hold = null;
			why = "";
			return result2;
		}
		catch (Exception ex2)
		{
			why = $"проверка папки упала ({ex2.GetType().Name}: {ex2.Message})";
			WarnOnce(text + "|ex|" + ex2.GetType().Name, $"{what}: проверка папки упала ({ex2.GetType().Name}: {ex2.Message}): {text}");
			return null;
		}
		finally
		{
			hold?.Dispose();
		}
	}

	public static Hold? CreateFresh(string dir, string what)
	{
		return CreateFreshCore(dir, what, writeMarker: true);
	}

	public static bool PrepareFresh(string dir, string what)
	{
		using Hold hold = CreateFresh(dir, what);
		return hold != null;
	}

	public static bool FinishFresh(Hold hold, string what)
	{
		string why;
		return FinishFresh(hold, what, out why);
	}

	public static bool FinishFresh(Hold hold, string what, out string why)
	{
		why = "";
		if (!_elevated.Value)
		{
			return true;
		}
		string path = hold.Path;
		try
		{
			if (!hold.IsAlive)
			{
				why = "проверка без держателя папки";
				SessionLog.Warn("protect", what + ": проверка распакованного без держателя папки - отказ: " + path);
				return false;
			}
			if (!MarkerMatches(path, hold.DirId, out string why2))
			{
				why = "в папке не наша метка (" + why2 + ")";
				SessionLog.Warn("protect", $"{what}: после распаковки в папке не наша метка ({why2}) - отказ: {path}");
				return false;
			}
			ElevatedFolders.ProtectResult protectResult = ElevatedFolders.CheckForExec(path);
			if (protectResult.SafeToExecute)
			{
				return true;
			}
			if (!ProtectedFolder.TryProtect(path, out string error))
			{
				why = $"распакованное не удалось привести к защите ({error}; до того: {protectResult.Error})";
				SessionLog.Warn("protect", $"{what}: распакованное не удалось привести к защите ({error}): {path}");
				return false;
			}
			protectResult = ElevatedFolders.CheckForExec(path);
			if (protectResult.SafeToExecute)
			{
				return true;
			}
			why = "папка не прошла проверку (" + protectResult.Error + ")";
			SessionLog.Warn("protect", $"{what}: после распаковки папка не прошла проверку ({protectResult.Error}): {path}");
			return false;
		}
		catch (Exception ex)
		{
			why = $"проверка упала ({ex.GetType().Name}: {ex.Message})";
			SessionLog.Warn("protect", $"{what}: проверка распакованного упала ({ex.Message}): {path}");
			return false;
		}
	}

	public static Scratch? CreateScratch(string what)
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics");
		SweepStaleScratch(text);
		string text2 = Path.Combine(text, ".scratch-" + Guid.NewGuid().ToString("N"));
		Hold hold = CreateFreshCore(text2, what, writeMarker: false);
		if (hold != null)
		{
			return new Scratch(text2, what, hold);
		}
		return null;
	}

	public static int ExtractZip(ZipArchive archive, string targetDir, string? rootPrefix, CancellationToken ct)
	{
		string text = Normalize(targetDir) + Path.DirectorySeparatorChar;
		string text2 = (string.IsNullOrEmpty(rootPrefix) ? null : rootPrefix.Replace('\\', '/'));
		int num = 0;
		foreach (ZipArchiveEntry entry in archive.Entries)
		{
			ct.ThrowIfCancellationRequested();
			string text3 = entry.FullName.Replace('\\', '/');
			if (text2 != null)
			{
				if (!text3.StartsWith(text2, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string text4 = text3;
				int length = text2.Length;
				text3 = text4.Substring(length, text4.Length - length);
			}
			if (text3.Length == 0)
			{
				continue;
			}
			if (text3.IndexOf(':') >= 0)
			{
				throw new InvalidDataException("invalid entry name in archive: " + entry.FullName);
			}
			string fullPath = Path.GetFullPath(Path.Combine(text, text3.Replace('/', Path.DirectorySeparatorChar)));
			if (!fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException("archive entry escapes target folder: " + entry.FullName);
			}
			if (!string.Equals(Path.GetFileName(fullPath), ".mg-exec-dir", StringComparison.OrdinalIgnoreCase) || !string.Equals(Path.GetDirectoryName(fullPath) + Path.DirectorySeparatorChar, text, StringComparison.OrdinalIgnoreCase))
			{
				if (text3.EndsWith('/'))
				{
					Directory.CreateDirectory(fullPath);
					continue;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
				entry.ExtractToFile(fullPath, overwrite: true);
				num++;
			}
		}
		return num;
	}

	public static string? FindRootPrefix(ZipArchive archive, string markerRelative)
	{
		string text = markerRelative.Replace('\\', '/').TrimStart('/');
		string text2 = null;
		foreach (ZipArchiveEntry entry in archive.Entries)
		{
			string text3 = entry.FullName.Replace('\\', '/');
			if (text3.EndsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				string text4 = text3;
				int length = text.Length;
				string text5 = text4.Substring(0, text4.Length - length);
				if ((text5.Length <= 0 || text5.EndsWith('/')) && (text2 == null || text5.Length < text2.Length))
				{
					text2 = text5;
				}
			}
		}
		return text2;
	}

	public static bool Wipe(string dir, string what)
	{
		string text;
		try
		{
			text = Normalize(dir);
		}
		catch (Exception ex)
		{
			SessionLog.Warn("protect", $"{what}: путь не разобран ({ex.Message}): {dir}");
			return false;
		}
		Exception ex2 = null;
		for (int i = 0; i < 5; i++)
		{
			SafeFileHandle safeFileHandle = null;
			try
			{
				if (_elevated.Value)
				{
					string directoryName = Path.GetDirectoryName(text);
					if (string.IsNullOrEmpty(directoryName) || SafePath.IsFilesystemRoot(directoryName))
					{
						SessionLog.Warn("protect", what + ": папку в корне диска от администратора не стираю: " + text);
						return false;
					}
					if (!Directory.Exists(directoryName))
					{
						return true;
					}
					safeFileHandle = OpenDir(directoryName, out var info, out var error);
					if (safeFileHandle == null)
					{
						throw new IOException($"could not open parent folder (error {error}): {directoryName}");
					}
					string real = "?";
					if ((info.FileAttributes & 0x400) != 0 || !LeadsTo(safeFileHandle, directoryName, out real))
					{
						SessionLog.Warn("protect", $"{what}: путь к папке проходит через ссылку (junction/symlink/subst), на деле ведёт в {real} - от администратора не стираю: {text}");
						return false;
					}
				}
				DirectoryInfo directoryInfo = new DirectoryInfo(text);
				if (!directoryInfo.Exists)
				{
					if (File.Exists(text))
					{
						File.Delete(text);
					}
					return true;
				}
				if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					Directory.Delete(text, recursive: false);
					continue;
				}
				if (!_elevated.Value)
				{
					ClearReadOnly(directoryInfo);
					Directory.Delete(text, recursive: true);
					return true;
				}
				string why;
				bool flag;
				string problem;
				using (Hold hold = Hold.Open(text, out why))
				{
					if (hold == null)
					{
						throw new IOException(why);
					}
					flag = ProtectedFolder.IsProtectedDeep(text, out problem);
					if (flag)
					{
						ClearReadOnly(directoryInfo);
						DeleteContents(directoryInfo);
					}
				}
				if (!flag)
				{
					return MoveAside(text, what, problem);
				}
				Directory.Delete(text, recursive: false);
				return true;
			}
			catch (Exception ex3)
			{
				ex2 = ex3;
				Thread.Sleep(300);
			}
			finally
			{
				safeFileHandle?.Dispose();
			}
		}
		SessionLog.Warn("protect", $"{what}: старую папку не удалить ({ex2?.GetType().Name}: {ex2?.Message}): {text}");
		return false;
	}

	private static void DeleteContents(DirectoryInfo root)
	{
		FileSystemInfo[] fileSystemInfos = root.GetFileSystemInfos();
		foreach (FileSystemInfo fileSystemInfo in fileSystemInfos)
		{
			FileAttributes attributes = fileSystemInfo.Attributes;
			if ((attributes & FileAttributes.Directory) != 0)
			{
				Directory.Delete(fileSystemInfo.FullName, (attributes & FileAttributes.ReparsePoint) == 0);
			}
			else
			{
				File.Delete(fileSystemInfo.FullName);
			}
		}
	}

	private static bool MoveAside(string full, string what, string? problem)
	{
		string text = full + ".untrusted-" + Guid.NewGuid().ToString("N").Substring(0, 8);
		try
		{
			Directory.Move(full, text);
			SessionLog.Warn("protect", $"{what}: папку запирал не лаунчер ({problem}) - от администратора её не удаляю, отодвинул в {text}");
			return true;
		}
		catch (Exception ex)
		{
			SessionLog.Warn("protect", $"{what}: папку запирал не лаунчер ({problem}), отодвинуть её не вышло ({ex.GetType().Name}: {ex.Message}): {full}");
			return false;
		}
	}

	private static Hold? CreateFreshCore(string dir, string what, bool writeMarker)
	{
		string text;
		try
		{
			text = Normalize(dir);
		}
		catch (Exception ex)
		{
			SessionLog.Warn("protect", $"{what}: путь не разобран ({ex.Message}): {dir}");
			return null;
		}
		string directoryName = Path.GetDirectoryName(text);
		if (string.IsNullOrEmpty(directoryName) || SafePath.IsFilesystemRoot(text))
		{
			SessionLog.Warn("protect", what + ": папку в корне диска не создаю: " + text);
			return null;
		}
		try
		{
			Directory.CreateDirectory(directoryName);
			ByHandleFileInformation info;
			int error;
			using SafeFileHandle safeFileHandle = OpenDir(directoryName, out info, out error);
			if (safeFileHandle == null)
			{
				SessionLog.Warn("protect", $"{what}: родительская папка не открылась (код {error}): {directoryName}");
				return null;
			}
			if ((info.FileAttributes & 0x400) != 0)
			{
				SessionLog.Warn("protect", what + ": родительская папка - ссылка (junction/symlink), туда не распаковываю: " + directoryName);
				return null;
			}
			if (_elevated.Value && !LeadsTo(safeFileHandle, directoryName, out string real))
			{
				SessionLog.Warn("protect", $"{what}: путь к родительской папке проходит через ссылку (junction/symlink/subst), на деле ведёт в {real} - туда не распаковываю: {directoryName}");
				return null;
			}
			for (int i = 0; i < 3; i++)
			{
				if (!Wipe(text, what))
				{
					return null;
				}
				if (!_elevated.Value)
				{
					InfoOnce("nonadmin", "лаунчер без прав администратора - защита папок с инструментами не нужна и не ставится");
					Directory.CreateDirectory(text);
					Hold? hold = Hold.Open(text, out string why);
					if (hold == null)
					{
						SessionLog.Warn("protect", $"{what}: папка не открылась - {why}: {text}");
					}
					return hold;
				}
				try
				{
					ProtectedFolder.CreateLocked(text);
				}
				catch (Exception ex2) when (Directory.Exists(text) && i < 2)
				{
					SessionLog.Warn("protect", $"{what}: на месте новой папки уже оказалась чужая ({ex2.Message}) - сношу и создаю заново: {text}");
					continue;
				}
				Hold hold2 = Hold.Open(text, out string why2);
				if (hold2 == null)
				{
					SessionLog.Warn("protect", $"{what}: новая папка не открылась - {why2}: {text}");
					return null;
				}
				if (!ProtectedFolder.IsProtected(text) || Directory.EnumerateFileSystemEntries(text).Any())
				{
					hold2.Dispose();
					if (i >= 2)
					{
						SessionLog.Warn("protect", what + ": новую папку подменили до распаковки: " + text);
						return null;
					}
					continue;
				}
				if (writeMarker)
				{
					try
					{
						WriteMarker(text, hold2.DirId);
					}
					catch
					{
						hold2.Dispose();
						throw;
					}
				}
				return hold2;
			}
			SessionLog.Warn("protect", what + ": запертую папку создать не вышло: " + text);
			return null;
		}
		catch (Exception ex3)
		{
			SessionLog.Warn("protect", $"{what}: запертую папку под распаковку создать не вышло ({ex3.GetType().Name}: {ex3.Message}): {text}");
			return null;
		}
	}

	private static void WriteMarker(string dir, string dirId)
	{
		string text = Path.Combine(dir, ".mg-exec-dir");
		byte[] bytes = Encoding.UTF8.GetBytes($"{"MiamiGraphics protected exec dir v1"}\n{dirId}\n{DateTime.UtcNow:O}\n");
		using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
		{
			fileStream.Write(bytes, 0, bytes.Length);
		}
		FileSecurity fileSecurity = new FileSecurity();
		fileSecurity.SetOwner(SidAdmins);
		new FileInfo(text).SetAccessControl(fileSecurity);
	}

	private static bool MarkerMatches(string dir, string dirId, out string why)
	{
		FileInfo fileInfo = new FileInfo(Path.Combine(dir, ".mg-exec-dir"));
		if (!fileInfo.Exists)
		{
			why = "нет метки лаунчера (папку ставил не он или версия до 25.10.2026)";
			return false;
		}
		if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
		{
			why = "метка лаунчера - ссылка";
			return false;
		}
		if (fileInfo.Length > 4096)
		{
			why = "метка лаунчера испорчена";
			return false;
		}
		if (!(fileInfo.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier securityIdentifier) || (!securityIdentifier.Equals(SidAdmins) && !securityIdentifier.Equals(SidSystem)))
		{
			why = "метку создал не администратор";
			return false;
		}
		string text;
		using (FileStream stream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8);
			text = streamReader.ReadToEnd();
		}
		string[] array = text.Split('\n', StringSplitOptions.TrimEntries);
		if (array.Length < 2 || !string.Equals(array[0], "MiamiGraphics protected exec dir v1", StringComparison.Ordinal))
		{
			why = "метка лаунчера испорчена";
			return false;
		}
		if (!string.Equals(array[1], dirId, StringComparison.OrdinalIgnoreCase))
		{
			why = "метка от другой папки - папку подменили";
			return false;
		}
		why = "";
		return true;
	}

	private static void SweepStaleScratch(string root)
	{
		try
		{
			if (!Directory.Exists(root))
			{
				return;
			}
			foreach (DirectoryInfo item in new DirectoryInfo(root).EnumerateDirectories(".scratch-*"))
			{
				try
				{
					if (!(DateTime.UtcNow - item.CreationTimeUtc < TimeSpan.FromHours(6.0)) && !item.Name.Contains(".untrusted-", StringComparison.OrdinalIgnoreCase) && (!_elevated.Value || ProtectedFolder.IsProtected(item.FullName)))
					{
						Wipe(item.FullName, "scratch");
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

	private static void ClearReadOnly(DirectoryInfo root)
	{
		Stack<DirectoryInfo> stack = new Stack<DirectoryInfo>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			DirectoryInfo directoryInfo = stack.Pop();
			FileSystemInfo[] fileSystemInfos;
			try
			{
				fileSystemInfos = directoryInfo.GetFileSystemInfos();
			}
			catch
			{
				continue;
			}
			FileSystemInfo[] array = fileSystemInfos;
			foreach (FileSystemInfo fileSystemInfo in array)
			{
				try
				{
					FileAttributes attributes = fileSystemInfo.Attributes;
					if ((attributes & FileAttributes.ReparsePoint) == 0)
					{
						if (fileSystemInfo is DirectoryInfo item)
						{
							stack.Push(item);
						}
						else if ((attributes & FileAttributes.ReadOnly) != 0)
						{
							fileSystemInfo.Attributes = attributes & ~FileAttributes.ReadOnly;
						}
					}
				}
				catch
				{
				}
			}
		}
	}

	private static string Normalize(string dir)
	{
		return Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
	}

	private static bool DetectElevated()
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return true;
		}
	}

	private static void WarnOnce(string key, string message)
	{
		bool flag;
		lock (_logged)
		{
			flag = _logged.Add(key);
		}
		if (flag)
		{
			SessionLog.Warn("protect", message);
		}
	}

	private static void InfoOnce(string key, string message)
	{
		bool flag;
		lock (_logged)
		{
			flag = _logged.Add(key);
		}
		if (flag)
		{
			SessionLog.Info("protect", message);
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW", SetLastError = true)]
	private static extern SafeFileHandle CreateFileNative(string fileName, uint desiredAccess, uint shareMode, nint securityAttributes, uint creationDisposition, uint flagsAndAttributes, nint templateFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation info);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
	private static extern uint GetFinalPathNameByHandleNative(SafeFileHandle file, [Out] char[] path, uint cchPath, uint flags);

	private static bool LeadsTo(SafeFileHandle h, string expected, out string real)
	{
		real = "?";
		char[] array = new char[1024];
		uint finalPathNameByHandleNative = GetFinalPathNameByHandleNative(h, array, (uint)array.Length, 0u);
		if (finalPathNameByHandleNative >= array.Length)
		{
			array = new char[finalPathNameByHandleNative + 1];
			finalPathNameByHandleNative = GetFinalPathNameByHandleNative(h, array, (uint)array.Length, 0u);
		}
		if (finalPathNameByHandleNative == 0 || finalPathNameByHandleNative >= array.Length)
		{
			return false;
		}
		string text = new string(array, 0, (int)finalPathNameByHandleNative);
		if (text.StartsWith("\\\\?\\UNC\\", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			text = "\\\\" + text2.Substring(8, text2.Length - 8);
		}
		else if (text.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(4, text2.Length - 4);
		}
		real = text.TrimEnd('\\');
		if (string.Equals(real, expected.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (expected.IndexOf('~') < 0)
		{
			return false;
		}
		char[] array2 = new char[1024];
		uint longPathNameNative = GetLongPathNameNative(expected, array2, (uint)array2.Length);
		if (longPathNameNative == 0 || longPathNameNative >= array2.Length)
		{
			return false;
		}
		return string.Equals(real, new string(array2, 0, (int)longPathNameNative).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetLongPathNameW", SetLastError = true)]
	private static extern uint GetLongPathNameNative(string shortPath, [Out] char[] longPath, uint cchBuffer);

	private static SafeFileHandle? OpenDir(string path, out ByHandleFileInformation info, out int error)
	{
		info = default;
		SafeFileHandle safeFileHandle = CreateFileNative(path, 1048705u, 3u, IntPtr.Zero, 3u, 35651584u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			error = Marshal.GetLastWin32Error();
			safeFileHandle.Dispose();
			return null;
		}
		if (!GetFileInformationByHandle(safeFileHandle, out info))
		{
			error = Marshal.GetLastWin32Error();
			safeFileHandle.Dispose();
			return null;
		}
		error = 0;
		return safeFileHandle;
	}
}
