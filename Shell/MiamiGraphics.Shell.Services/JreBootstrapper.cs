using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Bridge;

namespace MiamiGraphics.Shell.Services;

public sealed class JreBootstrapper
{
	public sealed record EnsureResult(bool Success, bool AlreadyInstalled, string JrePath, long DownloadedBytes, string? ErrorMessage, bool Remembered = false);

	private const string JreZipUrl = "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsJre_1.0.0.zip";

	private const string JreSha256 = "C96194118CFEAEB205C1782DFC87E8B6ACA7A7EF8448F0E188AB946B232C6435";

	private static readonly OnDemandInstallGate _session = new OnDemandInstallGate();

	private static string AdditionalsDir => Path.Combine(AppContext.BaseDirectory, "additionals");

	private static string JreDir => Path.Combine(AdditionalsDir, "jre");

	private static string JavaExePath => Path.Combine(JreDir, "bin", "java.exe");

	public static string? SessionRefusal => _session.Refusal;

	public static string JavaExe => JavaExePath;

	private static bool DevLayout => false;

	public async Task<EnsureResult> EnsureInstalledAsync(IProgress<(string Phase, double Percent)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		EnsureResult last = null;
		OnDemandInstallGate.Outcome outcome = await _session.EnsureAsync(IsAlreadyInstalled, async (CancellationToken c) =>
		{
			last = await EnsureInstalledCoreAsync(progress, c);
			return new OnDemandInstallGate.Attempt(last.Success, last.DownloadedBytes, last.ErrorMessage);
		}, (string why) =>
		{
			SessionLog.Warn("jre", $"установка JRE не прошла после скачивания - до перезапуска лаунчера заново не качаю: {why} ({JreDir})");
			DownloadLog.Write("verify", "jre: установка не прошла после скачивания, повтор - после перезапуска лаунчера: " + why);
		}, ct);
		if (outcome.Success)
		{
			return last ?? new EnsureResult(Success: true, outcome.AlreadyInstalled, JreDir, 0L, null);
		}
		string text = outcome.Error ?? "unknown error";
		if (outcome.Remembered)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, 0L, Loc.T("jre.refusedEarlier", ("reason", text)), Remembered: true);
		}
		if (outcome.DownloadedBytes > 0)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, outcome.DownloadedBytes, Loc.T("jre.refusedAfterDownload", ("reason", text)));
		}
		SessionLog.Warn("jre", "JRE не скачалась: " + text);
		return last ?? new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, 0L, text);
	}

	private async Task<EnsureResult> EnsureInstalledCoreAsync(IProgress<(string Phase, double Percent)>? progress, CancellationToken ct)
	{
		progress?.Report(("downloading", 0.0));
		Directory.CreateDirectory(AdditionalsDir);
		using ProtectedExecDir.Scratch scratch = ProtectedExecDir.CreateScratch("jre");
		if (scratch == null)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, 0L, "Download failed: could not create a protected temp folder (see session log)");
		}
		string tmpZip = Path.Combine(scratch.Path, "Jre.tmp.zip");
		long downloaded;
		try
		{
			long lastPct = -1L;
			await AppBridge.DownloadViaMirrorAsync("https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsJre_1.0.0.zip", tmpZip, (long done, long total) =>
			{
				if (total > 0)
				{
					long num = done * 100 / total;
					if (num != lastPct)
					{
						lastPct = num;
						progress?.Report(("downloading", num));
					}
				}
			}, ct);
			downloaded = new FileInfo(tmpZip).Length;
		}
		catch (Exception ex)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, 0L, "Download failed: " + ex.Message);
		}
		progress?.Report(("verifying", 0.0));
		FileStream zipHold;
		try
		{
			zipHold = new FileStream(tmpZip, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		}
		catch (Exception ex2)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, "SHA-256 check failed: " + ex2.Message);
		}
		try
		{
			try
			{
				if (!string.Equals(await Task.Run(() => ComputeSha256(zipHold), ct), "C96194118CFEAEB205C1782DFC87E8B6ACA7A7EF8448F0E188AB946B232C6435", StringComparison.OrdinalIgnoreCase))
				{
					zipHold.Dispose();
					try
					{
						File.Delete(tmpZip);
					}
					catch
					{
					}
					return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, Loc.T("jre.zipShaMismatch"));
				}
			}
			catch (Exception ex3)
			{
				return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, "SHA-256 check failed: " + ex3.Message);
			}
			progress?.Report(("extracting", 0.0));
			try
			{
				using ProtectedExecDir.Hold hold = (DevLayout ? null : ProtectedExecDir.CreateFresh(JreDir, "jre"));
				if (DevLayout)
				{
					if (!ProtectedExecDir.Wipe(JreDir, "jre"))
					{
						return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, "Extract failed: old jre folder is in use");
					}
					Directory.CreateDirectory(JreDir);
				}
				else if (hold == null)
				{
					return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, "Extract failed: could not recreate a protected jre folder (old one is in use or protection failed, see session log)");
				}
				zipHold.Position = 0L;
				await Task.Run(() =>
				{
					using ZipArchive archive = new ZipArchive(zipHold, ZipArchiveMode.Read, leaveOpen: true);
					string rootPrefix = ProtectedExecDir.FindRootPrefix(archive, "bin/java.exe") ?? throw new InvalidDataException("bin/java.exe not found in the JRE archive");
					ProtectedExecDir.ExtractZip(archive, JreDir, rootPrefix, ct);
				}, ct);
				if (hold != null && !ProtectedExecDir.FinishFresh(hold, "jre", out string why))
				{
					return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, "Extract failed: the extracted jre folder did not pass the protection check: " + why);
				}
			}
			catch (Exception ex4)
			{
				return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, "Extract failed: " + ex4.GetType().Name + ": " + ex4.Message);
			}
		}
		finally
		{
			zipHold.Dispose();
		}
		try
		{
			File.Delete(tmpZip);
		}
		catch
		{
		}
		if (!DevLayout && !ProtectedExecDir.IsTrusted(JreDir, "jre", out string why2))
		{
			SessionLog.Warn("protect", "jre: после распаковки папка не прошла проверку защиты лаунчера (" + why2 + ") - java.exe не запускаю: " + JreDir);
			return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, "Extract failed: the extracted jre folder did not pass the protection check: " + why2);
		}
		if (!IsAlreadyInstalled())
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, JreDir, downloaded, Loc.T("jre.extractedButJavaMissing"));
		}
		progress?.Report(("done", 100.0));
		return new EnsureResult(Success: true, AlreadyInstalled: false, JreDir, downloaded, null);
	}

	public static bool IsAlreadyInstalled()
	{
		if (File.Exists(JavaExePath))
		{
			if (!DevLayout)
			{
				return ProtectedExecDir.IsTrusted(JreDir, "jre");
			}
			return true;
		}
		return false;
	}

	public static string? TrustedJavaExe()
	{
		if (!IsAlreadyInstalled())
		{
			return null;
		}
		return JavaExePath;
	}

	private static string ComputeSha256(Stream stream)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(stream));
	}
}
