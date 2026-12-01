using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public static class GlbToPngRenderer
{
	private static string DefaultRendererDir => Path.Combine(ElevatedFolders.LocalDataRoot, "Renderer");

	private static string FindRendererDir()
	{
		bool allowDevLookups = ElevatedFolders.AllowDevLookups;
		string environmentVariable = Environment.GetEnvironmentVariable("MIAMI_RENDERER_DIR");
		string text = DefaultRendererDir;
		if (!string.IsNullOrWhiteSpace(environmentVariable))
		{
			try
			{
				string text2 = Path.GetFullPath(environmentVariable).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
				if (allowDevLookups || string.Equals(text2, Path.GetFullPath(DefaultRendererDir).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
				{
					text = text2;
				}
				else
				{
					Console.WriteLine("[Renderer] MIAMI_RENDERER_DIR=" + text2 + " не штатная папка - беру " + DefaultRendererDir);
				}
			}
			catch
			{
			}
		}
		try
		{
			if (Directory.Exists(text) && File.Exists(Path.Combine(text, "render.js")))
			{
				ElevatedFolders.ProtectResult protectResult = ElevatedFolders.CheckForExec(text);
				if (protectResult.SafeToExecute)
				{
					return text;
				}
				if (allowDevLookups)
				{
					Console.WriteLine($"[Renderer] {text} не заперта ({protectResult.Error}) - DEV-режим, рендерю");
					return text;
				}
				Console.WriteLine($"[Renderer] {text} не заперта лаунчером ({protectResult.Error}) - node.exe оттуда не запускаю; нужна переустановка рендерера");
				return null;
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[Renderer] проверка " + text + " упала: " + ex.Message);
		}
		if (!allowDevLookups)
		{
			return null;
		}
		string text3 = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		if (string.IsNullOrEmpty(text3))
		{
			text3 = AppContext.BaseDirectory;
		}
		string[] array = new string[7]
		{
			Path.Combine(text3, "Renderer"),
			Path.Combine(text3, "..", "..", "..", "..", "MiamiGraphics.Core", "Renderer"),
			Path.Combine(text3, "..", "..", "..", "MiamiGraphics.Core", "Renderer"),
			Path.Combine(text3, "..", "..", "..", "Renderer"),
			Path.Combine(text3, "..", "..", "..", "..", "Renderer"),
			Path.Combine(Directory.GetCurrentDirectory(), "Renderer"),
			Path.Combine(Directory.GetCurrentDirectory(), "MiamiGraphics.Core", "Renderer")
		};
		foreach (string path in array)
		{
			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(path);
			}
			catch
			{
				continue;
			}
			if (!SafePath.IsFilesystemRoot(Path.GetDirectoryName(fullPath)) && Directory.Exists(fullPath) && File.Exists(Path.Combine(fullPath, "render.js")))
			{
				return fullPath;
			}
		}
		return null;
	}

	private static string ResolveNodeExecutable(string rendererDir)
	{
		string text = Path.Combine(rendererDir, "node.exe");
		if (!ElevatedFolders.AllowDevLookups)
		{
			if (!File.Exists(text))
			{
				return null;
			}
			return text;
		}
		string text2 = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		if (string.IsNullOrEmpty(text2))
		{
			text2 = AppContext.BaseDirectory;
		}
		string[] array = new string[3]
		{
			text,
			Path.Combine(text2, "Renderer", "node.exe"),
			Path.Combine(text2, "node", "node.exe")
		};
		foreach (string path in array)
		{
			try
			{
				string fullPath = Path.GetFullPath(path);
				if (File.Exists(fullPath))
				{
					return fullPath;
				}
			}
			catch
			{
			}
		}
		return "node";
	}

	private static bool CheckNodeAvailable(string rendererDir, out string version, out string nodeExe)
	{
		version = null;
		nodeExe = ResolveNodeExecutable(rendererDir);
		if (string.IsNullOrEmpty(nodeExe))
		{
			return false;
		}
		try
		{
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = nodeExe,
				Arguments = "--version",
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			});
			if (process == null)
			{
				return false;
			}
			version = process.StandardOutput.ReadToEnd().Trim();
			process.WaitForExit(3000);
			return process.ExitCode == 0;
		}
		catch
		{
			return false;
		}
	}

	public static bool IsAvailable()
	{
		string text = FindRendererDir();
		if (text == null)
		{
			return false;
		}
		if (!Directory.Exists(Path.Combine(text, "node_modules")))
		{
			return false;
		}
		string version;
		string nodeExe;
		return CheckNodeAvailable(text, out version, out nodeExe);
	}

	public static async Task<bool> RenderAsync(string glbPath, string pngPath, int width = 1024, int height = 512, string view = null)
	{
		Stopwatch sw = Stopwatch.StartNew();
		bool ok = false;
		try
		{
			bool result;
			ok = (result = await RenderInnerAsync(glbPath, pngPath, width, height, view));
			return result;
		}
		finally
		{
			if ((view == null || view == "auto") ? true : false)
			{
				ModelCoreShadow.Cover(glbPath, pngPath, width, height, ok, sw.ElapsedMilliseconds);
			}
		}
	}

	private static async Task<bool> RenderInnerAsync(string glbPath, string pngPath, int width, int height, string view)
	{
		if (!File.Exists(glbPath))
		{
			Console.WriteLine("[Renderer] GLB не найден: " + glbPath);
			return false;
		}
		string text = FindRendererDir();
		if (text == null)
		{
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine("[Renderer] Папка Renderer/ не найдена или не заперта лаунчером.");
			Console.WriteLine("           Рендерер нужно (пере)установить из лаунчера; поиск по исходникам - только в DEV-режиме.");
			Console.ResetColor();
			return false;
		}
		if (!CheckNodeAvailable(text, out var version, out var nodeExe))
		{
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine("[Renderer] node.exe рендерера не найден или не запускается.");
			Console.WriteLine("           В пользовательской сборке node берётся только из Renderer/ (не из PATH):");
			Console.WriteLine("           переустановите рендерер из лаунчера.");
			Console.ResetColor();
			return false;
		}
		if (!Directory.Exists(Path.Combine(text, "node_modules")))
		{
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine("[Renderer] Зависимости рендерера не установлены.");
			Console.WriteLine("           В папке: " + text);
			Console.WriteLine("           выполните:  npm install");
			Console.WriteLine("           (скачает Puppeteer + Chromium ~150 МБ, делается один раз)");
			Console.ResetColor();
			return false;
		}
		string item = Path.Combine(text, "render.js");
		string fullPath = Path.GetFullPath(glbPath);
		string absolutePng = Path.GetFullPath(pngPath);
		Console.WriteLine("[Renderer] Node.js:  " + version);
		Console.WriteLine("[Renderer] Renderer: " + text);
		Console.WriteLine("[Renderer] Input:    " + fullPath);
		Console.WriteLine("[Renderer] Output:   " + absolutePng);
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = nodeExe,
			WorkingDirectory = text,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		};
		processStartInfo.ArgumentList.Add(item);
		processStartInfo.ArgumentList.Add(fullPath);
		processStartInfo.ArgumentList.Add(absolutePng);
		processStartInfo.ArgumentList.Add(width.ToString(CultureInfo.InvariantCulture));
		processStartInfo.ArgumentList.Add(height.ToString(CultureInfo.InvariantCulture));
		if (!string.IsNullOrWhiteSpace(view))
		{
			processStartInfo.ArgumentList.Add(view);
		}
		processStartInfo.Environment["PUPPETEER_CACHE_DIR"] = Path.Combine(text, ".cache", "puppeteer");
		try
		{
			Process proc = Process.Start(processStartInfo);
			try
			{
				if (proc == null)
				{
					Console.WriteLine("[Renderer] Не удалось запустить node");
					return false;
				}
				Task stdoutTask = Task.Run(() =>
				{
					string text2;
					while ((text2 = proc.StandardOutput.ReadLine()) != null)
					{
						Console.WriteLine("[Renderer] " + text2);
					}
				});
				Task stderrTask = Task.Run(() =>
				{
					string text2;
					while ((text2 = proc.StandardError.ReadLine()) != null)
					{
						if (!string.IsNullOrWhiteSpace(text2))
						{
							Console.WriteLine("[Renderer/err] " + text2);
						}
					}
				});
				await Task.Run(() =>
				{
					proc.WaitForExit();
				});
				await stdoutTask;
				await stderrTask;
				if (proc.ExitCode != 0)
				{
					Console.WriteLine("[Renderer] Node вернул код " + proc.ExitCode);
					return false;
				}
				if (!File.Exists(absolutePng))
				{
					Console.WriteLine("[Renderer] PNG не создан: " + absolutePng);
					return false;
				}
				FileInfo fileInfo = new FileInfo(absolutePng);
				Console.WriteLine("[Renderer] ✓ PNG готов: " + absolutePng + " (" + fileInfo.Length + " байт)");
				return true;
			}
			finally
			{
				if (proc != null)
				{
					((IDisposable)proc).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Renderer] EXCEPTION: " + ex.Message);
			Console.ResetColor();
			return false;
		}
	}

	public static async Task<List<string>> RenderVariantsAsync(string glbPath, string outDir, IReadOnlyList<string> views, int width = 1024, int height = 1024)
	{
		List<string> produced = new List<string>();
		if (!File.Exists(glbPath))
		{
			Console.WriteLine("[Renderer] GLB не найден: " + glbPath);
			return produced;
		}
		if (views == null || views.Count == 0)
		{
			return produced;
		}
		string text = FindRendererDir();
		if (text == null)
		{
			Console.WriteLine("[Renderer] Папка Renderer/ не найдена.");
			return produced;
		}
		if (!CheckNodeAvailable(text, out var version, out var nodeExe))
		{
			Console.WriteLine("[Renderer] Node.js не найден.");
			return produced;
		}
		if (!Directory.Exists(Path.Combine(text, "node_modules")))
		{
			Console.WriteLine("[Renderer] node_modules рендерера не установлены.");
			return produced;
		}
		string item = Path.Combine(text, "render.js");
		string fullPath = Path.GetFullPath(glbPath);
		string absoluteOut = Path.GetFullPath(outDir);
		Directory.CreateDirectory(absoluteOut);
		Console.WriteLine("[Renderer] Node.js:  " + version);
		Console.WriteLine("[Renderer] Variants: " + string.Join(",", views) + " → " + absoluteOut);
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = nodeExe,
			WorkingDirectory = text,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		};
		processStartInfo.ArgumentList.Add(item);
		processStartInfo.ArgumentList.Add(fullPath);
		processStartInfo.ArgumentList.Add(absoluteOut);
		processStartInfo.ArgumentList.Add(width.ToString(CultureInfo.InvariantCulture));
		processStartInfo.ArgumentList.Add(height.ToString(CultureInfo.InvariantCulture));
		processStartInfo.ArgumentList.Add("--views=" + string.Join(",", views));
		processStartInfo.Environment["PUPPETEER_CACHE_DIR"] = Path.Combine(text, ".cache", "puppeteer");
		try
		{
			Process proc = Process.Start(processStartInfo);
			try
			{
				if (proc == null)
				{
					Console.WriteLine("[Renderer] Не удалось запустить node");
					return produced;
				}
				Task stdoutTask = Task.Run(() =>
				{
					string text3;
					while ((text3 = proc.StandardOutput.ReadLine()) != null)
					{
						Console.WriteLine("[Renderer] " + text3);
					}
				});
				Task stderrTask = Task.Run(() =>
				{
					string text3;
					while ((text3 = proc.StandardError.ReadLine()) != null)
					{
						if (!string.IsNullOrWhiteSpace(text3))
						{
							Console.WriteLine("[Renderer/err] " + text3);
						}
					}
				});
				await Task.Run(() =>
				{
					proc.WaitForExit();
				});
				await stdoutTask;
				await stderrTask;
				if (proc.ExitCode != 0)
				{
					Console.WriteLine("[Renderer] Node вернул код " + proc.ExitCode);
					return produced;
				}
			}
			finally
			{
				if (proc != null)
				{
					((IDisposable)proc).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[Renderer] EXCEPTION: " + ex.Message);
			return produced;
		}
		foreach (string view in views)
		{
			string text2 = Path.Combine(absoluteOut, view + ".webp");
			if (File.Exists(text2))
			{
				produced.Add(text2);
			}
		}
		return produced;
	}
}
