using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;
using MiamiGraphics.Core.Update;
using MiamiGraphics.Shell.Bridge;

namespace MiamiGraphics.Shell.Services;

public sealed class DeltaUpdater
{
	private const int MaxDeltaFiles = 100;

	private const int DeltaParallelism = 4;

	public const string NewSuffix = ".dnew";

	public const string OldSuffix = ".dold";

	public static string AppDir
	{
		get
		{
			string text = Process.GetCurrentProcess().MainModule?.FileName;
			string text2;
			if (!string.IsNullOrEmpty(text))
			{
				text2 = Path.GetDirectoryName(text);
				if (text2 == null)
				{
					return AppContext.BaseDirectory;
				}
			}
			else
			{
				text2 = AppContext.BaseDirectory;
			}
			return text2;
		}
	}

	public static string InstalledManifestPath => Path.Combine(AppDir, "installed_manifest.json");

	private static string UpdatesRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "updates");

	public async Task<DeltaUpdateResult> TryUpdateAsync(string targetVersion, string manifestUrl, string? manifestSha256, Action<int, string>? onProgress, CancellationToken ct = default(CancellationToken))
	{
		string stagingDir = null;
		List<(AppManifestFile File, string Dest)> jobs;
		long total;
		long done;
		int filesDone;
		long[] inFlight;
		int lastPct;
		int lastFiles;
		try
		{
			if (string.IsNullOrWhiteSpace(manifestUrl))
			{
				return DeltaUpdateResult.Fail("no manifest url");
			}
			string appDir = AppDir;
			if (!Directory.Exists(appDir) || !CanWrite(appDir))
			{
				return DeltaUpdateResult.Fail("app dir not writable: " + appDir);
			}
			if (!IsSha256Hex(manifestSha256))
			{
				SessionLog.Warn("app-update", "delta отклонена: у версии " + targetVersion + " в app_versions нет корректного manifest_sha256 - уходим на полный инсталлер");
				return DeltaUpdateResult.Fail("no manifest sha256 in app_versions");
			}
			onProgress?.Invoke(2, Loc.T("update.checkingUpdate"));
			string text = Path.Combine(UpdatesRoot, "work");
			Directory.CreateDirectory(text);
			string manifestTmp = Path.Combine(text, "manifest_" + Sanitize(targetVersion) + ".json");
			await AppBridge.DownloadViaMirrorAsync(manifestUrl, manifestTmp, null, ct).ConfigureAwait(continueOnCapturedContext: false);
			string value = manifestSha256.Trim();
			string text2 = Sha256File(manifestTmp);
			if (!text2.Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				SafeDeleteFile(manifestTmp);
				SessionLog.Error("app-update", $"delta отклонена: манифест {manifestUrl} не совпал с эталоном app_versions (ждали {value}, получили {text2})");
				return DeltaUpdateResult.Fail("manifest sha mismatch");
			}
			string full = await File.ReadAllTextAsync(manifestTmp, ct).ConfigureAwait(continueOnCapturedContext: false);
			AppManifest target = AppManifest.FromJson(full);
			if (target == null || target.Files.Count == 0 || string.IsNullOrWhiteSpace(target.BlobBaseUrl))
			{
				return DeltaUpdateResult.Fail("target manifest invalid");
			}
			AppManifest appManifest = AppManifest.Load(InstalledManifestPath);
			bool authenticBaseline = appManifest != null;
			if (appManifest == null)
			{
				onProgress?.Invoke(6, Loc.T("update.verifyingInstalledFiles"));
				appManifest = await Task.Run(() => AppManifest.ComputeFromDirectory(appDir), ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			ManifestDiff diff = AppManifest.Diff(appManifest, target);
			if (diff.IsEmpty)
			{
				TrySave(target, InstalledManifestPath);
				return new DeltaUpdateResult
				{
					NoOp = true
				};
			}
			if (diff.ToDownload.Count > 100)
			{
				SessionLog.Info("app-update", $"delta: к {targetVersion} меняется {diff.ToDownload.Count} файл(ов), порог {100} - уходим на полный инсталлер");
				return DeltaUpdateResult.Fail($"delta too large: {diff.ToDownload.Count} files");
			}
			string staging = Path.Combine(UpdatesRoot, "staging", Sanitize(targetVersion));
			SafeDeleteDir(staging);
			if (Directory.Exists(staging))
			{
				SessionLog.Error("app-update", "delta отклонена: не удалось очистить каталог сборки " + staging);
				return DeltaUpdateResult.Fail("staging dir not clean");
			}
			Directory.CreateDirectory(staging);
			stagingDir = staging;
			jobs = new List<(AppManifestFile, string)>(diff.ToDownload.Count);
			foreach (AppManifestFile item in diff.ToDownload)
			{
				if (!TryResolveInside(staging, item.Path, out string full2))
				{
					SafeDeleteDir(staging);
					SessionLog.Error("app-update", "delta отклонена: недопустимый путь в манифесте: " + item.Path);
					return DeltaUpdateResult.Fail("bad path in manifest: " + item.Path);
				}
				Directory.CreateDirectory(Path.GetDirectoryName(full2));
				jobs.Add((item, full2));
			}
			total = Math.Max(1L, diff.DownloadBytes);
			done = 0L;
			filesDone = 0;
			inFlight = new long[jobs.Count];
			object progressGate = new object();
			lastPct = -1;
			lastFiles = -1;
			Exception failure = null;
			CancellationTokenSource dlCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			SemaphoreSlim slots;
			try
			{
				slots = new SemaphoreSlim(4);
				try
				{
					await Task.WhenAll(Enumerable.Range(0, jobs.Count).Select((Func<int, Task>)(async (int i) =>
					{
						try
						{
							await DownloadOne(i).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException) when (dlCts.IsCancellationRequested)
						{
						}
						catch (Exception ex4)
						{
							lock (progressGate)
							{
								if (failure == null)
								{
									failure = ex4;
								}
							}
							dlCts.Cancel();
						}
					}))).ConfigureAwait(continueOnCapturedContext: false);
				}
				finally
				{
					if (slots != null)
					{
						((IDisposable)slots).Dispose();
					}
				}
			}
			finally
			{
				if (dlCts != null)
				{
					((IDisposable)dlCts).Dispose();
				}
			}
			ct.ThrowIfCancellationRequested();
			if (failure != null)
			{
				ExceptionDispatchInfo.Throw(failure);
			}
			onProgress?.Invoke(92, Loc.T("update.applyingUpdate"));
			string text3 = VerifyStagingAgainstManifest(staging, target);
			if (text3 != null)
			{
				SafeDeleteDir(staging);
				SessionLog.Error("app-update", "delta отклонена перед раскладкой: " + text3);
				return DeltaUpdateResult.Fail(text3);
			}
			target.Save(Path.Combine(staging, "manifest.json"));
			IReadOnlyList<string> readOnlyList2;
			if (!authenticBaseline)
			{
				IReadOnlyList<string> readOnlyList = new List<string>();
				readOnlyList2 = readOnlyList;
			}
			else
			{
				readOnlyList2 = diff.ToDelete;
			}
			IReadOnlyList<string> deletes = readOnlyList2;
			foreach (string item2 in deletes)
			{
				if (!TryResolveInside(appDir, item2, out full))
				{
					SafeDeleteDir(staging);
					SessionLog.Error("app-update", "delta отклонена: недопустимый путь в списке удаления: " + item2);
					return DeltaUpdateResult.Fail("bad delete path in manifest: " + item2);
				}
			}
			await File.WriteAllLinesAsync(Path.Combine(staging, "__delete.txt"), deletes, ct).ConfigureAwait(continueOnCapturedContext: false);
			string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? Path.Combine(appDir, "Miami Graphics.exe");
			string fromVersion = AppBackup.ReadAppVersion(appDir);
			string text4 = AppBackup.Create(appDir, (string m) =>
			{
				SessionLog.Info("app-update", m);
			});
			if (text4 != null)
			{
				SessionLog.Warn("app-update", "delta: резервная копия не снята (" + text4 + ") - обновляю без отката");
			}
			string text5 = ApplyStagedInProcess(staging, appDir, deletes, target);
			if (text5 != null)
			{
				SafeDeleteDir(staging);
				SessionLog.Error("app-update", "delta не разложилась (" + targetVersion + ") - уходим на полный инсталлер: " + text5);
				return DeltaUpdateResult.Fail(text5);
			}
			BootTrial.ClearBootOk();
			DateTime utcNow = DateTime.UtcNow;
			int? newPid = RelaunchAfterApply(exePath, Environment.ProcessId);
			if (text4 == null)
			{
				StartBootWatcher(appDir, targetVersion, fromVersion, newPid, utcNow);
			}
			SafeDeleteDir(staging);
			return new DeltaUpdateResult
			{
				Applying = true,
				DownloadedBytes = done,
				FilesChanged = diff.ToDownload.Count
			};
			async Task DownloadOne(int i)
			{
				var (f, dest) = jobs[i];
				await slots.WaitAsync(dlCts.Token).ConfigureAwait(continueOnCapturedContext: false);
				try
				{
					await AppBridge.DownloadViaMirrorAsync(target.BlobUrl(f), dest, (long recv, long _) =>
					{
						lock (progressGate)
						{
							inFlight[i] = recv;
							Report();
						}
					}, dlCts.Token).ConfigureAwait(continueOnCapturedContext: false);
					string text6 = Sha256File(dest);
					if (!text6.Equals(f.Sha256, StringComparison.OrdinalIgnoreCase))
					{
						SessionLog.Error("app-update", $"delta отклонена: блоб {f.Path} не совпал с манифестом (ждали {f.Sha256}, получили {text6})");
						throw new InvalidDataException("blob sha mismatch for " + f.Path);
					}
					lock (progressGate)
					{
						inFlight[i] = 0L;
						done += f.Size;
						int num = filesDone;
						filesDone = num + 1;
						Report();
					}
				}
				finally
				{
					slots.Release();
				}
			}
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			if (stagingDir != null)
			{
				SafeDeleteDir(stagingDir);
			}
			return DeltaUpdateResult.Fail("cancelled");
		}
		catch (Exception ex2)
		{
			if (stagingDir != null)
			{
				SafeDeleteDir(stagingDir);
			}
			SessionLog.Error("app-update", "delta сорвалась (" + targetVersion + ") - уходим на полный инсталлер", ex2);
			return DeltaUpdateResult.Fail(ex2.Message);
		}
		void Report()
		{
			long num = 0L;
			long[] array = inFlight;
			foreach (long num2 in array)
			{
				num += num2;
			}
			int num3 = Math.Clamp(8 + (int)((double)(done + num) * 82.0 / (double)total), 8, 90);
			if (num3 != lastPct || filesDone != lastFiles)
			{
				lastPct = num3;
				lastFiles = filesDone;
				onProgress?.Invoke(num3, Loc.T("update.downloadingUpdate", ("index", filesDone), ("total", jobs.Count)));
			}
		}
	}

	private static string? ApplyStagedInProcess(string staging, string appDir, IReadOnlyList<string> deletes, AppManifest manifest)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (AppManifestFile file in manifest.Files)
		{
			dictionary[AppManifest.NormalizePath(file.Path)] = file.Sha256;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "manifest.json", "__delete.txt" };
		List<(string, string, string)> list = new List<(string, string, string)>();
		foreach (string item2 in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
		{
			string relativePath = Path.GetRelativePath(staging, item2);
			if (!hashSet.Contains(relativePath))
			{
				if (!TryResolveInside(appDir, relativePath, out string full))
				{
					return "недопустимый путь в staging: " + relativePath;
				}
				if (!dictionary.TryGetValue(AppManifest.NormalizePath(relativePath), out var value))
				{
					return "в сборке лишний файл: " + relativePath;
				}
				list.Add((item2, full, value));
			}
		}
		try
		{
			foreach (var (sourceFileName, text, value2) in list)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				File.Copy(sourceFileName, text + ".dnew", overwrite: true);
				if (!Sha256File(text + ".dnew").Equals(value2, StringComparison.OrdinalIgnoreCase))
				{
					string relativePath2 = Path.GetRelativePath(appDir, text);
					SessionLog.Error("app-update", "delta: копия " + relativePath2 + " в папке приложения не совпала с манифестом - staging подменили?");
					throw new InvalidDataException("staged file changed before copy: " + relativePath2);
				}
			}
		}
		catch (Exception ex)
		{
			foreach (var item3 in list)
			{
				TryDelete(item3.Item2 + ".dnew");
			}
			WriteErrorMarker(Loc.T("update.deltaCopyFailed", ("error", ex.Message)));
			return "copy to app dir failed: " + ex.Message;
		}
		SessionLog.Info("app-update", $"delta: {list.Count} файл(ов) скопированы рядом с целью");
		List<string> list2 = new List<string>();
		try
		{
			foreach (var item4 in list)
			{
				string item = item4.Item2;
				if (File.Exists(item))
				{
					TryDelete(item + ".dold");
					File.Move(item, item + ".dold");
				}
				File.Move(item + ".dnew", item);
				list2.Add(item);
			}
			foreach (string delete in deletes)
			{
				if (TryResolveInside(appDir, delete, out string full2) && File.Exists(full2))
				{
					TryDelete(full2 + ".dold");
					try
					{
						File.Delete(full2);
					}
					catch
					{
						File.Move(full2, full2 + ".dold");
					}
				}
			}
		}
		catch (Exception ex2)
		{
			foreach (string item5 in list2)
			{
				try
				{
					if (File.Exists(item5 + ".dold"))
					{
						TryDelete(item5);
						File.Move(item5 + ".dold", item5);
					}
					else
					{
						TryDelete(item5);
					}
				}
				catch (Exception ex3)
				{
					SessionLog.Error("app-update", "delta: откат " + item5 + " не удался", ex3);
				}
			}
			foreach (var item6 in list)
			{
				TryDelete(item6.Item2 + ".dnew");
			}
			WriteErrorMarker(Loc.T("update.deltaSwapFailed", ("error", ex2.Message)));
			return "swap failed: " + ex2.Message;
		}
		try
		{
			manifest.Save(InstalledManifestPath);
		}
		catch (Exception ex4)
		{
			SessionLog.Error("app-update", "delta: манифест не повышен - следующий запуск пересчитает diff", ex4);
		}
		SessionLog.Info("app-update", $"delta: разложено {list2.Count} файл(ов), удалений {deletes.Count}");
		return null;
	}

	private static int? RelaunchAfterApply(string exePath, int ourPid)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = exePath,
				Arguments = $"--wait-pid={ourPid}",
				UseShellExecute = true,
				WorkingDirectory = (Path.GetDirectoryName(exePath) ?? AppDir)
			});
			SessionLog.Info("app-update", "delta: новый экземпляр запущен, ждёт нашего выхода");
			return process?.Id;
		}
		catch (Exception ex)
		{
			SessionLog.Error("app-update", "delta: перезапуск не удался - запусти лаунчер вручную", ex);
			return null;
		}
	}

	private static void StartBootWatcher(string appDir, string toVersion, string fromVersion, int? newPid, DateTime trialStartUtc)
	{
		string text = Path.Combine(AppBackup.PrevDirFor(appDir), "Miami Graphics.exe");
		try
		{
			if (!File.Exists(text))
			{
				SessionLog.Warn("app-update", "delta: в app.prev нет exe - сторож не запущен");
				return;
			}
			long value = new DateTimeOffset(trialStartUtc).ToUnixTimeMilliseconds();
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = text,
				Arguments = $"--update-watch --to=\"{toVersion}\" --from=\"{fromVersion}\" --watch-pid={newPid.GetValueOrDefault()} --since={value}",
				UseShellExecute = true,
				WorkingDirectory = Path.GetDirectoryName(text)
			});
			SessionLog.Info("app-update", $"delta: сторож пробы запущен (pid {process?.Id}), ждёт boot-ok {toVersion} до {(int)BootTrial.SlowPcCap.TotalSeconds} с");
		}
		catch (Exception ex)
		{
			SessionLog.Error("app-update", "delta: сторож пробы не запустился - обновление без отката", ex);
		}
	}

	public static void SweepDeltaLeftovers()
	{
		try
		{
			int num = 0;
			foreach (string item in Directory.EnumerateFiles(AppDir, "*", SearchOption.AllDirectories))
			{
				if (item.EndsWith(".dold", StringComparison.OrdinalIgnoreCase) || item.EndsWith(".dnew", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						File.Delete(item);
						num++;
					}
					catch
					{
					}
				}
			}
			if (num > 0)
			{
				SessionLog.Info("app-update", $"delta: подметено {num} остатков прошлой раскладки");
			}
		}
		catch (Exception)
		{
		}
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	private static void WriteErrorMarker(string text)
	{
		try
		{
			Directory.CreateDirectory(UpdatesRoot);
			File.WriteAllText(Path.Combine(UpdatesRoot, "last_update_error.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}");
		}
		catch
		{
		}
	}

	private static string Sanitize(string v)
	{
		return string.Concat((v ?? "").Select((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '.' || c == '_') ? true : false);
				flag = flag2;
			}
			return (!flag) ? '_' : c;
		}));
	}

	private static bool IsSha256Hex(string? value)
	{
		string text = value?.Trim();
		if (string.IsNullOrEmpty(text) || text.Length != 64)
		{
			return false;
		}
		string text2 = text;
		for (int i = 0; i < text2.Length; i++)
		{
			if (!char.IsAsciiHexDigit(text2[i]))
			{
				return false;
			}
		}
		return true;
	}

	private static bool TryResolveInside(string root, string relPath, out string full)
	{
		string error;
		return SafePath.TryResolveInside(root, relPath, out full, out error);
	}

	private static string? VerifyStagingAgainstManifest(string staging, AppManifest target)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (AppManifestFile file in target.Files)
		{
			dictionary[AppManifest.NormalizePath(file.Path)] = file.Sha256;
		}
		string relativeTo = Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar);
		foreach (string item in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
		{
			string text = AppManifest.NormalizePath(Path.GetRelativePath(relativeTo, item));
			if (!dictionary.TryGetValue(text, out var value))
			{
				return "в сборке лишний файл: " + text;
			}
			if (!Sha256File(item).Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				return "файл сборки " + text + " не совпал с манифестом";
			}
		}
		return null;
	}

	private static string Sha256File(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}

	private static bool CanWrite(string dir)
	{
		try
		{
			string path = Path.Combine(dir, ".mg_write_probe.tmp");
			File.WriteAllText(path, "x");
			File.Delete(path);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void TrySave(AppManifest m, string path)
	{
		try
		{
			m.Save(path);
		}
		catch
		{
		}
	}

	private static void SafeDeleteDir(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static void SafeDeleteFile(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}
}
