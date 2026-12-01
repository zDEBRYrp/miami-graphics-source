using System;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.System;

public static class AppDataRoot
{
	private sealed record Persisted(bool ReuseCache, string? RootOverride, long LimitBytes)
	{
		private string? _backupRoot;

		public string ResolvedBackupRoot => _backupRoot ?? (_backupRoot = ResolveBackupRoot(RootOverride));
	}

	public const long DefaultLimitBytes = 12884901888L;

	public const long MinLimitBytes = 4294967296L;

	public const long MaxLimitBytes = 68719476736L;

	private static readonly object _lock = new object();

	private static Persisted? _cached;

	private static string? _testLocalAppData;

	private static long? _testLimitBytes;

	private static readonly string[] ManifestlessBackupDirs = new string[7] { "trees", "roads", "bigmap", "rukzak", "graphicsmods", "sounds", "roads_custom" };

	private static readonly EnumerationOptions SizeWalkOptions = new EnumerationOptions
	{
		RecurseSubdirectories = true,
		MatchType = MatchType.Win32,
		AttributesToSkip = FileAttributes.None,
		IgnoreInaccessible = false,
		ReturnSpecialDirectories = false
	};

	private static long _totalSizeWalks;

	private static string LocalAppData => _testLocalAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

	internal static bool RootIsForTests => _testLocalAppData != null;

	private static string SettingsPath => Path.Combine(LocalAppData, "MiamiGraphics", "cache_settings.json");

	public static string DefaultBase => Path.Combine(LocalAppData, "MiamiGraphics");

	public static string SharedRoot => Path.Combine(LocalAppData, "MiamiGraphics_Shared");

	internal static string OtherBranchDataRoot => Path.Combine(LocalAppData, "MiamiGraphics_Tester");

	public static bool ReuseCache => Load().ReuseCache;

	public static string? Override => Load().RootOverride;

	public static string Base => Load().RootOverride ?? DefaultBase;

	public static long LimitBytes => _testLimitBytes ?? Load().LimitBytes;

	public static string CacheRoot => Path.Combine(Base, "cache");

	public static string DefaultCacheRoot => Path.Combine(DefaultBase, "cache");

	public static string DefaultBackupRoot => Path.Combine(DefaultBase, "backup");

	public static string WorkRoot => Path.Combine(DefaultBase, "workdir");

	public static string BackupRoot => Load().ResolvedBackupRoot;

	public static bool BackupOnLegacyRoot => !string.Equals(BackupRoot, Path.Combine(Base, "backup"), StringComparison.OrdinalIgnoreCase);

	internal static long TotalSizeWalks => Interlocked.Read(in _totalSizeWalks);

	internal static void UseRootForTests(string? localAppData, long? limitBytes = null)
	{
		lock (_lock)
		{
			_testLocalAppData = localAppData;
			_testLimitBytes = ((localAppData == null) ? ((long?)null) : limitBytes);
			_cached = null;
		}
	}

