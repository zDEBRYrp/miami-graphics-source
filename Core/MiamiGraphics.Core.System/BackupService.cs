#define TRACE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System.Disk;

namespace MiamiGraphics.Core.System;

public sealed class BackupService
{
	private sealed record CopyExpectation(long Size, string? Sha256);

	public sealed class CleanBackupMismatchException : IOException
	{
		public string BackupPath { get; }

		public CleanBackupMismatchException(string backupPath, string detail)
			: base(Loc.T("error.cleanBackupMismatch", ("file", Path.GetFileName(backupPath)), ("detail", detail)))
		{
			BackupPath = backupPath;
		}
	}

	internal sealed class Manifest
	{
		public int Version { get; set; }

		public int? Schema { get; set; }

		public string? WrittenBy { get; set; }

		public DateTime LastBackupAt { get; set; }

		public string ExeVersion { get; set; } = string.Empty;

		public ManifestFiles Files { get; set; } = new ManifestFiles();

		public List<GameBackupMigration.LegacyRecord>? Legacy { get; set; }

		public GameBackupMigration.MigrationRecord? Migration { get; set; }
	}

	internal sealed class ManifestFiles
	{
		public FileEntry? CleanUpdate { get; set; }

		public FileEntry? SnapshotUpdate { get; set; }

		public FileEntry? CleanDlc { get; set; }

		public FileEntry? SnapshotDlc { get; set; }
	}

	internal sealed class FileEntry
	{
		public const string Refilling = "refilling";

		public const string Missing = "missing";

		public string Path { get; set; } = string.Empty;

		public long Size { get; set; }

		public string? Sha256 { get; set; }

		public DateTime CreatedAt { get; set; }

		public string? State { get; set; }
	}

	private const string DlcRelativePath = "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf";

	private const string UpdateRelativePath = "update\\update.rpf";

	internal const string DlcRelativePathPublic = "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf";

	internal const string UpdateRelativePathPublic = "update\\update.rpf";

	private const long ChunkSize = 65536L;

	private readonly GtaVersionsRegistry _registry;

	private readonly IBackupSource _source;

	private readonly bool _legacyOnly;

	private const int CopyChunkSize = 4194304;

	private const int MaxBackupFilesPerDir = 3;

	private static readonly JsonSerializerOptions ManifestJson = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private string _backupRoot => (_legacyOnly ? null : GameBackupHome.ActiveRoot) ?? AppDataRoot.BackupRoot;

	private string _cleanDir => EnsureDir(Path.Combine(_backupRoot, "clean"));

	private string _snapshotDir => EnsureDir(Path.Combine(_backupRoot, "snapshot"));

	public string CurrentBackupRoot => _backupRoot;

	internal static JsonSerializerOptions ManifestJsonOptions => ManifestJson;

	private static string EnsureDir(string dir)
	{
		try
		{
			Directory.CreateDirectory(dir);
		}
		catch (Exception)
		{
		}
		return dir;
	}

	private static string BakRel(string root, string rel)
	{
		if (!GameBackupHome.IsHomePath(root))
		{
			return rel;
		}
		return rel + ".mgbak";
	}

	public BackupService(GtaVersionsRegistry registry, IBackupSource source)
		: this(registry, source, legacyOnly: false)
	{
	}

	internal BackupService(GtaVersionsRegistry registry, IBackupSource source, bool legacyOnly)
	{
		_registry = registry;
		_source = source;
		_legacyOnly = legacyOnly;
		try
		{
			Directory.CreateDirectory(_cleanDir);
			Directory.CreateDirectory(_snapshotDir);
		}
		catch (Exception)
		{
		}
	}

	public Task<BackupStatus> GetStatusAsync(string gtaPath, CancellationToken ct)
	{
		Manifest manifest = ReadManifest();
		if (manifest == null)
		{
			return Task.FromResult(new BackupStatus(ManifestExists: false, CleanUpdatePresent: false, CleanDlcPresent: false, SnapshotUpdatePresent: false, SnapshotDlcPresent: false, null, null));
		}
		FileEntry cleanUpdate = manifest.Files.CleanUpdate;
		bool cleanUpdatePresent = cleanUpdate != null && File.Exists(Path.Combine(_backupRoot, cleanUpdate.Path));
		FileEntry cleanDlc = manifest.Files.CleanDlc;
		bool cleanDlcPresent = cleanDlc != null && File.Exists(Path.Combine(_backupRoot, cleanDlc.Path));
		FileEntry snapshotUpdate = manifest.Files.SnapshotUpdate;
		bool snapshotUpdatePresent = snapshotUpdate != null && File.Exists(Path.Combine(_backupRoot, snapshotUpdate.Path));
		FileEntry snapshotDlc = manifest.Files.SnapshotDlc;
		bool snapshotDlcPresent = snapshotDlc != null && File.Exists(Path.Combine(_backupRoot, snapshotDlc.Path));
		return Task.FromResult(new BackupStatus(ManifestExists: true, cleanUpdatePresent, cleanDlcPresent, snapshotUpdatePresent, snapshotDlcPresent, manifest.LastBackupAt, manifest.ExeVersion));
	}

