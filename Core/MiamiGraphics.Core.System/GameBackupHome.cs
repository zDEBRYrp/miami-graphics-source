using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System;

public static class GameBackupHome
{
	internal sealed class AsyncGate
	{
		private sealed class Releaser : IDisposable
		{
			private SemaphoreSlim? _s;

			public Releaser(SemaphoreSlim s)
			{
				_s = s;
			}

			public void Dispose()
			{
				Interlocked.Exchange(ref _s, null)?.Release();
			}
		}

		private readonly SemaphoreSlim _sem = new SemaphoreSlim(1, 1);

		public async Task<IDisposable> LockAsync(CancellationToken ct = default(CancellationToken))
		{
			await _sem.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			return new Releaser(_sem);
		}
	}

	internal sealed class PointerState
	{
		public int Schema { get; set; } = 1;

		public string? GtaPath { get; set; }

		public bool Active { get; set; }

		public bool OptOut { get; set; }

		public string? Refusal { get; set; }

		public string? Detail { get; set; }

		public long NeedBytes { get; set; }

		public long FreeBytes { get; set; }

		public DateTime? CheckedAt { get; set; }

		public DateTime? ActivatedAt { get; set; }

		public string? ManifestMirror { get; set; }

		public Dictionary<string, BranchMark> Branches { get; set; } = new Dictionary<string, BranchMark>(StringComparer.Ordinal);
	}

	internal sealed class BranchMark
	{
		public string? Version { get; set; }

		public int Schema { get; set; }

		public DateTime At { get; set; }
	}

	public sealed record PointerInfo(string? GtaPath, bool Active, bool OptOut, string? Refusal, string? Detail, long NeedBytes, long FreeBytes);

	public const string FolderName = "miami-graphics";

	public const string BakSuffix = ".mgbak";

	public const int SchemaVersion = 1;

	public const long MarginBytes = 1073741824L;

	public static readonly TimeSpan LegacyKeep = TimeSpan.FromDays(7.0);

	public static Action<string>? Log;

	internal static readonly object ManifestLock = new object();

	internal static readonly AsyncGate LayoutGate = new AsyncGate();

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static readonly object PointerLock = new object();

	private static PointerState? _pointer;

	private static string? _pointerFile;

	private static DateTime _pointerStamp;

	internal static Func<string, string?>? FileSystemForTests;

	internal static Func<string, long>? FreeSpaceForTests;

	internal static Func<string, string, bool>? SameVolumeForTests;

	public static Func<string, bool>? ElevatedWrite;

	private static readonly object RefillLock = new object();

	private static readonly List<Task> Refills = new List<Task>();

	internal static string PointerPath => Path.Combine(AppDataRoot.SharedRoot, "game_backup_home.json");

	public static string? ActiveGtaPath
	{
		get
		{
			PointerState pointerState = ReadPointer();
			if (!pointerState.Active || pointerState.OptOut || string.IsNullOrWhiteSpace(pointerState.GtaPath))
			{
				return null;
			}
			return pointerState.GtaPath;
		}
	}

	public static string? ActiveRoot
	{
		get
		{
			string activeGtaPath = ActiveGtaPath;
			if (activeGtaPath == null)
			{
				return null;
			}
			try
			{
				string text = HomeFor(activeGtaPath);
				return Directory.Exists(text) ? text : null;
			}
			catch
			{
				return null;
			}
		}
	}

	public static string? KnownGtaPath { get; set; }

	public static bool RefillPending
	{
		get
		{
			lock (RefillLock)
			{
				Refills.RemoveAll((Task t) => t.IsCompleted);
				return Refills.Count > 0;
			}
		}
	}

	internal static void Write(string line)
	{
		try
		{
			Log?.Invoke(line);
		}
		catch
		{
		}
	}