	private static Persisted Load()
	{
		lock (_lock)
		{
			if ((object)_cached != null)
			{
				return _cached;
			}
			try
			{
				if (File.Exists(SettingsPath))
				{
					using (JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(SettingsPath)))
					{
						JsonElement rootElement = jsonDocument.RootElement;
						bool reuseCache = !rootElement.TryGetProperty("enabled", out var value) || value.ValueKind != JsonValueKind.False;
						string text = ((rootElement.TryGetProperty("rootOverride", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
						if (string.IsNullOrWhiteSpace(text))
						{
							text = null;
						}
						if (text != null && !IsAcceptableRoot(text, out string reason))
						{
							Console.WriteLine($"[data-root] rootOverride «{text}» отклонён ({reason}) - работаю с корнем по умолчанию {DefaultBase}");
							text = null;
						}
						long v = ((rootElement.TryGetProperty("limitBytes", out var value3) && value3.ValueKind == JsonValueKind.Number) ? value3.GetInt64() : 12884901888L);
						v = ClampLimit(v);
						_cached = new Persisted(reuseCache, text, v);
						return _cached;
					}
				}
			}
			catch (Exception)
			{
			}
			_cached = new Persisted(ReuseCache: true, null, 12884901888L);
			return _cached;
		}
	}

	private static long ClampLimit(long v)
	{
		if (v >= 4294967296L)
		{
			if (v <= 68719476736L)
			{
				return v;
			}
			return 68719476736L;
		}
		return 4294967296L;
	}

	internal static bool IsAcceptableRoot(string path, out string reason)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				reason = "путь пуст";
				return false;
			}
			path = path.Trim();
			if (path.StartsWith("\\\\?\\", StringComparison.Ordinal) || path.StartsWith("\\\\.\\", StringComparison.Ordinal) || path.StartsWith("//?/", StringComparison.Ordinal) || path.StartsWith("//./", StringComparison.Ordinal))
			{
				reason = "путь к устройству (\\\\?\\, \\\\.\\)";
				return false;
			}
			if (!Path.IsPathFullyQualified(path))
			{
				reason = "путь не полный";
				return false;
			}
			if (path.IndexOf(':', 2) >= 0)
			{
				reason = "двоеточие в пути";
				return false;
			}
			string fullPath = Path.GetFullPath(path);
			string text = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			Environment.SpecialFolder[] array = new Environment.SpecialFolder[9]
			{
				Environment.SpecialFolder.Windows,
				Environment.SpecialFolder.System,
				Environment.SpecialFolder.SystemX86,
				Environment.SpecialFolder.ProgramFiles,
				Environment.SpecialFolder.ProgramFilesX86,
				Environment.SpecialFolder.CommonApplicationData,
				Environment.SpecialFolder.UserProfile,
				Environment.SpecialFolder.LocalApplicationData,
				Environment.SpecialFolder.ApplicationData
			};
			foreach (Environment.SpecialFolder specialFolder in array)
			{
				string folderPath = Environment.GetFolderPath(specialFolder);
				if (!string.IsNullOrEmpty(folderPath))
				{
					folderPath = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar);
					if (string.Equals(text, folderPath, StringComparison.OrdinalIgnoreCase) || folderPath.StartsWith(text + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
					{
						reason = "системная или профильная папка (или её предок)";
						return false;
					}
					bool flag = ((specialFolder == Environment.SpecialFolder.Windows || specialFolder == Environment.SpecialFolder.ProgramFiles || specialFolder == Environment.SpecialFolder.ProgramFilesX86) ? true : false);
					if (flag && text.StartsWith(folderPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
					{
						reason = "внутри Windows/Program Files";
						return false;
					}
				}
			}
			string text2 = fullPath;
			while (!string.IsNullOrEmpty(text2) && !Directory.Exists(text2))
			{
				text2 = Path.GetDirectoryName(text2);
			}
			if (!string.IsNullOrEmpty(text2) && ProtectedFolder.IsProtected(text2))
			{
				reason = "папка «" + text2 + "» доступна на запись только администраторам";
				return false;
			}
			string[] array2 = new string[3]
			{
				fullPath,
				Path.Combine(fullPath, "cache"),
				Path.Combine(fullPath, "backup")
			};
			foreach (string text3 in array2)
			{
				if (IsLinkDir(text3))
				{
					reason = "«" + text3 + "» - ссылка (junction/symlink)";
					return false;
				}
			}
			reason = "ok";
			return true;
		}
		catch (Exception ex)
		{
			reason = "путь не разобран: " + ex.Message;
			return false;
		}
	}

	private static bool IsLinkDir(string dir)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(dir);
			if (!directoryInfo.Exists || (directoryInfo.Attributes & FileAttributes.ReparsePoint) == 0)
			{
				return false;
			}
			return directoryInfo.LinkTarget != null;
		}
		catch
		{
			return true;
		}
	}

	private static bool LooksLikeBackupRoot(string path)
	{
		try
		{
			if (File.Exists(Path.Combine(path, "manifest.json")))
			{
				return true;
			}
			string[] manifestlessBackupDirs = ManifestlessBackupDirs;
			foreach (string path2 in manifestlessBackupDirs)
			{
				string path3 = Path.Combine(path, path2);
				if (Directory.Exists(path3) && Directory.EnumerateFileSystemEntries(path3).Any())
				{
					return true;
				}
			}
		}
		catch (Exception)
		{
		}
		return false;
	}

	private static string ResolveBackupRoot(string? rootOverride)
	{
		string text = Path.Combine(rootOverride ?? DefaultBase, "backup");
		if (rootOverride == null)
		{
			return text;
		}
		try
		{
			if (LooksLikeBackupRoot(text))
			{
				return text;
			}
			string text2 = Path.Combine(DefaultBase, "backup");
			if (LooksLikeBackupRoot(text2))
			{
				return text2;
			}
		}
		catch (Exception)
		{
		}
		return text;
	}

	public static string Dir(params string[] sub)
	{
		return Resolve(CacheRoot, DefaultCacheRoot, sub);
	}

	public static string BackupDir(params string[] sub)
	{
		return Resolve(BackupRoot, DefaultBackupRoot, sub);
	}