	public async Task<BackupResult> RunFullBackupAsync(string gtaPath, IProgress<BackupProgress> progress, CancellationToken ct)
	{
		await GameBackupHome.WaitCleanReadyAsync(ct);
		using (await GameBackupHome.LayoutGate.LockAsync(ct))
		{
			string root = _backupRoot;
			if (!GameBackupHome.IsHomePath(root))
			{
				try
				{
					await DataRootMigration.WaitUntilIdleAsync(ct);
					string text = Path.Combine(gtaPath ?? string.Empty, "update\\update.rpf");
					long need = (File.Exists(text) ? (new FileInfo(text).Length * 2) : 0);
					await Task.Run(() => DataQuota.EnsureRoom(need, "бэкап игры"));
				}
				catch (Exception)
				{
				}
			}
			using (DataQuota.HoldAndSweepAfter("бэкап"))
			{
				int num;
				_ = num - 4;
				_ = 12;
				try
				{
					await DataRootMigration.WaitUntilIdleAsync(ct);
					root = _backupRoot;
					bool onHome = GameBackupHome.IsHomePath(root);
					Report(progress, "detecting", 0);
					if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
					{
						return Fail("GTA_PATH_INVALID", "GTA path does not exist");
					}
					string text2 = Path.Combine(gtaPath, "GTA5.exe");
					if (!File.Exists(text2))
					{
						return Fail("EXE_NOT_FOUND", "GTA5.exe not found");
					}
					string exeVersion = FileVersionInfo.GetVersionInfo(text2).FileVersion ?? "unknown";
					Report(progress, "detecting", 100);
					string workingUpdate = Path.Combine(gtaPath, "update\\update.rpf");
					string workingDlc = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
					if (!File.Exists(workingUpdate))
					{
						return Fail("UNKNOWN", "working update.rpf missing: " + workingUpdate);
					}
					Report(progress, "hashing_user_update", 0, "update.rpf");
					string userHash;
					long userSize;
					try
					{
						(userHash, userSize) = await ComputeSha256Async(workingUpdate, (int p) =>
						{
							Report(progress, "hashing_user_update", p, "update.rpf");
						}, ct);
					}
					catch (IOException ex2)
					{
						IReadOnlyList<FileLockDetector.LockerProcess> readOnlyList = FileLockDetector.WhoIsLocking(workingUpdate);
						string item = ((readOnlyList.Count == 0) ? Loc.T("misc.lockerGuessGame") : string.Join(", ", readOnlyList.Select((FileLockDetector.LockerProcess l) => l.ProcessName)));
						return FailLocked(Loc.T("error.updateRpfReadFailed", ("detail", ex2.Message), ("who", item)), readOnlyList);
					}
					Report(progress, "comparing", 0);
					VersionReference reference = _registry.GetReferenceForVersion(exeVersion);
					bool versionUnsupported = (object)reference == null;
					bool isDirty = (object)reference == null || userSize != reference.UpdateRpfSize || !string.Equals(userHash, reference.UpdateRpfSha256, StringComparison.OrdinalIgnoreCase);
					Report(progress, "comparing", 100);
					string snapshotUpdatePath = null;
					FileEntry fileEntry = ReadManifest(root)?.Files.SnapshotUpdate;
					if (isDirty && fileEntry == null)
					{
						string value = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
						snapshotUpdatePath = BakRel(root, Path.Combine("snapshot", $"update_{exeVersion}_{value}.rpf"));
						try
						{
							await RetryOnSharingViolationAsync(() => CopyFileAsync(workingUpdate, Path.Combine(root, snapshotUpdatePath), (int p) =>
							{
								Report(progress, "snapshot_user_update", p, "update.rpf");
							}, ct), ct);
						}
						catch (IOException ex3) when (IsDiskFull(ex3))
						{
							return Fail("DISK_FULL", ex3.Message);
						}
						catch (IOException ex4)
						{
							IReadOnlyList<FileLockDetector.LockerProcess> readOnlyList2 = FileLockDetector.WhoIsLocking(workingUpdate);
							string item2 = ((readOnlyList2.Count == 0) ? Loc.T("misc.lockerGuessGame") : string.Join(", ", readOnlyList2.Select((FileLockDetector.LockerProcess l) => l.ProcessName)));
							return FailLocked(Loc.T("error.updateRpfCopyToSnapshotFailed", ("detail", ex4.Message), ("who", item2)), readOnlyList2);
						}
					}
					else if (fileEntry != null)
					{
						snapshotUpdatePath = fileEntry.Path;
					}
					string rel = Path.Combine("clean", "update_" + exeVersion + ".rpf");
					string cleanUpdateRel = BakRel(root, rel);
					string cleanUpdateAbs = Path.Combine(root, cleanUpdateRel);
					bool cleanUpdateAvailable = true;
					if (!isDirty)
					{
						TryLinkCleanFromOtherBranch(rel, cleanUpdateAbs, userSize, userHash);
						if (!File.Exists(cleanUpdateAbs))
						{
							Report(progress, "downloading_clean_update", 0, "update.rpf");
							try
							{
								await RetryOnSharingViolationAsync(() => CopyFileAsync(workingUpdate, cleanUpdateAbs, (int p) =>
								{
									Report(progress, "downloading_clean_update", p, "update.rpf");
								}, ct), ct);
							}
							catch (IOException ex5) when (IsDiskFull(ex5))
							{
								return Fail("DISK_FULL", ex5.Message);
							}
							catch (IOException ex6)
							{
								IReadOnlyList<FileLockDetector.LockerProcess> readOnlyList3 = FileLockDetector.WhoIsLocking(workingUpdate);
								string item3 = ((readOnlyList3.Count == 0) ? Loc.T("misc.lockerGuessGame") : string.Join(", ", readOnlyList3.Select((FileLockDetector.LockerProcess l) => l.ProcessName)));
								try
								{
									File.Delete(cleanUpdateAbs);
								}
								catch
								{
								}
								return FailLocked(Loc.T("error.updateRpfCopyToCacheFailed", ("detail", ex6.Message), ("who", item3)), readOnlyList3);
							}
						}
					}
					else
					{
						TryLinkCleanFromOtherBranch(rel, cleanUpdateAbs, reference?.UpdateRpfSize, reference?.UpdateRpfSha256);
						if (!File.Exists(cleanUpdateAbs))
						{
							Report(progress, "downloading_clean_update", 0, "update.rpf");
							Stream src = null;
							bool sawBytes = false;
							try
							{
								src = await _source.GetCleanUpdateRpfAsync(exeVersion, new Progress<int>((int p) =>
								{
									if (!sawBytes)
									{
										Report(progress, "downloading_clean_update", p, "update.rpf");
									}
								}), (long received, long total) =>
								{
									sawBytes = true;
									Report(progress, "downloading_clean_update", (int)((total > 0) ? (received * 100 / total) : 0), "update.rpf", received, (total > 0) ? new long?(total) : ((long?)null));
								}, ct);
							}
							catch (FileNotFoundException)
							{
								cleanUpdateAvailable = false;
								Report(progress, "downloading_clean_update", 100, "update.rpf");
							}
							catch (Exception ex8) when ((ex8 is HttpRequestException || ex8 is IOException) ? true : false)
							{
								return Fail("NETWORK_ERROR", ex8.Message);
							}
							if (src != null)
							{
								using (src)
								{
									_ = 9;
									try
									{
										await RetryOnSharingViolationAsync(() => StreamToFileAsync(src, cleanUpdateAbs, (int p) =>
										{
											Report(progress, "writing_working_update", p, "update.rpf");
										}, ct), ct);
									}
									catch (IOException ex9) when (IsDiskFull(ex9))
									{
										return Fail("DISK_FULL", ex9.Message);
									}
									catch (IOException ex10)
									{
										IReadOnlyList<FileLockDetector.LockerProcess> readOnlyList4 = FileLockDetector.WhoIsLocking(cleanUpdateAbs);
										string item4 = ((readOnlyList4.Count == 0) ? Loc.T("misc.lockerGuessAv") : string.Join(", ", readOnlyList4.Select((FileLockDetector.LockerProcess l) => l.ProcessName)));
										try
										{
											File.Delete(cleanUpdateAbs);
										}
										catch
										{
										}
										return FailLocked(Loc.T("error.cleanUpdateRpfSaveFailed", ("detail", ex10.Message), ("who", item4)), readOnlyList4);
									}
								}
							}
						}
						if (cleanUpdateAvailable && File.Exists(cleanUpdateAbs))
						{
							string downloadedSha = "";
							long downloadedSize = 0L;
							try
							{
								await RetryOnSharingViolationAsync(async () =>
								{
									(downloadedSha, downloadedSize) = await ComputeSha256Async(cleanUpdateAbs, null, ct);
								}, ct);
							}
							catch (IOException ex11)
							{
								IReadOnlyList<FileLockDetector.LockerProcess> readOnlyList5 = FileLockDetector.WhoIsLocking(cleanUpdateAbs);
								string item5 = ((readOnlyList5.Count == 0) ? Loc.T("misc.lockerGuessAv") : string.Join(", ", readOnlyList5.Select((FileLockDetector.LockerProcess l) => l.ProcessName)));
								return FailLocked(Loc.T("error.cleanUpdateRpfVerifyFailed", ("detail", ex11.Message), ("who", item5)), readOnlyList5);
							}
							string sourceSha = null;
							try
							{
								string item6 = (await _source.GetCleanUpdateRpfMetaAsync(exeVersion, ct)).Item1;
								sourceSha = item6;
							}
							catch (Exception)
							{
							}
							string text3 = sourceSha ?? reference?.UpdateRpfSha256;
							if (text3 != null && !string.Equals(downloadedSha, text3, StringComparison.OrdinalIgnoreCase))
							{
								try
								{
									File.Delete(cleanUpdateAbs);
								}
								catch
								{
								}
								cleanUpdateAvailable = false;
							}
						}
					}
					string cleanUpdateSha = null;
					long cleanUpdateSize = 0L;
					if (cleanUpdateAvailable && File.Exists(cleanUpdateAbs))
					{
						try
						{
							string sha = "";
							long sz = 0L;
							await RetryOnSharingViolationAsync(async () =>
							{
								(sha, sz) = await ComputeSha256Async(cleanUpdateAbs, null, ct);
							}, ct);
							cleanUpdateSha = sha;
							cleanUpdateSize = sz;
						}
						catch (IOException)
						{
						}
					}
					string snapshotDlcPath = ReadManifest(root)?.Files.SnapshotDlc?.Path;
					if (snapshotDlcPath == null && File.Exists(workingDlc))
					{
						string text4 = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
						snapshotDlcPath = BakRel(root, Path.Combine("snapshot", "dlc_patchday18ng_" + text4 + ".rpf"));
						try
						{
							await RetryOnSharingViolationAsync(() => CopyFileAsync(workingDlc, Path.Combine(root, snapshotDlcPath), (int p) =>
							{
								Report(progress, "snapshot_dlc", p, "dlc.rpf");
							}, ct), ct);
						}
						catch (IOException ex14) when (IsDiskFull(ex14))
						{
							return Fail("DISK_FULL", ex14.Message);
						}
						catch (IOException)
						{
							snapshotDlcPath = null;
						}
					}
					string cleanDlcRel = BakRel(root, Path.Combine("clean", "dlc_patchday18ng.rpf"));
					string cleanDlcAbs = Path.Combine(root, cleanDlcRel);
					long cleanDlcSize = 0L;
					string cleanDlcSha = null;
					try
					{
						Report(progress, "downloading_clean_dlc", 0, "dlc.rpf");
						bool sawDlcBytes = false;
						Stream src2;
						try
						{
							src2 = await _source.GetCleanDlcRpfAsync(new Progress<int>((int p) =>
							{
								if (!sawDlcBytes)
								{
									Report(progress, "downloading_clean_dlc", p, "dlc.rpf");
								}
							}), (long received, long total) =>
							{
								sawDlcBytes = true;
								Report(progress, "downloading_clean_dlc", (int)((total > 0) ? (received * 100 / total) : 0), "dlc.rpf", received, (total > 0) ? new long?(total) : ((long?)null));
							}, ct);
						}
						catch (FileNotFoundException)
						{
							src2 = Stream.Null;
						}
						catch (Exception ex17) when ((ex17 is HttpRequestException || ex17 is IOException) ? true : false)
						{
							return Fail("NETWORK_ERROR", ex17.Message);
						}
						if (src2 != Stream.Null)
						{
							using (src2)
							{
								_ = 15;
								try
								{
									await RetryOnSharingViolationAsync(() => StreamToFileAsync(src2, cleanDlcAbs, (int p) =>
									{
										Report(progress, "writing_working_dlc", p, "dlc.rpf");
									}, ct), ct);
								}
								catch (IOException ex18) when (IsDiskFull(ex18))
								{
									return Fail("DISK_FULL", ex18.Message);
								}
								catch (IOException ex19)
								{
									try
									{
										File.Delete(cleanDlcAbs);
									}
									catch
									{
									}
									IReadOnlyList<FileLockDetector.LockerProcess> readOnlyList6 = FileLockDetector.WhoIsLocking(cleanDlcAbs);
									string item7 = ((readOnlyList6.Count == 0) ? Loc.T("misc.lockerGuessAv") : string.Join(", ", readOnlyList6.Select((FileLockDetector.LockerProcess l) => l.ProcessName)));
									return FailLocked(Loc.T("error.cleanDlcRpfSaveFailed", ("detail", ex19.Message), ("who", item7)), readOnlyList6);
								}
							}
							cleanDlcSize = new FileInfo(cleanDlcAbs).Length;
							try
							{
								cleanDlcSha = (await ComputeSha256Async(cleanDlcAbs, null, ct)).Item1;
							}
							catch (IOException)
							{
							}
						}
					}
					catch (Exception ex21)
					{
						return Fail("UNKNOWN", "DLC stage failed: " + ex21.Message);
					}
					Report(progress, "writing_manifest", 0);
					ManifestFiles manifestFiles = ReadManifest(root)?.Files;
					FileEntry cleanUpdate = KeepAliveEntry(root, cleanUpdateRel, (cleanUpdateSha == null) ? null : new FileEntry
					{
						Path = cleanUpdateRel,
						Size = cleanUpdateSize,
						Sha256 = cleanUpdateSha,
						CreatedAt = DateTime.UtcNow
					}, manifestFiles?.CleanUpdate);
					FileEntry cleanDlc = KeepAliveEntry(root, cleanDlcRel, (cleanDlcSize == 0L) ? null : new FileEntry
					{
						Path = cleanDlcRel,
						Size = cleanDlcSize,
						Sha256 = cleanDlcSha,
						CreatedAt = DateTime.UtcNow
					}, manifestFiles?.CleanDlc);
					Manifest manifest = new Manifest
					{
						Version = 1,
						Schema = (onHome ? new int?(1) : ((int?)null)),
						WrittenBy = (onHome ? WriterTag() : null),
						Legacy = ((!onHome) ? null : ReadManifest(root)?.Legacy),
						LastBackupAt = DateTime.UtcNow,
						ExeVersion = exeVersion
					};
					ManifestFiles manifestFiles2 = new ManifestFiles
					{
						CleanUpdate = cleanUpdate
					};
					object snapshotUpdate;
					if (snapshotUpdatePath != null)
					{
						FileEntry fileEntry2 = manifestFiles?.SnapshotUpdate;
						snapshotUpdate = ((fileEntry2 != null && string.Equals(fileEntry2.Path, snapshotUpdatePath, StringComparison.OrdinalIgnoreCase)) ? fileEntry2 : new FileEntry
						{
							Path = snapshotUpdatePath,
							Size = userSize,
							CreatedAt = DateTime.UtcNow
						});
					}
					else
					{
						snapshotUpdate = null;
					}
					manifestFiles2.SnapshotUpdate = (FileEntry?)snapshotUpdate;
					manifestFiles2.CleanDlc = cleanDlc;
					object snapshotDlc;
					if (snapshotDlcPath != null)
					{
						FileEntry fileEntry3 = manifestFiles?.SnapshotDlc;
						snapshotDlc = ((fileEntry3 != null && string.Equals(fileEntry3.Path, snapshotDlcPath, StringComparison.OrdinalIgnoreCase)) ? fileEntry3 : new FileEntry
						{
							Path = snapshotDlcPath,
							CreatedAt = DateTime.UtcNow
						});
					}
					else
					{
						snapshotDlc = null;
					}
					manifestFiles2.SnapshotDlc = (FileEntry?)snapshotDlc;
					manifest.Files = manifestFiles2;
					Manifest manifest2 = manifest;
					WriteManifest(root, manifest2);
					Report(progress, "writing_manifest", 100);
					PruneBackupDirs(root, manifest2);
					Report(progress, "done", 100);
					return new BackupResult(Success: true, isDirty, versionUnsupported, null, null);
				}
				catch (OperationCanceledException)
				{
					return Fail("CANCELLED", Loc.T("error.backupCancelled"));
				}
				catch (UnauthorizedAccessException ex23)
				{
					return Fail("GTA_PATH_INVALID", ex23.Message);
				}
				catch (IOException ex24) when (IsDiskFull(ex24))
				{
					return Fail("DISK_FULL", ex24.Message);
				}
				catch (Exception ex25)
				{
					return Fail("UNKNOWN", ex25.Message);
				}
			}
		}
		BackupResult Fail(string code, string message)
		{
			progress.Report(new BackupProgress("error", 0, null, null, null, code, message));
			return new BackupResult(Success: false, HadDirtyUpdate: false, VersionUnsupported: false, code, message);
		}
		BackupResult FailLocked(string message, IReadOnlyList<FileLockDetector.LockerProcess> lockers)
		{
			progress.Report(new BackupProgress("error", 0, null, null, null, "FILE_LOCKED", message));
			return new BackupResult(Success: false, HadDirtyUpdate: false, VersionUnsupported: false, "FILE_LOCKED", message, lockers);
		}
	}

