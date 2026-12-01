using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Shell.Services;

public sealed class RendererBootstrapper
{
	public sealed record EnsureResult(bool Success, bool AlreadyInstalled, string RendererPath, long DownloadedBytes, string? ErrorMessage);

	public sealed record ChromiumInstallResult(bool Success, bool AlreadyInstalled, string? ErrorMessage);

	public sealed record ProbeResult(string RendererPath, bool BaseDirExists, bool NodeExeExists, bool RenderJsExists, bool NodeModulesExists, long NodeModulesSizeMb, string? NodeVersion, string? NodeError, bool ChromiumInstalled, bool IsUsable)
	{
		public string Summary => $"baseDir={BaseDirExists}, node.exe={NodeExeExists}, render.js={RenderJsExists}, node_modules={NodeModulesExists} ({NodeModulesSizeMb} MB), chromium={ChromiumInstalled}, node={NodeVersion ?? ("FAIL: " + (NodeError ?? "?"))}";

		public string ActionableHint
		{
			get
			{
				if (BaseDirExists)
				{
					if (NodeExeExists && RenderJsExists)
					{
						if (NodeModulesExists && NodeModulesSizeMb >= 50)
						{
							if (NodeError == null)
							{
								if (ChromiumInstalled)
								{
									return Loc.T("renderer.hintReady");
								}
								return Loc.T("renderer.hintChromiumMissing");
							}
							return Loc.T("renderer.hintNodeWontStart", ("reason", NodeError));
						}
						return Loc.T("renderer.hintNodeModulesCorrupt", ("mb", NodeModulesSizeMb));
					}
					return Loc.T("renderer.hintCorrupt");
				}
				return Loc.T("renderer.hintMissing");
			}
		}
	}

	private const string RendererZipUrlCdn = "https://miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_7.zip";

	private const string RendererZipUrlRu = "https://ru.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_7.zip";

	private const string RendererSha256 = "639020B2260C7ED2B91ABFBF0A8529822676F03B6A10BE430B598788DBAAE225";

	private const string ExpectedRendererVersion = "7";

	private const string UntrustedRendererMessage = "Renderer folder failed the launcher protection check (not installed by this launcher, was unprotected or was replaced) - reinstall the renderer";

	private static string RendererParentDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics");

	private static string RendererDir => Path.Combine(RendererParentDir, "Renderer");

	public static string RendererDirPath => RendererDir;

	private static string NodeExePath => Path.Combine(RendererDir, "node.exe");

	private static string RenderJsPath => Path.Combine(RendererDir, "render.js");

	private static string VersionTxtPath => Path.Combine(RendererDir, "version.txt");

	public static string PuppeteerCacheDir => Path.Combine(RendererDir, ".cache", "puppeteer");

	private static string PuppeteerInstallScript => Path.Combine(RendererDir, "node_modules", "puppeteer", "install.mjs");

	private static string ChromeHeadlessShellDir => Path.Combine(PuppeteerCacheDir, "chrome-headless-shell");

	private static string GetRendererZipUrl()
	{
		if (ServerRegionStore.Load() != ServerRegion.Ru)
		{
			return "https://miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_7.zip";
		}
		return "https://ru.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_7.zip";
	}

