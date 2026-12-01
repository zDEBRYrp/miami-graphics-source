using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MiamiGraphics.Core.HotSwap;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Injector;

public static class ArchiveFixer
{
	private sealed class CoreFirstScope(bool prev) : IDisposable
	{
		public void Dispose()
		{
			_coreFirst.Value = prev;
		}
	}

	private static string? _cachedExePath;

	private static readonly object FixLock = new object();

	private static readonly AsyncLocal<bool> _coreFirst = new AsyncLocal<bool>();

	internal const string ExeDoneMarker = "Done. Modified packfile";

	internal const string CmdArguments = "/d /v:off /c \"\"%MG_AF_EXE%\" \"%MG_AF_RPF%\" < NUL\"";

	private static int _running;

	internal static bool LegacyExeForTests { get; set; }

	public static bool Running => Volatile.Read(in _running) > 0;

	public static string ResolveExePath()
	{
		return _cachedExePath ?? (_cachedExePath = ResolveArchiveFixPath());
	}

	public static bool Fix(string rpfPath, string logicalName)
	{
		if (string.Equals(Path.GetFileName(rpfPath), logicalName, StringComparison.OrdinalIgnoreCase))
		{
			return Fix(rpfPath);
		}
		RpfUndoLog.ThrowIfJournaled(rpfPath);
		string text = Path.Combine(Path.GetTempPath(), "mg_afix_" + Guid.NewGuid().ToString("N"));
		string text2 = SafePath.ResolveLeafInside(text, logicalName, Loc.T("misc.patchNestedRpfName"));
		Directory.CreateDirectory(text);
		try
		{
			File.Copy(rpfPath, text2, overwrite: true);
			bool flag = Fix(text2);
			if (flag)
			{
				File.Copy(text2, rpfPath, overwrite: true);
			}
			return flag;
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static void FixOrThrow(string rpfPath, string? logicalName = null)
	{
		if (!((logicalName == null) ? Fix(rpfPath) : Fix(rpfPath, logicalName)))
		{
			throw new InvalidOperationException(Loc.T("error.archiveFixFailed", ("file", logicalName ?? Path.GetFileName(rpfPath))));
		}
	}

	public static bool Fix(string rpfPath)
	{
		string text = UpdatePair.TakePendingSeal(rpfPath);
		if (text != null)
		{
			Console.WriteLine("[ArchiveFix] " + Path.GetFileName(text) + ": печать вместе с " + Path.GetFileName(rpfPath));
			if (!PatchCustomizationSupport.FixLiveArchiveChecksums(text, Array.Empty<string>()))
			{
				UpdatePair.ReturnPendingSeal(text);
				return false;
			}
			Update2CleanCopy.AfterWrite(text);
		}
		string text2 = ResolveExePath();
		string directoryName = Path.GetDirectoryName(text2);
		RpfUndoLog.SaveHeaderBeforeSeal(rpfPath);
		if (!LegacyExeForTests)
		{
			return SealWithoutExe(rpfPath, directoryName);
		}
		if (_coreFirst.Value && TrySealCore(rpfPath, directoryName))
		{
			return true;
		}
		CoreSealShadow.Ticket t = CoreSealShadow.Before(rpfPath, Path.GetDirectoryName(text2));
		bool flag;
		string via;
		long elapsedMilliseconds;
		try
		{
			lock (FixLock)
			{
				Stopwatch stopwatch = Stopwatch.StartNew();
				flag = FixLocked(text2, rpfPath, out via);
				elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
			}
		}
		catch
		{
			CoreSealShadow.Abandon(t);
			throw;
		}
		CoreSealShadow.After(t, rpfPath, flag, via, elapsedMilliseconds);
		return flag;
	}

	private static bool SealWithoutExe(string rpfPath, string keysDir)
	{
		if (!File.Exists(rpfPath))
		{
			Console.WriteLine("[ArchiveFix] " + Path.GetFileName(rpfPath) + ": файла нет - печатать нечего");
			return false;
		}
		if (!IsOpenRoot(rpfPath))
		{
			if (!IsRpf7(rpfPath))
			{
				Console.WriteLine("[ArchiveFix] " + Path.GetFileName(rpfPath) + ": не архив RPF7 - не запечатан");
				return false;
			}
			Console.WriteLine("[ArchiveFix] " + Path.GetFileName(rpfPath) + ": шапка не OPEN - архив оставлен как есть");
			return true;
		}
		lock (FixLock)
		{
			if (TrySealCore(rpfPath, keysDir))
			{
				return true;
			}
			return SealInProcess(keysDir, rpfPath);
		}
	}

	public static IDisposable PreferCoreSeal()
	{
		bool value = _coreFirst.Value;
		_coreFirst.Value = true;
		return new CoreFirstScope(value);
	}

	private static bool TrySealCore(string rpfPath, string keysDir)
	{
		if (CoreSealShadowSwitch.DisabledReason() != null)
		{
			return false;
		}
		if (!IsOpenRoot(rpfPath) || !NgHeaderSealer.KeysAvailable(keysDir))
		{
			return false;
		}
		MgCore core = CoreReduxDll.Load().Core;
		if (core == null)
		{
			return false;
		}
		long length;
		byte[] array2;
		try
		{
			using FileStream fileStream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			length = fileStream.Length;
			byte[] array = new byte[16];
			fileStream.ReadExactly(array);
			long num = 16 + (long)BitConverter.ToUInt32(array, 4) * 16L + BitConverter.ToUInt32(array, 8);
			if (num > length || num > 67108864)
			{
				return false;
			}
			array2 = new byte[num];
			fileStream.Position = 0L;
			fileStream.ReadExactly(array2);
		}
		catch
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text;
		try
		{
			MgCoreResult result = core.RpfSeal(rpfPath, keysDir).GetAwaiter().GetResult();
			object obj2;
			if (result.Ok)
			{
				if (!IsOpenRoot(rpfPath))
				{
					RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(rpfPath);
					obj2 = (((object)rpfCheck != null && !rpfCheck.GameCanRead) ? ("оглавление не читается: " + rpfCheck.Detail) : null);
				}
				else
				{
					obj2 = "шапка осталась OPEN";
				}
			}
			else
			{
				obj2 = (result.Error?.Key ?? $"code_{result.Code}") + " " + result.Error?.Message;
			}
			text = (string)obj2;
		}
		catch (Exception ex)
		{
			text = ex.GetType().Name + ": " + ex.Message;
		}
		if (text == null)
		{
			Console.WriteLine($"[ArchiveFix] {Path.GetFileName(rpfPath)}: запечатано ядром за {stopwatch.ElapsedMilliseconds} мс");
			return true;
		}
		try
		{
			using FileStream fileStream2 = new FileStream(rpfPath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
			fileStream2.Write(array2);
			if (fileStream2.Length != length)
			{
				fileStream2.SetLength(length);
			}
		}
		catch (Exception ex2)
		{
			Console.WriteLine($"[ArchiveFix] {Path.GetFileName(rpfPath)}: ядро не запечатало ({text}), вернуть шапку не вышло: {ex2.Message}");
			return false;
		}
		Console.WriteLine($"[ArchiveFix] {Path.GetFileName(rpfPath)}: ядро не запечатало ({text}), печатает встроенная перешифровка (NgHeaderSealer)");
		return false;
	}

	private static bool FixLocked(string exe, string rpfPath, out string via)
	{
		via = "exe";
		bool flag = false;
		bool wroteArchive = false;
		if (File.Exists(exe) && !ElevatedFolders.IsTrustedToolPath(exe, out string reason))
		{
			Console.WriteLine($"[ArchiveFix] {exe} не запускаю: {reason}. Перешифровываю встроенным способом.");
		}
		else
		{
			flag = RunExe(exe, rpfPath, out wroteArchive);
		}
		if (flag && IsOpenRoot(rpfPath))
		{
			Console.WriteLine("[ArchiveFix] " + Path.GetFileName(rpfPath) + ": exe отчитался успехом, но шапка осталась OPEN");
			flag = false;
		}
		if ((!flag & wroteArchive) && !IsOpenRoot(rpfPath))
		{
			RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(rpfPath);
			Console.WriteLine("[ArchiveFix] " + Path.GetFileName(rpfPath) + ": код выхода не 0, но exe дописал архив - " + (rpfCheck.GameCanRead ? "оглавление читается, принято" : ("оглавление не читается (" + rpfCheck.Detail + ")")));
			flag = rpfCheck.GameCanRead;
		}
		if (flag)
		{
			return true;
		}
		via = "inproc";
		return SealInProcess(Path.GetDirectoryName(exe), rpfPath);
	}

	public static bool CanFix()
	{
		string path = ResolveExePath();
		if (!File.Exists(path))
		{
			return NgHeaderSealer.KeysAvailable(Path.GetDirectoryName(path));
		}
		return true;
	}

	private static bool SealInProcess(string keysDir, string rpfPath)
	{
		if (!IsOpenRoot(rpfPath))
		{
			Console.WriteLine("[ArchiveFix] встроенная перешифровка " + Path.GetFileName(rpfPath) + ": шапка не OPEN - перешифровывать нечего");
			return false;
		}
		if (!NgHeaderSealer.KeysAvailable(keysDir))
		{
			Console.WriteLine("[ArchiveFix] встроенная перешифровка недоступна: нет ключей в " + keysDir);
			return false;
		}
		try
		{
			bool flag = NgHeaderSealer.Seal(rpfPath, keysDir) && !IsOpenRoot(rpfPath);
			Console.WriteLine("[ArchiveFix] встроенная перешифровка " + Path.GetFileName(rpfPath) + ": " + (flag ? "OK" : "FAILED"));
			return flag;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[ArchiveFix] встроенная перешифровка {Path.GetFileName(rpfPath)}: {ex.GetType().Name}: {ex.Message}");
			return false;
		}
	}

	private static bool IsOpenRoot(string rpfPath)
	{
		return PatchCustomizationSupport.IsOpenRootRpf(rpfPath);
	}

	private static bool IsRpf7(string rpfPath)
	{
		try
		{
			using FileStream fileStream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			byte[] array = new byte[4];
			return fileStream.Read(array, 0, 4) == 4 && BitConverter.ToUInt32(array, 0) == 1380992567;
		}
		catch
		{
			return false;
		}
	}

	internal static ProcessStartInfo CreateStartInfo(string exe, string rpfPath)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo();
		processStartInfo.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
		processStartInfo.Arguments = "/d /v:off /c \"\"%MG_AF_EXE%\" \"%MG_AF_RPF%\" < NUL\"";
		processStartInfo.UseShellExecute = false;
		processStartInfo.CreateNoWindow = true;
		processStartInfo.RedirectStandardOutput = true;
		processStartInfo.RedirectStandardError = true;
		processStartInfo.WorkingDirectory = Path.GetDirectoryName(exe);
		processStartInfo.Environment["MG_AF_EXE"] = exe;
		processStartInfo.Environment["MG_AF_RPF"] = rpfPath;
		return processStartInfo;
	}

	internal static bool RunExe(string exe, string rpfPath, out bool wroteArchive)
	{
		Interlocked.Increment(ref _running);
		try
		{
			return RunExeCore(exe, rpfPath, out wroteArchive);
		}
		finally
		{
			Interlocked.Decrement(ref _running);
		}
	}

	private static bool RunExeCore(string exe, string rpfPath, out bool wroteArchive)
	{
		wroteArchive = false;
		if (!File.Exists(exe))
		{
			Console.WriteLine("[ArchiveFix] WARN: ArchiveFix.exe не найден (" + exe + ")");
			return false;
		}
		Console.WriteLine($"[ArchiveFix] Запуск исправления хешей: {Path.GetFileName(rpfPath)} (exe: {exe})");
		string directoryName = Path.GetDirectoryName(exe);
		ProcessStartInfo startInfo = CreateStartInfo(exe, rpfPath);
		try
		{
			using Process process = Process.Start(startInfo);
			if (process == null)
			{
				Console.WriteLine("[ArchiveFix] ERROR: Process.Start вернул null");
				return false;
			}
			StringBuilder output = new StringBuilder();
			process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					lock (output)
					{
						output.AppendLine(e.Data);
					}
				}
			};
			process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					lock (output)
					{
						output.AppendLine(e.Data);
					}
				}
			};
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			long num = 0L;
			try
			{
				num = new FileInfo(rpfPath).Length;
			}
			catch
			{
			}
			int num2 = (int)Math.Clamp(num / 5242880 * 1000, 60000L, 600000L);
			if (!process.WaitForExit(num2))
			{
				Console.WriteLine($"[ArchiveFix] ERROR: timeout {num2 / 1000}s ({num / 1048576} MB), killing");
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return false;
			}
			string text;
			lock (output)
			{
				text = output.ToString();
			}
			if ((text.IndexOf("cryptokey", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("0 cryptokeys", StringComparison.OrdinalIgnoreCase) >= 0) || text.IndexOf("Error loading crypto keys", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				Console.WriteLine("[ArchiveFix] ERROR: ключи не найдены рядом с exe (" + directoryName + "). RPF не пофикшен: " + Path.GetFileName(rpfPath));
				return false;
			}
			if (process.ExitCode != 0)
			{
				Console.WriteLine($"[ArchiveFix] ERROR: exit code {process.ExitCode}. Вывод: {text.Trim()}");
				wroteArchive = text.IndexOf("Done. Modified packfile", StringComparison.Ordinal) >= 0;
				return false;
			}
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine("[ArchiveFix] Успешно: " + Path.GetFileName(rpfPath));
			Console.ResetColor();
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[ArchiveFix] EXCEPTION: " + ex.GetType().Name + ": " + ex.Message);
			return false;
		}
	}