	internal static bool SamePath(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	internal static PointerState ReadPointer()
	{
		lock (PointerLock)
		{
			string pointerPath = PointerPath;
			DateTime dateTime;
			try
			{
				dateTime = (File.Exists(pointerPath) ? File.GetLastWriteTimeUtc(pointerPath) : DateTime.MinValue);
			}
			catch
			{
				dateTime = DateTime.MinValue;
			}
			if (_pointer != null && string.Equals(_pointerFile, pointerPath, StringComparison.OrdinalIgnoreCase) && dateTime == _pointerStamp)
			{
				return _pointer;
			}
			PointerState pointerState;
			try
			{
				pointerState = ((dateTime == DateTime.MinValue) ? null : AtomicFile.ReadJson<PointerState>(pointerPath, Json)) ?? new PointerState();
			}
			catch (Exception ex)
			{
				Write("указатель не прочитан (" + ex.Message + ") - считаю, что рядом с игрой бэкапов нет");
				pointerState = new PointerState();
			}
			_pointer = pointerState;
			_pointerFile = pointerPath;
			_pointerStamp = dateTime;
			return pointerState;
		}
	}

	internal static void UpdatePointer(Action<PointerState> change)
	{
		lock (PointerLock)
		{
			_pointer = null;
			PointerState pointerState = ReadPointer();
			change(pointerState);
			pointerState.Schema = 1;
			Directory.CreateDirectory(AppDataRoot.SharedRoot);
			AtomicFile.WriteAllText(PointerPath, JsonSerializer.Serialize(pointerState, Json));
			_pointer = null;
		}
	}

	public static PointerInfo Info()
	{
		PointerState pointerState = ReadPointer();
		return new PointerInfo(pointerState.GtaPath, pointerState.Active, pointerState.OptOut, pointerState.Refusal, pointerState.Detail, pointerState.NeedBytes, pointerState.FreeBytes);
	}

	internal static void Invalidate()
	{
		lock (PointerLock)
		{
			_pointer = null;
		}
	}

	public static string HomeFor(string gtaPath)
	{
		return Path.Combine(Path.GetFullPath(gtaPath), "miami-graphics");
	}

	public static bool IsHomePath(string path)
	{
		try
		{
			string text = Path.GetFullPath(path).TrimEnd('\\');
			string activeGtaPath = ActiveGtaPath;
			if (activeGtaPath == null)
			{
				return false;
			}
			string text2 = HomeFor(activeGtaPath).TrimEnd('\\');
			return string.Equals(text, text2, StringComparison.OrdinalIgnoreCase) || text.StartsWith(text2 + "\\", StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	public static IReadOnlyList<FileInfo> CleanUpdateCopies()
	{
		List<FileInfo> list = new List<FileInfo>();
		try
		{
			string activeRoot = ActiveRoot;
			if (activeRoot != null && Directory.Exists(Path.Combine(activeRoot, "clean")))
			{
				list.AddRange(from f in new DirectoryInfo(Path.Combine(activeRoot, "clean")).EnumerateFiles("update_*.rpf.mgbak")
					orderby f.LastWriteTimeUtc descending
					select f);
			}
		}
		catch (Exception ex)
		{
			Write("чистые копии рядом с игрой не перечислить: " + ex.Message);
		}
		try
		{
			string path = Path.Combine(AppDataRoot.BackupRoot, "clean");
			if (Directory.Exists(path))
			{
				list.AddRange(from f in new DirectoryInfo(path).EnumerateFiles("update_*.rpf")
					orderby f.LastWriteTimeUtc descending
					select f);
			}
		}
		catch (Exception ex2)
		{
			Write("чистые копии в папке данных не перечислить: " + ex2.Message);
		}
		return list;
	}

	public static FileInfo? CleanUpdateCopyFor(string exeVersion)
	{
		string activeRoot = ActiveRoot;
		if (activeRoot != null)
		{
			FileInfo fileInfo = new FileInfo(Path.Combine(activeRoot, "clean", "update_" + exeVersion + ".rpf.mgbak"));
			if (fileInfo.Exists)
			{
				return fileInfo;
			}
		}
		FileInfo fileInfo2 = new FileInfo(Path.Combine(AppDataRoot.BackupRoot, "clean", "update_" + exeVersion + ".rpf"));
		if (!fileInfo2.Exists)
		{
			return null;
		}
		return fileInfo2;
	}

	public static void RegisterThisBranch(string? version)
	{
		try
		{
			UpdatePointer((PointerState p) =>
			{
				p.Branches["public"] = new BranchMark
				{
					Version = version,
					Schema = 1,
					At = DateTime.UtcNow
				};
			});
		}
		catch (Exception ex)
		{
			Write("реестр веток не записан: " + ex.Message);
		}
	}

	public static bool OtherBranchIsOld(Func<bool>? otherInstalled = null)
	{
		if (!(otherInstalled?.Invoke() ?? Directory.Exists(AppDataRoot.OtherBranchDataRoot)))
		{
			return false;
		}
		if (ReadPointer().Branches.TryGetValue("testers", out BranchMark value))
		{
			return value.Schema < 1;
		}
		return true;
	}

	public static bool SameVolume(string a, string b)
	{
		Func<string, string, bool> sameVolumeForTests = SameVolumeForTests;
		if (sameVolumeForTests != null)
		{
			return sameVolumeForTests(a, b);
		}
		string text = VolumeOf(a);
		if (text != null)
		{
			return string.Equals(text, VolumeOf(b), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static string? VolumeOf(string path)
	{
		try
		{
			string fullPath = Path.GetFullPath(path);
			string text = fullPath;
			while (!string.IsNullOrEmpty(text) && !Directory.Exists(text) && !File.Exists(text))
			{
				text = Path.GetDirectoryName(text);
			}
			if (string.IsNullOrEmpty(text))
			{
				return Path.GetPathRoot(fullPath);
			}
			StringBuilder stringBuilder = new StringBuilder(1024);
			return GetVolumePathNameW(text, stringBuilder, stringBuilder.Capacity) ? stringBuilder.ToString() : Path.GetPathRoot(fullPath);
		}
		catch
		{
			return null;
		}
	}

	private static string? FileSystemOf(string path)
	{
		Func<string, string> fileSystemForTests = FileSystemForTests;
		if (fileSystemForTests != null)
		{
			return fileSystemForTests(path);
		}
		try
		{
			string text = VolumeOf(path);
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder(64);
			uint lpVolumeSerialNumber;
			uint lpMaximumComponentLength;
			uint lpFileSystemFlags;
			return GetVolumeInformationW(text, null, 0, out lpVolumeSerialNumber, out lpMaximumComponentLength, out lpFileSystemFlags, stringBuilder, stringBuilder.Capacity) ? stringBuilder.ToString() : null;
		}
		catch
		{
			return null;
		}
	}

	private static long FreeSpaceOf(string path)
	{
		return FreeSpaceForTests?.Invoke(path) ?? AppDataRoot.FreeSpaceBytes(path);
	}

	public static long NeededBytes(string gtaPath, long snapshotBytes, long bytesMovedByLink)
	{
		long num = SizeOrZero(Path.Combine(gtaPath, "update", "update.rpf"));
		long num2 = SizeOrZero(Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf"));
		long val = 2 * (num + num2) + snapshotBytes + 1073741824 - bytesMovedByLink;
		return Math.Max(1073741824L, val);
	}

	private static long SizeOrZero(string p)
	{
		try
		{
			return File.Exists(p) ? new FileInfo(p).Length : 0;
		}
		catch
		{
			return 0L;
		}
	}

	public static GameBackupCheck Check(string gtaPath, long needBytes)
	{
		string text = null;
		long num = 0L;
		try
		{
			if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath) || !File.Exists(Path.Combine(gtaPath, "GTA5.exe")))
			{
				return new GameBackupCheck(GameBackupRefusal.NoGame, gtaPath, needBytes, 0L, null);
			}
			string text2 = CloudSyncRoot(gtaPath);
			if (text2 != null)
			{
				return new GameBackupCheck(GameBackupRefusal.CloudSync, text2, needBytes, 0L, null);
			}
			text = FileSystemOf(gtaPath);
			if (!string.Equals(text, "NTFS", StringComparison.OrdinalIgnoreCase))
			{
				return new GameBackupCheck(GameBackupRefusal.NotNtfs, text ?? "?", needBytes, 0L, text);
			}
			num = FreeSpaceOf(gtaPath);
			if (num < needBytes)
			{
				return new GameBackupCheck(GameBackupRefusal.LowSpace, null, needBytes, num, text);
			}
			if (!CanWrite(HomeFor(gtaPath), out string why))
			{
				return new GameBackupCheck(GameBackupRefusal.NoAccess, why, needBytes, num, text);
			}
			return new GameBackupCheck(GameBackupRefusal.None, null, needBytes, num, text);
		}
		catch (Exception ex)
		{
			return new GameBackupCheck(GameBackupRefusal.NoAccess, ex.Message, needBytes, num, text);
		}
	}

	private static bool CanWrite(string home, out string? why)
	{
		why = null;
		if (TryProbe(home, out why))
		{
			return true;
		}
		try
		{
			Func<string, bool>? elevatedWrite = ElevatedWrite;
			if (elevatedWrite != null && elevatedWrite(home) && TryProbe(home, out why))
			{
				return true;
			}
		}
		catch (Exception ex)
		{
			why = ex.Message;
		}
		return false;
	}

	private static bool TryProbe(string dir, out string? why)
	{
		try
		{
			Directory.CreateDirectory(dir);
			string path = Path.Combine(dir, ".write_probe");
			File.WriteAllText(path, "ok");
			File.Delete(path);
			why = null;
			return true;
		}
		catch (Exception ex)
		{
			why = ex.Message;
			return false;
		}
	}

	internal static string? CloudSyncRoot(string gtaPath)
	{
		string text;
		try
		{
			text = Path.GetFullPath(gtaPath).TrimEnd('\\') + "\\";
		}
		catch
		{
			return null;
		}
		string[] array = new string[3] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" };
		for (int i = 0; i < array.Length; i++)
		{
			string environmentVariable = Environment.GetEnvironmentVariable(array[i]);
			if (!string.IsNullOrWhiteSpace(environmentVariable))
			{
				environmentVariable = environmentVariable.TrimEnd('\\') + "\\";
				if (text.StartsWith(environmentVariable, StringComparison.OrdinalIgnoreCase))
				{
					return environmentVariable.TrimEnd('\\');
				}
			}
		}
		array = new string[11]
		{
			"\\OneDrive\\", "\\OneDrive - ", "\\Dropbox\\", "\\Google Drive\\", "\\My Drive\\", "\\iCloudDrive\\", "\\iCloud Drive\\", "\\YandexDisk\\", "\\Yandex.Disk\\", "\\MEGA\\",
			"\\pCloud Drive\\"
		};
		foreach (string text2 in array)
		{
			int num = text.IndexOf(text2, StringComparison.OrdinalIgnoreCase);
			if (num >= 0)
			{
				return text.Substring(0, num + text2.Length).TrimEnd('\\', ' ', '-');
			}
		}
		try
		{
			if ((File.GetAttributes(text.TrimEnd('\\')) & (FileAttributes)0x5C0000) != 0)
			{
				return text.TrimEnd('\\');
			}
		}
		catch
		{
		}
		return null;
	}

	internal static void TrackRefill(Task t)
	{
		lock (RefillLock)
		{
			Refills.RemoveAll((Task x) => x.IsCompleted);
			Refills.Add(t);
		}
	}

	public static async Task WaitCleanReadyAsync(CancellationToken ct = default(CancellationToken))
	{
		Task[] array;
		lock (RefillLock)
		{
			Refills.RemoveAll((Task t) => t.IsCompleted);
			array = Refills.ToArray();
		}
		if (array.Length == 0)
		{
			return;
		}
		Write($"запись ждёт фоновую докопию чистой копии ({array.Length})");
		try
		{
			await Task.WhenAll(array).WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
		}
	}

	public static async Task BeforeGameWriteAsync(CancellationToken ct = default(CancellationToken))
	{
		await WaitCleanReadyAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		string gta = KnownGtaPath ?? ActiveGtaPath;
		if (string.IsNullOrWhiteSpace(gta))
		{
			return;
		}
		string[] array = new string[2] { "update\\update.rpf", "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf" };
		foreach (string rel in array)
		{
			string path = Path.Combine(gta, rel);
			try
			{
				await LiveFileGuard.EnsureSingleLinkAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				Write(rel + ": разорвать жёсткую ссылку не вышло (" + ex2.Message + ")");
				throw;
			}
		}
	}

	internal static void MirrorManifest(string json)
	{
		try
		{
			UpdatePointer((PointerState p) =>
			{
				p.ManifestMirror = json;
			});
		}
		catch (Exception ex)
		{
			Write("копия манифеста не записана: " + ex.Message);
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetVolumePathNameW(string lpszFileName, StringBuilder lpszVolumePathName, int cchBufferLength);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetVolumeInformationW(string lpRootPathName, StringBuilder? lpVolumeNameBuffer, int nVolumeNameSize, out uint lpVolumeSerialNumber, out uint lpMaximumComponentLength, out uint lpFileSystemFlags, StringBuilder lpFileSystemNameBuffer, int nFileSystemNameSize);
}