	public string? GetCleanUpdateRpfPath()
	{
		string backupRoot = _backupRoot;
		FileEntry fileEntry = ReadManifest(backupRoot)?.Files.CleanUpdate;
		if (fileEntry == null)
		{
			return null;
		}
		if (fileEntry.State != null)
		{
			return null;
		}
		string text = Path.Combine(backupRoot, fileEntry.Path);
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	public string? GetCleanUpdateRpfSha256()
	{
		FileEntry fileEntry = ReadManifest()?.Files.CleanUpdate;
		if (fileEntry != null)
		{
			string sha = fileEntry.Sha256;
			if (sha != null && sha.Length > 0)
			{
				if (fileEntry.State != null)
				{
					return null;
				}
				string text = Path.Combine(_backupRoot, fileEntry.Path);
				try
				{
					return (File.Exists(text) && new FileInfo(text).Length == fileEntry.Size) ? sha.ToLowerInvariant() : null;
				}
				catch
				{
					return null;
				}
			}
		}
		return null;
	}

	public Task<bool> RestoreFromCleanAsync(string gtaPath, CancellationToken ct)
	{
		return RestoreFromCleanAsync(gtaPath, ct, null);
	}

	public async Task<bool> RestoreFromCleanAsync(string gtaPath, CancellationToken ct, Action<int>? progressPercent)
	{
		string backupRoot = _backupRoot;
		Manifest manifest = ReadManifest(backupRoot);
		FileEntry cu = manifest?.Files.CleanUpdate;
		if (cu == null)
		{
			return false;
		}
		if (cu.State != null)
		{
			return false;
		}
		string cleanAbs = Path.Combine(backupRoot, cu.Path);
		if (!File.Exists(cleanAbs))
		{
			return false;
		}
		string workingUpdate = Path.Combine(gtaPath, "update\\update.rpf");
		if (await TryRestoreByRenameAsync(backupRoot, manifest, (Manifest m) => m.Files.CleanUpdate, workingUpdate, progressPercent))
		{
			return true;
		}
		await CopyFileAsync(cleanAbs, workingUpdate, progressPercent, ct, FileShare.Read, new CopyExpectation(cu.Size, cu.Sha256));
		return true;
	}

	public static Task CopyLargeFileAsync(string srcPath, string dstPath, Action<int>? progressPercent, CancellationToken ct, FileShare srcShare = FileShare.Read)
	{
		return CopyFileAsync(srcPath, dstPath, progressPercent, ct, srcShare);
	}

	internal static Task CopyVerifiedAsync(string srcPath, string dstPath, long size, string? sha256, Action<int>? progressPercent, CancellationToken ct)
	{
		return CopyFileAsync(srcPath, dstPath, progressPercent, ct, FileShare.Read, new CopyExpectation(size, sha256), gameFile: false);
	}

	public async Task<bool> RestoreCleanDlcAsync(string gtaPath, CancellationToken ct)
	{
		string backupRoot = _backupRoot;
		Manifest manifest = ReadManifest(backupRoot);
		FileEntry cd = manifest?.Files.CleanDlc;
		if (cd == null)
		{
			return false;
		}
		if (cd.State != null)
		{
			return false;
		}
		string cleanAbs = Path.Combine(backupRoot, cd.Path);
		if (!File.Exists(cleanAbs))
		{
			return false;
		}
		string workingDlc = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		Directory.CreateDirectory(Path.GetDirectoryName(workingDlc));
		if (await TryRestoreByRenameAsync(backupRoot, manifest, (Manifest m) => m.Files.CleanDlc, workingDlc, null))
		{
			return true;
		}
		await CopyFileAsync(cleanAbs, workingDlc, null, ct, FileShare.Read, new CopyExpectation(cd.Size, cd.Sha256));
		return true;
	}

	public async Task<bool> RestoreFromSnapshotAsync(string gtaPath, CancellationToken ct)
	{
		string backupRoot = _backupRoot;
		FileEntry fileEntry = ReadManifest(backupRoot)?.Files.SnapshotUpdate;
		if (fileEntry == null)
		{
			return false;
		}
		string text = Path.Combine(backupRoot, fileEntry.Path);
		if (!File.Exists(text))
		{
			return false;
		}
		string dstPath = Path.Combine(gtaPath, "update\\update.rpf");
		await CopyFileAsync(text, dstPath, null, ct);
		return true;
	}

	private async Task<bool> TryRestoreByRenameAsync(string root, Manifest manifest, Func<Manifest, FileEntry?> slot, string livePath, Action<int>? progressPercent)
	{
		if (_legacyOnly || !GameBackupHome.IsHomePath(root))
		{
			return false;
		}
		FileEntry entry = slot(manifest);
		if (entry == null || entry.State != null || entry.Size <= 0 || string.IsNullOrWhiteSpace(entry.Sha256))
		{
			return false;
		}
		string abs = Path.Combine(root, entry.Path);
		FileInfo fileInfo = new FileInfo(abs);
		if (!fileInfo.Exists || fileInfo.Length != entry.Size)
		{
			return false;
		}
		if (!GameBackupHome.SameVolume(abs, livePath))
		{
			return false;
		}
		Stopwatch sw = Stopwatch.StartNew();
		lock (GameBackupHome.ManifestLock)
		{
			Manifest manifest2 = ReadManifest(root) ?? manifest;
			FileEntry fileEntry = slot(manifest2);
			if (fileEntry == null || !string.Equals(fileEntry.Path, entry.Path, StringComparison.OrdinalIgnoreCase) || fileEntry.State != null)
			{
				return false;
			}
			fileEntry.State = "refilling";
			WriteManifest(root, manifest2);
		}
		try
		{
			CoreReduxState.BeforeLegacyReplace(livePath);
			try
			{
				if (File.Exists(livePath))
				{
					File.SetAttributes(livePath, File.GetAttributes(livePath) & ~FileAttributes.ReadOnly);
				}
			}
			catch
			{
			}
			await Task.Run(() =>
			{
				FileSwap.MoveOverwriteWhenReleased(abs, livePath);
			}, CancellationToken.None);
		}
		catch
		{
			if (File.Exists(abs))
			{
				SetState(root, slot, entry.Path, null);
			}
			throw;
		}
		progressPercent?.Invoke(100);
		GameBackupHome.Write($"{Path.GetFileName(livePath)}: откат переименованием за {sw.ElapsedMilliseconds} мс, " + "чистая копия про запас - в фоне");
		StartRefill(root, slot, entry.Path, livePath, entry.Size, entry.Sha256);
		return true;
	}

	private void StartRefill(string root, Func<Manifest, FileEntry?> slot, string rel, string livePath, long size, string sha)
	{
		TaskCompletionSource gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		GameBackupHome.TrackRefill(gate.Task);
		Task.Run(async () =>
		{
			try
			{
				await RefillAsync(root, slot, rel, livePath, size, sha, CancellationToken.None);
			}
			catch (Exception ex)
			{
				GameBackupHome.Write("докопия " + rel + " упала: " + ex.Message);
			}
			finally
			{
				gate.TrySetResult();
			}
		});
	}

	private async Task RefillAsync(string root, Func<Manifest, FileEntry?> slot, string rel, string livePath, long size, string sha, CancellationToken ct)
	{
		string abs = Path.Combine(root, rel);
		CopyExpectation expect = new CopyExpectation(size, sha);
		Stopwatch sw = Stopwatch.StartNew();
		bool ok = false;
		if (File.Exists(abs))
		{
			try
			{
				(string, long) tuple = await ComputeSha256Async(abs, null, ct);
				string item = tuple.Item1;
				long item2 = tuple.Item2;
				ok = item2 == size && string.Equals(item, sha, StringComparison.OrdinalIgnoreCase);
				if (!ok)
				{
					GameBackupHome.Write(rel + ": недописанная копия (SHA не тот) - копирую заново");
					File.Delete(abs);
				}
			}
			catch (IOException ex)
			{
				GameBackupHome.Write(rel + ": сверка копии сорвалась (" + ex.Message + ")");
			}
		}
		if (!ok && File.Exists(livePath))
		{
			try
			{
				await CopyFileAsync(livePath, abs, null, ct, FileShare.Read, expect, gameFile: false);
				ok = true;
			}
			catch (CleanBackupMismatchException)
			{
				GameBackupHome.Write(Path.GetFileName(livePath) + ": живой файл уже не чистый - беру чистую копию из облака");
			}
		}
		if (!ok)
		{
			ok = await TryRefillFromCloudAsync(root, slot, abs, expect, ct);
		}
		SetState(root, slot, rel, ok ? null : "missing");
		GameBackupHome.Write(ok ? $"{rel}: чистая копия рядом с игрой снова на месте ({sw.Elapsed.TotalSeconds:0.0} с)" : (rel + ": чистую копию вернуть не вышло - её возьмёт следующий бэкап"));
		try
		{
			await LiveFileGuard.EnsureSingleLinkAsync(livePath, ct);
		}
		catch (Exception ex3)
		{
			GameBackupHome.Write(Path.GetFileName(livePath) + ": разрыв ссылки отложен до записи (" + ex3.Message + ")");
		}
	}

	private async Task<bool> TryRefillFromCloudAsync(string root, Func<Manifest, FileEntry?> slot, string abs, CopyExpectation expect, CancellationToken ct)
	{
		_ = 3;
		try
		{
			Manifest manifest = ReadManifest(root);
			if (manifest == null)
			{
				return false;
			}
			Stream stream = ((slot(manifest) != manifest.Files.CleanUpdate) ? (await _source.GetCleanDlcRpfAsync(null, ct)) : (await _source.GetCleanUpdateRpfAsync(manifest.ExeVersion, null, ct)));
			Stream stream2 = stream;
			using (stream2)
			{
				await StreamToFileAsync(stream2, abs, null, ct);
			}
			(string, long) tuple = await ComputeSha256Async(abs, null, ct);
			var (a, _) = tuple;
			if (tuple.Item2 == expect.Size && string.Equals(a, expect.Sha256, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			GameBackupHome.Write(Path.GetFileName(abs) + ": копия из облака не сошлась с манифестом - выброшена");
			try
			{
				File.Delete(abs);
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			GameBackupHome.Write(Path.GetFileName(abs) + ": облако не отдало чистую копию (" + ex.Message + ")");
		}
		return false;
	}

	private void SetState(string root, Func<Manifest, FileEntry?> slot, string rel, string? state)
	{
		lock (GameBackupHome.ManifestLock)
		{
			Manifest manifest = ReadManifest(root);
			FileEntry fileEntry = ((manifest == null) ? null : slot(manifest));
			if (manifest != null && fileEntry != null && string.Equals(fileEntry.Path, rel, StringComparison.OrdinalIgnoreCase))
			{
				fileEntry.State = state;
				WriteManifest(root, manifest);
			}
		}
	}

	public async Task RecoverGameHomeAsync(string gtaPath, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			if (_legacyOnly)
			{
				return;
			}
			string gta = GameBackupHome.ActiveGtaPath;
			if (gta == null || !GameBackupHome.SamePath(gta, gtaPath))
			{
				return;
			}
			string root = GameBackupHome.HomeFor(gta);
			if (!File.Exists(Path.Combine(root, "manifest.json")))
			{
				string manifestMirror = GameBackupHome.ReadPointer().ManifestMirror;
				if (manifestMirror == null)
				{
					return;
				}
				Manifest manifest = JsonSerializer.Deserialize<Manifest>(manifestMirror, ManifestJson);
				if (manifest == null)
				{
					return;
				}
				Directory.CreateDirectory(root);
				GameBackupHome.Write("папки бэкапов рядом с игрой нет (переустановка или проверка игры магазином?) - манифест восстановлен из копии в общей папке");
				FeatureLog.Write("game-backup", "папка рядом с игрой пропала, манифест восстановлен из копии");
				foreach (FileEntry item3 in Entries(manifest))
				{
					if (!File.Exists(Path.Combine(root, item3.Path)))
					{
						item3.State = "missing";
					}
				}
				lock (GameBackupHome.ManifestLock)
				{
					WriteManifest(root, manifest);
				}
				await GameBackupMigration.RecoverLostFromLegacyAsync(root, ct);
			}
			Manifest manifest2 = ReadManifest(root);
			if (manifest2 == null)
			{
				return;
			}
			(Func<Manifest, FileEntry>, string)[] array = new (Func<Manifest, FileEntry>, string)[2]
			{
				((Manifest x) => x.Files.CleanUpdate, "update\\update.rpf"),
				((Manifest x) => x.Files.CleanDlc, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf")
			};
			for (int num = 0; num < array.Length; num++)
			{
				(Func<Manifest, FileEntry>, string) tuple = array[num];
				Func<Manifest, FileEntry> item = tuple.Item1;
				string item2 = tuple.Item2;
				FileEntry fileEntry = item(manifest2);
				if (fileEntry == null || fileEntry.Size <= 0 || string.IsNullOrWhiteSpace(fileEntry.Sha256))
				{
					continue;
				}
				bool flag = File.Exists(Path.Combine(root, fileEntry.Path));
				if (!((fileEntry.State == null) & flag))
				{
					if (fileEntry.State == null)
					{
						SetState(root, item, fileEntry.Path, "refilling");
					}
					GameBackupHome.Write(fileEntry.Path + ": довожу чистую копию рядом с игрой (" + (fileEntry.State ?? "файла нет") + ")");
					StartRefill(root, item, fileEntry.Path, Path.Combine(gta, item2), fileEntry.Size, fileEntry.Sha256);
				}
			}
		}
		catch (Exception ex)
		{
			GameBackupHome.Write("проверка папки рядом с игрой упала: " + ex.Message);
		}
	}

	internal static IEnumerable<FileEntry> Entries(Manifest m)
	{
		FileEntry[] array = new FileEntry[4]
		{
			m.Files.CleanUpdate,
			m.Files.SnapshotUpdate,
			m.Files.CleanDlc,
			m.Files.SnapshotDlc
		};
		foreach (FileEntry fileEntry in array)
		{
			if (fileEntry != null)
			{
				yield return fileEntry;
			}
		}
	}

	private static string WriterTag()
	{
		Version version = Assembly.GetEntryAssembly()?.GetName().Version;
		return (((object)version == null) ? "?" : $"{version.Major}.{version.Minor}.{version.Build}") + " public";
	}

	private static void Report(IProgress<BackupProgress> p, string phase, int percent, string? fileName = null, long? processed = null, long? total = null)
	{
		p.Report(new BackupProgress(phase, percent, fileName, processed, total, null, null));
	}

	private static async Task<(string sha256, long size)> ComputeSha256Async(string path, Action<int>? progressPercent, CancellationToken ct)
	{
		using SHA256 sha = SHA256.Create();
		(string sha256, long size) result;
		await using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
		{
			long size = fs.Length;
			byte[] buffer = new byte[65536];
			long total = 0L;
			int lastReport = -1;
			int num;
			while ((num = await fs.ReadAsync(buffer.AsMemory(0, 65536), ct)) > 0)
			{
				sha.TransformBlock(buffer, 0, num, null, 0);
				total += num;
				int num2 = (int)((size == 0L) ? 100 : (total * 100 / size));
				if (num2 != lastReport && num2 % 4 == 0)
				{
					progressPercent?.Invoke(num2);
					lastReport = num2;
				}
			}
			sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
			string item = Convert.ToHexString(sha.Hash).ToLowerInvariant();
			progressPercent?.Invoke(100);
			result = (sha256: item, size: size);
		}
		return result;
	}

	private static async Task CopyFileAsync(string srcPath, string dstPath, Action<int>? progressPercent, CancellationToken ct, FileShare srcShare = FileShare.Read, CopyExpectation? expect = null, bool gameFile = true)
	{
		if ((object)expect != null && expect.Size > 0 && new FileInfo(srcPath).Length != expect.Size)
		{
			throw CleanBackupMismatch(srcPath, $"size {new FileInfo(srcPath).Length} ≠ {expect.Size}");
		}
		Directory.CreateDirectory(Path.GetDirectoryName(dstPath));
		string tempPath = dstPath + ".restoring";
		try
		{
			await using FileStream src = new FileStream(srcPath, FileMode.Open, FileAccess.Read, srcShare, 4194304, FileOptions.Asynchronous | FileOptions.SequentialScan);
			using DiskPacer pacer = DiskGovernor.Shared.Begin(new string[2] { srcPath, dstPath }, Path.GetFileName(dstPath));
			await using (FileStream dst = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4194304, FileOptions.WriteThrough | FileOptions.Asynchronous))
			{
				long size = src.Length;
				byte[] buffer = new byte[4194304];
				long total = 0L;
				int lastReport = -1;
				using IncrementalHash hash = (string.IsNullOrWhiteSpace(expect?.Sha256) ? null : IncrementalHash.CreateHash(HashAlgorithmName.SHA256));
				while (true)
				{
					int num;
					int read = (num = await src.ReadAsync(buffer.AsMemory(0, 4194304), ct));
					if (num <= 0)
					{
						break;
					}
					await dst.WriteAsync(buffer.AsMemory(0, read), ct);
					hash?.AppendData(buffer, 0, read);
					total += read;
					await pacer.PaceAsync(read, ct);
					int num2 = (int)((size == 0L) ? 100 : (total * 100 / size));
					if (num2 != lastReport && num2 % 4 == 0)
					{
						progressPercent?.Invoke(num2);
						lastReport = num2;
					}
				}
				await dst.FlushAsync(ct);
				dst.Flush(flushToDisk: true);
				if (hash != null)
				{
					string text = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
					if (!string.Equals(text, expect.Sha256, StringComparison.OrdinalIgnoreCase))
					{
						throw CleanBackupMismatch(srcPath, "SHA-256 " + text.Substring(0, 16) + " ≠ " + expect.Sha256.Substring(0, Math.Min(16, expect.Sha256.Length)));
					}
				}
			}
			if (gameFile)
			{
				CoreReduxState.BeforeLegacyReplace(dstPath);
			}
			await Task.Run(() =>
			{
				FileSwap.MoveOverwriteWhenReleased(tempPath, dstPath);
			}, CancellationToken.None);
			progressPercent?.Invoke(100);
		}
		catch
		{
			await Task.Run(() => FileSwap.DeleteWhenReleased(tempPath), CancellationToken.None);
			throw;
		}
	}

	private static CleanBackupMismatchException CleanBackupMismatch(string backupPath, string detail)
	{
		Trace.WriteLine($"[backup] {backupPath}: копия не сходится с манифестом ({detail}) - файл игры не тронут");
		return new CleanBackupMismatchException(backupPath, detail);
	}

	private static async Task StreamToFileAsync(Stream src, string dstPath, Action<int>? progressPercent, CancellationToken ct)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(dstPath));
		string tempPath = dstPath + ".partial";
		byte[] buffer = new byte[65536];
		long total = 0L;
		long? expected = TryGetStreamLength(src);
		try
		{
			using DiskPacer pacer = DiskGovernor.Shared.Begin(dstPath, Path.GetFileName(dstPath));
			await using (FileStream dst = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
			{
				int lastReport = -1;
				while (true)
				{
					int num;
					int read = (num = await src.ReadAsync(buffer.AsMemory(0, 65536), ct));
					if (num <= 0)
					{
						break;
					}
					await dst.WriteAsync(buffer.AsMemory(0, read), ct);
					total += read;
					await pacer.PaceAsync(read, ct);
					if (!expected.HasValue)
					{
						continue;
					}
					long valueOrDefault = expected.GetValueOrDefault();
					if (valueOrDefault > 0)
					{
						int num2 = (int)(total * 100 / valueOrDefault);
						if (num2 != lastReport && num2 % 2 == 0)
						{
							progressPercent?.Invoke(num2);
							lastReport = num2;
						}
					}
				}
				await dst.FlushAsync(ct);
				dst.Flush(flushToDisk: true);
			}
			progressPercent?.Invoke(100);
			await Task.Run(() =>
			{
				FileSwap.MoveOverwriteWhenReleased(tempPath, dstPath);
			}, CancellationToken.None);
		}
		catch
		{
			await Task.Run(() => FileSwap.DeleteWhenReleased(tempPath), CancellationToken.None);
			throw;
		}
	}

	private static long? TryGetStreamLength(Stream stream)
	{
		try
		{
			long length = stream.Length;
			return (length > 0) ? new long?(length) : ((long?)null);
		}
		catch
		{
			return null;
		}
	}

	private static bool IsDiskFull(IOException ex)
	{
		int num = ex.HResult & 0xFFFF;
		if (num != 112)
		{
			return num == 39;
		}
		return true;
	}

	private static bool IsSharingViolation(IOException ex)
	{
		int num = ex.HResult & 0xFFFF;
		if (num != 32)
		{
			return num == 33;
		}
		return true;
	}

	private static async Task RetryOnSharingViolationAsync(Func<Task> op, CancellationToken ct, int maxAttempts = 4)
	{
		IOException last = null;
		for (int attempt = 0; attempt < maxAttempts; attempt++)
		{
			try
			{
				await op();
				return;
			}
			catch (IOException ex) when (IsSharingViolation(ex) && !IsDiskFull(ex))
			{
				last = ex;
				if (attempt != maxAttempts - 1)
				{
					await Task.Delay(300 * (1 << attempt), ct);
					continue;
				}
			}
			break;
		}
		throw last;
	}

	private void PruneBackupDirs(string root, Manifest current)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		FileEntry[] array = new FileEntry[4]
		{
			current.Files.CleanUpdate,
			current.Files.CleanDlc,
			current.Files.SnapshotUpdate,
			current.Files.SnapshotDlc
		};
		foreach (FileEntry fileEntry in array)
		{
			if (fileEntry != null)
			{
				string path = fileEntry.Path;
				if (path != null)
				{
					hashSet.Add(Path.GetFullPath(Path.Combine(root, path)));
				}
			}
		}
		string[] array2 = new string[2]
		{
			Path.Combine(root, "clean"),
			Path.Combine(root, "snapshot")
		};
		foreach (string path2 in array2)
		{
			try
			{
				if (!Directory.Exists(path2))
				{
					continue;
				}
				List<FileInfo> list = (from f in Directory.GetFiles(path2)
					select new FileInfo(f) into fi
					orderby fi.LastWriteTimeUtc descending
					select fi).ToList();
				int num = 0;
				foreach (FileInfo item in list)
				{
					string fullPath = Path.GetFullPath(item.FullName);
					if (hashSet.Contains(fullPath) || num < 3)
					{
						num++;
						continue;
					}
					try
					{
						_ = item.Length / 1048576;
						item.Delete();
					}
					catch (Exception)
					{
					}
				}
			}
			catch (Exception)
			{
			}
		}
	}

	private FileEntry? KeepAliveEntry(string root, string relPath, FileEntry? fresh, FileEntry? previous)
	{
		if (fresh != null)
		{
			return fresh;
		}
		try
		{
			FileInfo fileInfo = new FileInfo(Path.Combine(root, relPath));
			if (!fileInfo.Exists || fileInfo.Length == 0L)
			{
				return null;
			}
			if (previous != null && string.Equals(previous.Path, relPath, StringComparison.OrdinalIgnoreCase) && (previous.Size == 0L || previous.Size == fileInfo.Length))
			{
				return previous;
			}
			return new FileEntry
			{
				Path = relPath,
				Size = fileInfo.Length,
				CreatedAt = fileInfo.LastWriteTimeUtc
			};
		}
		catch (Exception)
		{
			return previous;
		}
	}

	private Manifest? ReadManifest()
	{
		return ReadManifest(_backupRoot);
	}

	internal static Manifest? ReadManifest(string root)
	{
		try
		{
			return AtomicFile.ReadJson<Manifest>(Path.Combine(root, "manifest.json"), ManifestJson);
		}
		catch
		{
			return null;
		}
	}

	internal static void WriteManifest(string root, Manifest m)
	{
		string text = JsonSerializer.Serialize(m, ManifestJson);
		Directory.CreateDirectory(root);
		AtomicFile.WriteAllText(Path.Combine(root, "manifest.json"), text);
		if (GameBackupHome.IsHomePath(root))
		{
			GameBackupHome.MirrorManifest(text);
		}
	}

	private static void TryLinkCleanFromOtherBranch(string rel, string abs, long? size, string? sha)
	{
		if (!File.Exists(abs))
		{
			string text = GameOwnership.FindOtherClean(rel, size, sha);
			if (text != null)
			{
				GameOwnership.TryHardLink(text, abs);
			}
		}
	}
}