	private static string ResolveArchiveFixPath()
	{
		string[] array = new string[4]
		{
			Path.Combine("additionals", "keys", "ArchiveFix.exe"),
			Path.Combine("additionals", "Keys", "ArchiveFix.exe"),
			Path.Combine("additionals", "ArchiveFix.exe"),
			Path.Combine("Tools", "ArchiveFix.exe")
		};
		string[] array2 = array.Select((string r) => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, r)).ToArray();
		string[] array3 = array2;
		foreach (string text in array3)
		{
			if (File.Exists(text))
			{
				return text;
			}
		}
		if (ElevatedFolders.AllowDevLookups)
		{
			string text2 = AppDomain.CurrentDomain.BaseDirectory;
			for (int num2 = 0; num2 < 8; num2++)
			{
				if (string.IsNullOrEmpty(text2))
				{
					break;
				}
				if (SafePath.IsFilesystemRoot(text2))
				{
					break;
				}
				array3 = array;
				foreach (string path in array3)
				{
					string text3 = Path.Combine(text2, path);
					if (File.Exists(text3))
					{
						return text3;
					}
				}
				text2 = Path.GetDirectoryName(text2);
			}
		}
		string path2 = Path.Combine(ElevatedFolders.LocalDataRoot, "additionals");
		array3 = array;
		foreach (string text4 in array3)
		{
			if (text4.StartsWith("additionals" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			{
				string text5 = Path.Combine(path2, text4.Substring("additionals".Length + 1));
				if (File.Exists(text5))
				{
					return text5;
				}
			}
		}
		return array2[0];
	}
}