	private static string Resolve(string root, string fallbackRoot, string[] sub)
	{
		string[] array = sub;
		foreach (string text in array)
		{
			if (!SafePath.IsSafeRelative(text) || text.IndexOfAny(new char[2] { '/', '\\' }) >= 0)
			{
				throw new InvalidOperationException(Loc.T("error.invalidCacheSubfolderName", ("name", text)));
			}
		}
		string text2 = root;
		array = sub;
		foreach (string path in array)
		{
			text2 = Path.Combine(text2, path);
		}
		try
		{
			Directory.CreateDirectory(text2);
		}
		catch (Exception)
		{
			text2 = fallbackRoot;
			array = sub;
			foreach (string path2 in array)
			{
				text2 = Path.Combine(text2, path2);
			}
			Directory.CreateDirectory(text2);
		}
		return text2;
	}

	public static void Set(bool? reuseCache = null, string? rootOverride = null, bool clearRootOverride = false, long? limitBytes = null)
	{
		rootOverride = (string.IsNullOrWhiteSpace(rootOverride) ? null : rootOverride.Trim());
		if (rootOverride != null)
		{
			if (!IsAcceptableRoot(rootOverride, out string reason))
			{
				throw new InvalidOperationException(Loc.T("error.folderNotWritable", ("folder", rootOverride), ("detail", reason)));
			}
			try
			{
				string text = Path.Combine(rootOverride, "cache");
				Directory.CreateDirectory(text);
				string path = Path.Combine(text, ".write_probe");
				File.WriteAllText(path, "ok");
				File.Delete(path);
			}
			catch (Exception ex)
			{
				throw new InvalidOperationException(Loc.T("error.folderNotWritable", ("folder", rootOverride), ("detail", ex.Message)));
			}
		}
		lock (_lock)
		{
			Persisted persisted = Load();
			string rootOverride2 = (clearRootOverride ? null : (rootOverride ?? persisted.RootOverride));
			bool reuseCache2 = reuseCache ?? persisted.ReuseCache;
			long limitBytes2;
			if (limitBytes.HasValue)
			{
				long valueOrDefault = limitBytes.GetValueOrDefault();
				limitBytes2 = ClampLimit(valueOrDefault);
			}
			else
			{
				limitBytes2 = persisted.LimitBytes;
			}
			Persisted persisted2 = new Persisted(reuseCache2, rootOverride2, limitBytes2);
			Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
			string contents = JsonSerializer.Serialize(new
			{
				enabled = persisted2.ReuseCache,
				rootOverride = persisted2.RootOverride,
				limitBytes = persisted2.LimitBytes
			}, new JsonSerializerOptions
			{
				WriteIndented = true
			});
			string text2 = SettingsPath + ".tmp";
			File.WriteAllText(text2, contents);
			File.Move(text2, SettingsPath, overwrite: true);
			string.Equals(persisted.RootOverride ?? "", persisted2.RootOverride ?? "", StringComparison.OrdinalIgnoreCase);
			_cached = persisted2;
		}
	}

	public static void Invalidate()
	{
		lock (_lock)
		{
			_cached = null;
		}
	}

	public static long DirectorySizeBytes(string path)
	{
		try
		{
			if (!Directory.Exists(path))
			{
				return 0L;
			}
			long num = 0L;
			foreach (long item in new FileSystemEnumerable<long>(path, delegate(ref FileSystemEntry e)
			{
				return e.Length;
			}, SizeWalkOptions)
			{
				ShouldIncludePredicate = delegate(ref FileSystemEntry e)
				{
					return !e.IsDirectory;
				}
			})
			{
				num += item;
			}
			return num;
		}
		catch
		{
			return 0L;
		}
	}

	public static long CacheSizeBytes()
	{
		return DirectorySizeBytes(CacheRoot);
	}

	public static long BackupSizeBytes()
	{
		return DirectorySizeBytes(BackupRoot);
	}

	public static long WorkSizeBytes()
	{
		return DirectorySizeBytes(WorkRoot);
	}

	public static long TotalSizeBytes()
	{
		Interlocked.Increment(ref _totalSizeWalks);
		return CacheSizeBytes() + BackupSizeBytes() + WorkSizeBytes();
	}

	public static long FreeSpaceBytes(string anyPathOnDisk)
	{
		try
		{
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(anyPathOnDisk));
			if (string.IsNullOrEmpty(pathRoot))
			{
				return 0L;
			}
			return new DriveInfo(pathRoot).AvailableFreeSpace;
		}
		catch
		{
			return 0L;
		}
	}
}