	public async Task<EnsureResult> EnsureInstalledAsync(IProgress<(string Phase, double Percent)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (IsAlreadyInstalled())
		{
			return new EnsureResult(Success: true, AlreadyInstalled: true, RendererDir, 0L, null);
		}
		if (IsRendererFilesInstalled() && !IsChromiumInstalled() && IsRendererDirTrusted())
		{
			ChromiumInstallResult chromiumInstallResult = await EnsureChromiumInstalledAsync(progress, ct);
			if (chromiumInstallResult.Success)
			{
				return new EnsureResult(Success: true, AlreadyInstalled: false, RendererDir, 0L, null);
			}
			return new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, 0L, Loc.T("renderer.presentButChromiumMissing", ("reason", chromiumInstallResult.ErrorMessage)));
		}
		progress?.Report(("downloading", 0.0));
		using ProtectedExecDir.Scratch scratch = ProtectedExecDir.CreateScratch("Renderer");
		if (scratch == null)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, 0L, "Download failed: could not create a protected temp folder (see session log)");
		}
		string path = Path.Combine(scratch.Path, "Renderer.tmp.zip");
		FileStream zip;
		try
		{
			zip = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
		}
		catch (Exception ex)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, 0L, "Download failed: " + ex.Message);
		}
		long downloaded;
		EnsureResult result;
		await using (zip)
		{
			try
			{
				using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
				{
					Timeout = TimeSpan.FromMinutes(10.0)
				};
				string rendererZipUrl = GetRendererZipUrl();
				using HttpResponseMessage resp = await http.GetAsync(rendererZipUrl, HttpCompletionOption.ResponseHeadersRead, ct);
				resp.EnsureSuccessStatusCode();
				long total = resp.Content.Headers.ContentLength ?? (-1);
				await using Stream net = await resp.Content.ReadAsStreamAsync(ct);
				byte[] buf = new byte[65536];
				long done = 0L;
				while (true)
				{
					int num;
					int read = (num = await net.ReadAsync(buf, ct));
					if (num <= 0)
					{
						break;
					}
					await zip.WriteAsync(buf.AsMemory(0, read), ct);
					done += read;
					if (total > 0)
					{
						progress?.Report(("downloading", (double)done * 100.0 / (double)total));
					}
				}
				await zip.FlushAsync(ct);
				downloaded = done;
			}
			catch (Exception ex2)
			{
				result = new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, 0L, "Download failed: " + ex2.Message);
				goto IL_0a9a;
			}
			progress?.Report(("verifying", 0.0));
			try
			{
				zip.Position = 0L;
				if (!string.Equals(await Task.Run(() => ComputeSha256(zip), ct), "639020B2260C7ED2B91ABFBF0A8529822676F03B6A10BE430B598788DBAAE225", StringComparison.OrdinalIgnoreCase))
				{
					result = new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, downloaded, Loc.T("renderer.zipShaMismatch"));
					goto IL_0a9a;
				}
			}
			catch (Exception ex3)
			{
				result = new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, downloaded, "SHA-256 check failed: " + ex3.Message);
				goto IL_0a9a;
			}
			progress?.Report(("extracting", 0.0));
			try
			{
				KillRendererProcesses();
				using (ProtectedExecDir.Hold hold = ProtectedExecDir.CreateFresh(RendererDir, "Renderer"))
				{
					if (hold == null)
					{
						result = new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, downloaded, "Extract failed: could not recreate a protected Renderer folder (old one is in use or protection failed, see session log)");
					}
					else
					{
						zip.Position = 0L;
						await Task.Run(() =>
						{
							using ZipArchive archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
							string rootPrefix = ProtectedExecDir.FindRootPrefix(archive, "render.js") ?? throw new InvalidDataException("render.js not found in the renderer archive");
							ProtectedExecDir.ExtractZip(archive, RendererDir, rootPrefix, ct);
						}, ct);
						if (ProtectedExecDir.FinishFresh(hold, "Renderer"))
						{
							goto end_IL_08ad;
						}
						result = new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, downloaded, "Extract failed: the extracted Renderer folder did not pass the protection check (see session log)");
					}
					goto end_IL_088b;
					end_IL_08ad:;
				}
				goto end_IL_026b;
				end_IL_088b:;
			}
			catch (Exception ex4)
			{
				result = new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, downloaded, "Extract failed: " + ex4.Message);
			}
			goto IL_0a9a;
			end_IL_026b:;
		}
		if (!IsAlreadyInstalled())
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, downloaded, Loc.T("renderer.extractedButKeyFilesMissing"));
		}
		ChromiumInstallResult chromiumInstallResult2 = await EnsureChromiumInstalledAsync(progress, ct);
		if (!chromiumInstallResult2.Success)
		{
			return new EnsureResult(Success: false, AlreadyInstalled: false, RendererDir, downloaded, Loc.T("renderer.extractedButChromiumMissing", ("reason", chromiumInstallResult2.ErrorMessage)));
		}
		progress?.Report(("done", 100.0));
		return new EnsureResult(Success: true, AlreadyInstalled: false, RendererDir, downloaded, null);
		IL_0a9a:
		return result;
	}

	public async Task<ChromiumInstallResult> EnsureChromiumInstalledAsync(IProgress<(string Phase, double Percent)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (IsChromiumInstalled())
		{
			return new ChromiumInstallResult(Success: true, AlreadyInstalled: true, null);
		}
		if (!File.Exists(NodeExePath))
		{
			return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, "node.exe not on disk");
		}
		if (!File.Exists(PuppeteerInstallScript))
		{
			return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, "puppeteer install.mjs missing at " + PuppeteerInstallScript);
		}
		using ProtectedExecDir.Hold rendererHold = ProtectedExecDir.HoldTrusted(RendererDir, "Renderer");
		if (rendererHold == null)
		{
			return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, "Renderer folder failed the launcher protection check (not installed by this launcher, was unprotected or was replaced) - reinstall the renderer");
		}
		try
		{
			Directory.CreateDirectory(PuppeteerCacheDir);
		}
		catch (Exception ex)
		{
			return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, "create cache dir failed: " + ex.Message);
		}
		progress?.Report(("chromium-download", 0.0));
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = NodeExePath,
			WorkingDirectory = RendererDir,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		};
		processStartInfo.ArgumentList.Add(PuppeteerInstallScript);
		processStartInfo.Environment["PUPPETEER_CACHE_DIR"] = PuppeteerCacheDir;
		processStartInfo.Environment["PUPPETEER_SKIP_DOWNLOAD"] = "false";
		StringBuilder stdoutSb = new StringBuilder();
		StringBuilder stderrSb = new StringBuilder();
		try
		{
			Process proc = Process.Start(processStartInfo);
			try
			{
				if (proc == null)
				{
					return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, Loc.T("renderer.processStartNull"));
				}
				Task stdoutTask = Task.Run(async () =>
				{
					string text2;
					while ((text2 = await proc.StandardOutput.ReadLineAsync()) != null)
					{
						stdoutSb.AppendLine(text2);
						if (text2.Contains("Downloading", StringComparison.OrdinalIgnoreCase))
						{
							progress?.Report(("chromium-download", 30.0));
						}
						else if (text2.Contains("Extracting", StringComparison.OrdinalIgnoreCase))
						{
							progress?.Report(("chromium-extract", 75.0));
						}
					}
				});
				Task stderrTask = Task.Run(async () =>
				{
					string value;
					while ((value = await proc.StandardError.ReadLineAsync()) != null)
					{
						stderrSb.AppendLine(value);
					}
				});
				if (!(await Task.Run(() => proc.WaitForExit(300000), ct)))
				{
					try
					{
						proc.Kill(entireProcessTree: true);
					}
					catch
					{
					}
					return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, Loc.T("renderer.chromiumTimeout"));
				}
				await Task.WhenAll(stdoutTask, stderrTask);
				if (proc.ExitCode != 0)
				{
					string text = ((stderrSb.Length > 800) ? stderrSb.ToString(stderrSb.Length - 800, 800) : stderrSb.ToString());
					return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, $"node exit={proc.ExitCode}: {text.Trim()}");
				}
				if (!IsChromiumInstalled())
				{
					return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, Loc.T("renderer.chromeShellNotFoundAfterInstall", ("dir", ChromeHeadlessShellDir)));
				}
				progress?.Report(("chromium-done", 100.0));
				return new ChromiumInstallResult(Success: true, AlreadyInstalled: false, null);
			}
			finally
			{
				if (proc != null)
				{
					((IDisposable)proc).Dispose();
				}
			}
		}
		catch (Exception ex2)
		{
			return new ChromiumInstallResult(Success: false, AlreadyInstalled: false, ex2.GetType().Name + ": " + ex2.Message);
		}
	}

	public static bool IsChromiumInstalled()
	{
		if (!Directory.Exists(ChromeHeadlessShellDir))
		{
			return false;
		}
		try
		{
			foreach (string item in Directory.EnumerateDirectories(ChromeHeadlessShellDir))
			{
				if (Directory.EnumerateFiles(item, "chrome-headless-shell.exe", SearchOption.AllDirectories).Any())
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

	public static bool IsAlreadyInstalled()
	{
		if (!IsRendererFilesInstalled())
		{
			return false;
		}
		if (!IsChromiumInstalled())
		{
			return false;
		}
		return IsRendererDirTrusted();
	}

	public static bool IsRendererDirTrusted()
	{
		return ProtectedExecDir.IsTrusted(RendererDir, "Renderer");
	}

	public static IDisposable? HoldTrustedInstall()
	{
		if (!IsRendererFilesInstalled() || !IsChromiumInstalled())
		{
			return null;
		}
		return ProtectedExecDir.HoldTrusted(RendererDir, "Renderer");
	}

	public static bool IsRendererFilesInstalled()
	{
		if (!File.Exists(NodeExePath) || !File.Exists(RenderJsPath))
		{
			return false;
		}
		try
		{
			return string.Equals(File.Exists(VersionTxtPath) ? File.ReadAllText(VersionTxtPath).Trim() : "1", "7", StringComparison.Ordinal);
		}
		catch
		{
			return false;
		}
	}

	public static ProbeResult Probe()
	{
		string rendererDir = RendererDir;
		string nodeExePath = NodeExePath;
		string renderJsPath = RenderJsPath;
		string path = Path.Combine(rendererDir, "node_modules");
		bool flag = Directory.Exists(rendererDir);
		bool flag2 = File.Exists(nodeExePath);
		bool flag3 = File.Exists(renderJsPath);
		bool flag4 = Directory.Exists(path);
		long num = 0L;
		if (flag4)
		{
			try
			{
				long num2 = 0L;
				foreach (string item in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
				{
					try
					{
						num2 += new FileInfo(item).Length;
					}
					catch
					{
					}
					if (num2 > 314572800)
					{
						break;
					}
				}
				num = num2 / 1024 / 1024;
			}
			catch
			{
			}
		}
		string text = null;
		string text2 = null;
		using ProtectedExecDir.Hold hold = (flag2 ? ProtectedExecDir.HoldTrusted(rendererDir, "Renderer") : null);
		if (flag2 && hold == null)
		{
			text2 = "Renderer folder failed the launcher protection check (not installed by this launcher, was unprotected or was replaced) - reinstall the renderer";
		}
		else if (flag2)
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo
				{
					FileName = nodeExePath,
					Arguments = "--version",
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					CreateNoWindow = true
				});
				if (process != null)
				{
					text = process.StandardOutput.ReadToEnd().Trim();
					process.WaitForExit(3000);
					if (process.ExitCode != 0)
					{
						text2 = $"exit code {process.ExitCode}";
					}
				}
				else
				{
					text2 = "Process.Start returned null";
				}
			}
			catch (Exception ex)
			{
				text2 = ex.GetType().Name + ": " + ex.Message;
			}
		}
		else
		{
			text2 = "node.exe not on disk";
		}
		bool flag5 = IsChromiumInstalled();
		bool isUsable = ((flag & flag2 & flag3 & flag4) && num >= 50 && text2 == null && !string.IsNullOrWhiteSpace(text)) & flag5;
		return new ProbeResult(rendererDir, flag, flag2, flag3, flag4, num, text, text2, flag5, isUsable);
	}

	public async Task<EnsureResult> ForceReinstallAsync(IProgress<(string Phase, double Percent)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (Directory.Exists(RendererDir))
		{
			progress?.Report(("cleanup", 0.0));
			KillRendererProcesses();
			ProtectedExecDir.Wipe(RendererDir, "Renderer");
		}
		return await EnsureInstalledAsync(progress, ct);
	}

	private static string ComputeSha256(Stream stream)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(stream));
	}

	private static void KillRendererProcesses()
	{
		try
		{
			string[] array = new string[2] { "node", "chrome" };
			for (int i = 0; i < array.Length; i++)
			{
				Process[] processesByName = Process.GetProcessesByName(array[i]);
				foreach (Process process in processesByName)
				{
					try
					{
						string text = process.MainModule?.FileName;
						if (text != null && text.StartsWith(RendererDir, StringComparison.OrdinalIgnoreCase))
						{
							try
							{
								process.Kill(entireProcessTree: true);
								process.WaitForExit(2000);
							}
							catch (Exception)
							{
							}
						}
					}
					catch (Exception)
					{
					}
					finally
					{
						process.Dispose();
					}
				}
			}
		}
		catch (Exception)
		{
		}
	}
}
