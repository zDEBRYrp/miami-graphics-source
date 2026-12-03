using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.HotSwap;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.System;
using Microsoft.Win32;

namespace MiamiGraphics.Shell.Services;

internal static class SupportLogCollector
{
	private sealed record RpfScan(IReadOnlyList<string> Lines, string Summary, IReadOnlyList<string> TreeLines, string TreeSummary);

	private sealed class Job
	{
		public required ZipArchive Zip;

		public readonly List<string> Report = new List<string>();

		public readonly List<string> Skipped = new List<string>();

		public int Files;
	}

	private const long ZipBudget = 14680064L;

	private const int TextCapKb = 8192;

	private const int DumpCapKb = 5120;

	private static readonly string[] ForeignPatterns = new string[18]
	{
		"dinput8.dll", "dxgi.dll", "d3d11.dll", "d3d9.dll", "d3d12.dll", "dsound.dll", "version.dll", "winmm.dll", "ScriptHookV*.dll", "ReShade*",
		"reshade-*", "*.addon64", "*.addon", "nvngx*.dll", "commandline.txt", "*.asi", "mods", "scripts"
	};

	private static readonly TimeSpan RpfScanBudget = TimeSpan.FromSeconds(60.0);

	private static readonly TimeSpan RpfLockWait = TimeSpan.FromSeconds(30.0);

	public static (byte[] Zip, int Files) Build(string launcherInfo, string? gtaFromLauncher, string? cleanUpdateRpf = null, Action<string>? onStage = null)
	{
		Dictionary<string, RpfScan> scans = new Dictionary<string, RpfScan>(StringComparer.OrdinalIgnoreCase);
		onStage?.Invoke("files");
		var (array, item) = BuildOnce(launcherInfo, gtaFromLauncher, cleanUpdateRpf, withDumps: true, withTree: true, scans, onStage);
		if ((long)array.Length > 14680064L)
		{
			(array, item) = BuildOnce(launcherInfo, gtaFromLauncher, cleanUpdateRpf, withDumps: false, withTree: true, scans, onStage);
		}
		if ((long)array.Length > 14680064L)
		{
			(array, item) = BuildOnce(launcherInfo, gtaFromLauncher, cleanUpdateRpf, withDumps: false, withTree: false, scans, onStage);
		}
		return (Zip: array, Files: item);
	}

	private static RpfScan ScanUpdateRpf(string updateRpf, string? cleanUpdateRpf, Action<string>? onStage, string what = "update.rpf", bool withTree = true)
	{
		UpdateRpfMutex.WaitedLock result;
		try
		{
			result = UpdateRpfMutex.TryAcquireWaitingAsync("probe:support-log", RpfLockWait, () =>
			{
				onStage?.Invoke("rpfWait");
			}).GetAwaiter().GetResult();
		}
		catch (Exception ex)
		{
			return Note(updateRpf, "не проверено: " + ex.Message);
		}
		if (result.Lock == null)
		{
			string text = $"пропущено: занят (операция «{result.BusyHolder ?? "?"}» держит update.rpf), ждали {result.Waited.TotalSeconds:0.#} с из {RpfLockWait.TotalSeconds:0} с";
			SessionLog.Info("support", "проверка целостности " + what + " " + text);
			return Note(updateRpf, text);
		}
		(IReadOnlyList<string>, string) tuple = (withTree ? CoreTree(updateRpf, cleanUpdateRpf) : (null, "не снималось"));
		try
		{
			onStage?.Invoke("rpf");
			RpfFullScan.Report report = RpfFullScan.Scan(updateRpf, RpfScanBudget, cleanUpdateRpf);
			string text2 = RpfFullScan.Summary(report);
			List<string> list = RpfFullScan.Format(report).ToList();
			if (result.Waited > TimeSpan.Zero)
			{
				string text3 = result.Waited.TotalSeconds.ToString("0.#");
				list.Insert(1, "Ждал замок update.rpf: " + text3 + " с (в 60 с прохода не входит)");
				text2 = text2 + "; ждал замок update.rpf " + text3 + " с";
			}
			SessionLog.Info("support", "проверка целостности " + what + ": " + text2 + ((report.Broken.Count > 0) ? ("; первые: " + string.Join("; ", from b in report.Broken.Where((RpfFullScan.BrokenEntry b) => !b.Vanilla).Take(5)
				select b.Path + " (" + b.Error + ")")) : ""));
			if (!withTree)
			{
				return new RpfScan(list, text2, Array.Empty<string>(), "не снималось");
			}
			if (tuple.Item1 != null)
			{
				return new RpfScan(list, text2, tuple.Item1, tuple.Item2);
			}
			string text4 = RpfFullScan.TreeSummary(report) + " (C#; ядро: " + tuple.Item2 + ")";
			SessionLog.Info("support", "дерево update.rpf: " + text4);
			return new RpfScan(list, text2, RpfFullScan.FormatTree(report), text4);
		}
		catch (Exception ex2)
		{
			RpfScan rpfScan = Note(updateRpf, "не проверено: " + ex2.Message);
			RpfScan rpfScan2;
			if (tuple.Item1 != null)
			{
				rpfScan2 = rpfScan with { TreeLines = tuple.Item1, TreeSummary = tuple.Item2 };
			}
			else
			{
				rpfScan2 = rpfScan;
			}
			return rpfScan2;
		}
		finally
		{
			result.Lock.Dispose();
		}
		static RpfScan Note(string text5, string text6)
		{
			return new RpfScan(new string[2]
			{
				"Архив: " + text5,
				text6
			}, text6, new string[2]
			{
				"Дерево update.rpf: " + text5,
				"не снято: " + text6
			}, "не снято: " + text6);
		}
	}

	private static void AddRockstarImageScan(Job job, List<string> summary, string gtaRoot, string gameUpdateRpf, string? cleanUpdateRpf, bool withTree, Dictionary<string, RpfScan> scans, HashSet<string> imageWritten, Action<string>? onStage)
	{
		string text = RockstarImageUpdateRpf(gtaRoot, gameUpdateRpf, out string why);
		if (why != null)
		{
			summary.Add("  режим Rockstar: " + why);
		}
		if (text != null && imageWritten.Add(text))
		{
			if (!scans.TryGetValue(text, out RpfScan value))
			{
				value = (scans[text] = ScanUpdateRpf(text, cleanUpdateRpf, onStage));
				onStage?.Invoke("files");
			}
			string text2 = ((imageWritten.Count > 1) ? ("_" + imageWritten.Count) : "");
			string text3 = "miami\\update_rpf_integrity_rockstar" + text2 + ".txt";
			AddText(job, text3, string.Join("\r\n", value.Lines));
			long length = new FileInfo(text).Length;
			summary.Add($"  целостность update.rpf С МОДАМИ (образ режима Rockstar, {length / 1048576:N0} МБ, изменён {File.GetLastWriteTime(text):dd.MM.yyyy HH:mm}): {value.Summary}  (подробности: {text3})");
			string text4 = "miami\\update_tree_rockstar" + text2 + ".txt";
			if (withTree)
			{
				AddText(job, text4, string.Join("\r\n", value.TreeLines));
				summary.Add($"  дерево update.rpf с модами: {value.TreeSummary}  ({text4})");
			}
			else
			{
				summary.Add("  дерево update.rpf с модами: " + value.TreeSummary + "  (файл с деревом не вложен: архив больше 15 МБ)");
			}
		}
	}

	internal static string? RockstarImageUpdateRpf(string gtaRoot, string gameUpdateRpf, out string? why)
	{
		why = null;
		try
		{
			HotSwapMode hotSwapMode = HotSwapModeStore.Read();
			if (!hotSwapMode.Enabled)
			{
				return null;
			}
			if (!string.IsNullOrWhiteSpace(hotSwapMode.GtaRoot) && !SamePath(hotSwapMode.GtaRoot, gtaRoot))
			{
				return null;
			}
			string text = HotSwapPaths.ModdedPath(gtaRoot, "update\\update.rpf");
			if (!File.Exists(text))
			{
				why = "включён, update.rpf с модами в образе нет (игра запущена и моды в ней, или моды не в update.rpf)";
				return null;
			}
			if (SamePath(text, gameUpdateRpf) || HotSwapFileOps.StampEq(gameUpdateRpf, text))
			{
				why = "включён, в игре сейчас update.rpf с модами (проверен выше)";
				return null;
			}
			why = "включён, в папке игры чистый update.rpf, моды в образе " + text + " - проверен ниже отдельно";
			return text;
		}
		catch (Exception ex)
		{
			why = "не прочитан: " + ex.Message;
			return null;
		}
	}

	private static bool SamePath(string a, string b)
	{
		return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
	}

	private static (IReadOnlyList<string>? Lines, string Summary) CoreTree(string updateRpf, string? cleanUpdateRpf)
	{
		string text = Path.Combine(Path.GetTempPath(), $"mg_update_tree_{Guid.NewGuid():N}.txt");
		try
		{
			MgCoreLoadResult mgCoreLoadResult = CoreReduxDll.Load();
			if (mgCoreLoadResult.Core == null)
			{
				return (Lines: null, Summary: "не загружено: " + mgCoreLoadResult);
			}
			string keys = null;
			try
			{
				keys = GunSoundKeys.FindKeysDir();
			}
			catch
			{
			}
			string clean = ((!string.IsNullOrWhiteSpace(cleanUpdateRpf) && File.Exists(cleanUpdateRpf)) ? cleanUpdateRpf : null);
			MgCoreResult result = mgCoreLoadResult.Core.RpfTree(updateRpf, text, clean, keys, Path.GetFileName(updateRpf)).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				return (Lines: null, Summary: "ошибка: " + (result.Error?.ToString() ?? "без текста"));
			}
			string text2 = (result.Result.TryGetProperty("summary", out var value) ? value.GetString() : null) ?? "?";
			text2 = text2 + " (ядро " + CoreReduxDll.BuildOf(mgCoreLoadResult.Core) + ")";
			SessionLog.Info("support", "дерево update.rpf: " + text2);
			return (Lines: File.ReadAllLines(text, Encoding.UTF8), Summary: text2);
		}
		catch (Exception ex)
		{
			return (Lines: null, Summary: "сбой: " + ex.Message);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	private static void AddGtaSettings(Job job, List<string> summary)
	{
		try
		{
			string settingsPath = GtaSettingsApplier.GetSettingsPath();
			string directoryName = Path.GetDirectoryName(settingsPath);
			string name = Path.GetFileName(settingsPath);
			FileInfo fileInfo = new FileInfo(settingsPath);
			if (fileInfo.Exists)
			{
				summary.Add($"settings.xml: {settingsPath}  {fileInfo.Length:N0} б, изменён {fileInfo.LastWriteTime:dd.MM.yyyy HH:mm:ss}");
				Grab(job, settingsPath, "gta-settings", 8192);
			}
			else
			{
				summary.Add("settings.xml: нет (" + settingsPath + ")");
			}
			List<FileInfo> list = (Directory.Exists(directoryName) ? (from p in Directory.GetFiles(directoryName, name + "*")
				where !string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase)
				select new FileInfo(p)).OrderByDescending((FileInfo f) => f.Name, StringComparer.Ordinal).ToList() : new List<FileInfo>());
			summary.Add("  копии settings.xml рядом: " + ((list.Count == 0) ? "нет" : list.Count.ToString()));
			foreach (FileInfo item in list)
			{
				summary.Add($"    {item.Name}  {item.Length:N0} б  {item.LastWriteTime:dd.MM.yyyy HH:mm:ss}");
			}
		}
		catch (Exception ex)
		{
			summary.Add("settings.xml: не прочитан: " + ex.Message);
		}
	}

	private static (byte[] Zip, int Files) BuildOnce(string launcherInfo, string? gtaFromLauncher, string? cleanUpdateRpf, bool withDumps, bool withTree, Dictionary<string, RpfScan> scans, Action<string>? onStage)
	{
		using MemoryStream memoryStream = new MemoryStream();
		List<string> list = new List<string>();
		int files;
		using (ZipArchive zip = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
		{
			Job job = new Job
			{
				Zip = zip
			};
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			string folderPath3 = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
			string item = Path.Combine(folderPath, "MiamiGraphics");
			string item2 = Path.Combine(folderPath, "MiamiGraphics_Tester");
			(string, string)[] array = new (string, string)[2]
			{
				(item, "miami"),
				(item2, "miami-tester")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string item3 = tuple.Item1;
				string item4 = tuple.Item2;
				string[] array2 = new string[3]
				{
					item3,
					Path.Combine(item3, "logs"),
					Path.Combine(item3, "updates")
				};
				for (int j = 0; j < array2.Length; j++)
				{
					foreach (string item7 in Files(array2[j], "*.log*"))
					{
						Grab(job, item7, item4, 8192);
					}
				}
				array2 = new string[11]
				{
					"install_state.json", "admin\\selected_guns.json", "admin\\custom_skins.json", "config\\hotswap_mode.json", "updates\\last_update_error.txt", "config\\installed_version.txt", "config\\region.json", "config\\minimap_layout.json", "fx_workshop\\draft.json", "fx_workshop\\installed.json",
					"backup\\arena_standalone\\meta.json"
				};
				foreach (string path in array2)
				{
					Grab(job, Path.Combine(item3, path), item4, 8192);
				}
				if (!Directory.Exists(Path.Combine(item3, "arena_works")))
				{
					continue;
				}
				SupportPlaceRecipes.Plan plan = SupportPlaceRecipes.Collect(item3, item4, withTree, 6291456L);
				foreach (SupportPlaceRecipes.Item file in plan.Files)
				{
					Grab(job, file.Src, file.ZipDir, 0);
				}
				job.Skipped.AddRange(plan.Skipped);
				AddText(job, item4 + "\\arena_works\\_assets.txt", plan.Manifest);
			}
			Grab(job, Path.Combine(AppIdentity.SharedRoot, "game_owner.json"), "miami-shared", 8192);
			Grab(job, Path.Combine(folderPath2, "MiamiGraphics", "optimization_baseline.json"), "miami", 8192);
			List<string> list2 = Dirs(folderPath2, "majestic-launcher*");
			foreach (string item8 in list2)
			{
				string sub = ((list2.Count > 1) ? ("majestic-launcher\\" + Path.GetFileName(item8)) : "majestic-launcher");
				foreach (string item9 in Files(Path.Combine(item8, "logs"), "*.log"))
				{
					Grab(job, item9, sub, 8192);
				}
				foreach (string item10 in Files(item8, "prefs*.json"))
				{
					Grab(job, item10, sub, 8192);
				}
			}
			foreach (string item11 in Dirs(folderPath, "MajesticLauncher*"))
			{
				Grab(job, Path.Combine(item11, "debug.log"), "majestic-launcher", 8192);
			}
			foreach (string item12 in Files(Path.Combine(folderPath3, "Rockstar Games", "Launcher"), "launcher*.log").OrderByDescending(File.GetLastWriteTimeUtc).Take(2))
			{
				Grab(job, item12, "rockstar-launcher", 192, 7);
			}
			string text = FindMultiplayer(list2);
			string text2 = null;
			List<FileInfo> list3 = new List<FileInfo>();
			string item5 = null;
			string source = "majestic.json";
			if (text != null)
			{
				Grab(job, Path.Combine(text, "majestic.json"), "majestic-game", 8192);
				Grab(job, Path.Combine(text, "logs", "cef.log"), "majestic-game", 8192);
				Grab(job, Path.Combine(text, "crashdumps", "crashinfo.pending"), "majestic-game", 8192);
				string text3 = Path.Combine(text, "mods", "graphics");
				Grab(job, Path.Combine(text3, "ReShade.log"), "majestic-graphics", 8192);
				foreach (string item13 in Files(text3, "ReShade*.ini"))
				{
					Grab(job, item13, "majestic-graphics", 8192);
				}
				List<string> list4 = Files(Path.Combine(text, "logs"), "client_*.log").OrderByDescending(Path.GetFileName).Take(3).ToList();
				foreach (string item14 in list4)
				{
					Grab(job, item14, "majestic-game", 8192);
				}
				text2 = list4.FirstOrDefault();
				list3 = (from p in Files(Path.Combine(text, "crashdumps"), "*.zip")
					select new FileInfo(p) into f
					orderby f.LastWriteTimeUtc descending
					select f).ToList();
				if (withDumps)
				{
					foreach (FileInfo item15 in list3.Take(3))
					{
						Grab(job, item15.FullName, "majestic-crashdumps", 0, 0, 5120);
					}
				}
				item5 = MajesticLocator.ReadGamePath(out source);
			}
			string text4 = FindRage();
			string item6 = null;
			List<string> list5 = new List<string>();
			if (text4 != null)
			{
				string text5 = Path.Combine(text4, "config.xml");
				Grab(job, text5, "ragemp", 8192);
				try
				{
					Match match = Regex.Match(File.ReadAllText(text5), "name=\"(?:game_v_path|gtav_path|game_path)\"\\s+value=\"([^\"]+)\"");
					if (match.Success)
					{
						item6 = match.Groups[1].Value;
					}
				}
				catch
				{
				}
				string[] array2 = new string[2] { "*.log", "*.txt" };
				foreach (string pattern in array2)
				{
					foreach (string item16 in Files(text4, pattern))
					{
						Grab(job, item16, "ragemp", 8192);
					}
					foreach (string item17 in Files(Path.Combine(text4, "clientdata"), pattern))
					{
						Grab(job, item17, "ragemp\\clientdata", 8192);
					}
				}
				if (withDumps)
				{
					foreach (FileInfo item18 in (from p in Files(Path.Combine(text4, "crashdumps"), "*")
						select new FileInfo(p) into f
						orderby f.LastWriteTimeUtc descending
						select f).Take(2))
					{
						Grab(job, item18.FullName, "ragemp\\crashdumps", 0, 0, 5120);
					}
				}
				try
				{
					foreach (string item19 in Dirs(Path.Combine(text4, "client_resources"), "*"))
					{
						foreach (string item20 in Dirs(Path.Combine(item19, "dlcpacks"), "*"))
						{
							FileInfo fileInfo = new FileInfo(Path.Combine(item20, "dlc.rpf"));
							list5.Add($"{Path.GetFileName(item19)}\\{Path.GetFileName(item20)}  {(fileInfo.Exists ? fileInfo.Length : 0):N0} б  {Directory.GetLastWriteTime(item20):dd.MM.yyyy}");
						}
					}
					if (list5.Count > 0)
					{
						AddText(job, "ragemp\\server_dlcpacks.txt", string.Join("\r\n", list5));
					}
				}
				catch
				{
				}
			}
			list.Add($"Собрано: {DateTime.Now:dd.MM.yyyy HH:mm:ss}   ПК: {Environment.MachineName}   (админ: {IsAdmin()})");
			list.AddRange(from l in launcherInfo.TrimEnd().Split('\n')
				select l.TrimEnd('\r'));
			list.Add(Wmi("Win32_OperatingSystem", (ManagementBaseObject o) => $"ОС: {o["Caption"]} {o["Version"]}"));
			list.Add(Wmi("Win32_ComputerSystem", (ManagementBaseObject o) => $"ОЗУ: {Convert.ToDouble(o["TotalPhysicalMemory"]) / 1073741824.0:0.0} ГБ"));
			list.Add(Wmi("Win32_Processor", (ManagementBaseObject o) => "CPU: " + o["Name"]?.ToString()?.Trim()));
			list.Add("GPU: " + WmiAll("Win32_VideoController", (ManagementBaseObject o) => $"{o["Name"]} [{o["DriverVersion"]}]"));
			list.Add("Диски: " + string.Join("  ", from d in DriveInfo.GetDrives()
				where d.DriveType == DriveType.Fixed && d.IsReady
				select $"{d.Name.TrimEnd('\\')} {d.AvailableFreeSpace / 1073741824:N0}/{d.TotalSize / 1073741824:N0} ГБ своб."));
			list.Add("Запущено сейчас: " + string.Join(", ", from n in (from p in Process.GetProcesses()
					select p.ProcessName into n
					where Regex.IsMatch(n, "Miami|majestic|GTA5|ragemp|PlayGTAV|Launcher", RegexOptions.IgnoreCase)
					select n).Distinct()
				orderby n
				select n));
			list.Add("Multiplayer (Majestic): " + (text ?? "не найдена"));
			(string, string)[] array3 = new (string, string)[3]
			{
				(gtaFromLauncher, "Miami"),
				(item5, source),
				(item6, "config.xml RAGE MP")
			};
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			(string, string)[] array4 = array3;
			for (int i = 0; i < array4.Length; i++)
			{
				var (text6, text7) = array4[i];
				if (string.IsNullOrEmpty(text6) || !Directory.Exists(text6))
				{
					continue;
				}
				string text8 = "GTA V (" + text7 + "): " + text6;
				if (!MajesticLocator.IsPlainGtaFolder(text6))
				{
					text8 += "   GTA5.exe в корне нет (своя копия игры Majestic?)";
				}
				FileInfo fileInfo2 = new FileInfo(Path.Combine(text6, "update", "update.rpf"));
				if (fileInfo2.Exists)
				{
					text8 += $"   update.rpf {fileInfo2.Length / 1048576:N0} МБ, изменён {fileInfo2.LastWriteTime:dd.MM.yyyy HH:mm}";
				}
				list.Add(text8);
				if (fileInfo2.Exists)
				{
					list.Add("  арены и свои паки в update.rpf: " + ArenaEntries(fileInfo2.FullName));
				}
				if (fileInfo2.Exists)
				{
					if (!scans.TryGetValue(fileInfo2.FullName, out RpfScan value))
					{
						value = ScanUpdateRpf(fileInfo2.FullName, cleanUpdateRpf, onStage);
						scans[fileInfo2.FullName] = value;
						onStage?.Invoke("files");
					}
					if (hashSet.Add(fileInfo2.FullName))
					{
						string text9 = "miami\\update_rpf_integrity" + ((hashSet.Count > 1) ? ("_" + hashSet.Count) : "") + ".txt";
						AddText(job, text9, string.Join("\r\n", value.Lines));
						list.Add($"  целостность update.rpf: {value.Summary}  (подробности: {text9})");
						string text10 = "miami\\update_tree" + ((hashSet.Count > 1) ? ("_" + hashSet.Count) : "") + ".txt";
						if (withTree)
						{
							AddText(job, text10, string.Join("\r\n", UpdateFolderTree(text6).Append("").Concat(value.TreeLines)));
							list.Add($"  дерево update.rpf: {value.TreeSummary}  (папка update и дерево: {text10})");
						}
						else
						{
							list.Add("  дерево update.rpf: " + value.TreeSummary + "  (файл с деревом не вложен: архив больше 15 МБ)");
						}
					}
					AddRockstarImageScan(job, list, text6, fileInfo2.FullName, cleanUpdateRpf, withTree, scans, hashSet2, onStage);
				}
				string text11 = Path.Combine(text6, "update", "x64", "dlcpacks", "miami_majestic", "dlc.rpf");
				if (File.Exists(text11))
				{
					list.Add($"  miami_majestic/dlc.rpf: {new FileInfo(text11).Length / 1024:N0} КБ, {File.GetLastWriteTime(text11):dd.MM.yyyy HH:mm}");
				}
				List<string> list6 = Foreign(text6);
				list.Add("  постороннее в папке игры: " + ((list6.Count > 0) ? string.Join(", ", list6) : "нет"));
				foreach (string item21 in DlcSoundHosts(text6))
				{
					list.Add("  звук набора в DLC: " + item21);
				}
				AppendHotSwapImage(job, list, text6, cleanUpdateRpf, scans, hashSet2, onStage);
			}
			if (!array3.Any(((string Path, string Src) c) => !string.IsNullOrEmpty(c.Path) && Directory.Exists(c.Path)))
			{
				list.Add("GTA V: папка не найдена (ни в Miami, ни в majestic.json, ни в конфиге RAGE MP)");
			}
			AddGtaSettings(job, list);
			if (text != null)
			{
				string text12 = Path.Combine(text, "mods", "graphics");
				List<string> list7 = (Directory.Exists(text12) ? Directory.EnumerateFileSystemEntries(text12).Select(Path.GetFileName).ToList() : new List<string>());
				list.Add("Majestic mods\\graphics: " + ((list7.Count > 0) ? string.Join(", ", list7) : "пусто"));
				list.AddRange(MajesticGraphicsSummary(list2, text12));
				list.Add(MajesticSessionModsLine(Path.Combine(text, "logs")));
			}
			list.Add("RAGE MP: " + (text4 ?? "не найден") + ((list5.Count > 0) ? $"   паков серверов: {list5.Count} (ragemp\\server_dlcpacks.txt)" : ""));
			list.Add("Антивирусы: " + WmiAll("AntiVirusProduct", (ManagementBaseObject o) =>
			{
				int num2 = Convert.ToInt32(o["productState"]);
				return $"{o["displayName"]} ({(((num2 & 0x1000) != 0) ? "вкл" : "выкл")})";
			}, "root\\SecurityCenter2"));
			List<string> list8 = list;
			int? num = AppControlPolicy.SmartAppControlState();
			string text13;
			if (num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				text13 = valueOrDefault switch
				{
					0 => "выкл", 
					1 => "ВКЛ (режет неподписанные DLL)", 
					2 => "режим оценки (режет неподписанные DLL)", 
					_ => $"состояние {valueOrDefault}", 
				};
			}
			else
			{
				text13 = "нет в системе";
			}
			list8.Add("Smart App Control: " + text13);
			list.Add("");
			list.Add("=== ФАЙЛЫ ===");
			list.AddRange(job.Report);
			if (job.Skipped.Count > 0)
			{
				list.Add("--- не взяты ---");
				list.AddRange(job.Skipped);
			}
			if (!withDumps)
			{
				list.Add("Крашдампы не вложены: архив с ними больше 15 МБ.");
			}
			if (list3.Count > 0)
			{
				list.Add("");
				list.Add("=== КРАШДАМПЫ MAJESTIC (в архиве три последних, здесь последние 10) ===");
				foreach (FileInfo item22 in list3.Take(10))
				{
					list.Add($"  {item22.Name}  {item22.Length / 1024:N0} KB  {item22.LastWriteTime:dd.MM.yyyy HH:mm}");
				}
			}
			if (text2 != null)
			{
				AppendClientDigest(list, text2);
			}
			AddText(job, "_СВОДКА.txt", string.Join("\r\n", list));
			files = job.Files;
		}
		return (Zip: memoryStream.ToArray(), Files: files);
	}

	private static void AppendHotSwapImage(Job job, List<string> summary, string gta, string? cleanUpdateRpf, Dictionary<string, RpfScan> scans, HashSet<string> written, Action<string>? onStage)
	{
		List<string> list;
		string text;
		HotSwapPhase phase;
		try
		{
			list = GameFileSwapper.ReadSet(gta);
			if (list.Count == 0)
			{
				return;
			}
			text = HotSwapPaths.ImageRoot(gta);
			phase = HotSwapJournal.Read(gta).Phase;
		}
		catch (Exception ex)
		{
			summary.Add("  режим Rockstar: образ не прочитан - " + ex.Message);
			return;
		}
		if (!written.Add(text))
		{
			return;
		}
		bool flag = phase == HotSwapPhase.Idle;
		summary.Add($"  режим Rockstar: образ {text}, файлов в наборе {list.Count}, фаза {phase} - " + (flag ? "в папке игры чистые копии (их и проверяли выше), моды - в образе" : "моды сейчас подставлены в игру"));
		List<string> list2 = new List<string>();
		foreach (string item in list)
		{
			FileInfo fileInfo = new FileInfo(HotSwapPaths.ModdedPath(gta, item));
			if (!fileInfo.Exists)
			{
				summary.Add($"  образ {item}: копии модов нет ({fileInfo.FullName})" + (flag ? "" : " - она подставлена в игру"));
				continue;
			}
			string text2 = $"  образ {item}: {fileInfo.Length / 1048576:N0} МБ, изменён {fileInfo.LastWriteTime:dd.MM.yyyy HH:mm}";
			if (!item.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				summary.Add(text2);
				continue;
			}
			if (!scans.TryGetValue(fileInfo.FullName, out RpfScan value))
			{
				value = ScanUpdateRpf(fileInfo.FullName, ImageCleanReference(gta, item, cleanUpdateRpf, flag), onStage, "образа " + item, withTree: false);
				scans[fileInfo.FullName] = value;
				onStage?.Invoke("files");
			}
			summary.Add(text2 + " - целостность: " + value.Summary);
			list2.Add("=== ОБРАЗ РЕЖИМА ROCKSTAR: " + item + " (то, что подставляется в игру при запуске) ===");
			list2.AddRange(value.Lines);
			list2.Add("");
		}
		if (list2.Count != 0)
		{
			string text3 = "miami\\hotswap_image_integrity" + ((written.Count > 1) ? ("_" + written.Count) : "") + ".txt";
			AddText(job, text3, string.Join("\r\n", list2));
			summary.Add("  целостность образа: подробности в " + text3);
		}
	}

	private static string? ImageCleanReference(string gta, string rel, string? cleanUpdateRpf, bool idle)
	{
		if (string.Equals(rel, "update\\update.rpf", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(cleanUpdateRpf) && File.Exists(cleanUpdateRpf))
		{
			return cleanUpdateRpf;
		}
		try
		{
			string text = HotSwapPaths.CleanPath(gta, rel);
			if (File.Exists(text))
			{
				return text;
			}
			string text2 = HotSwapPaths.GamePath(gta, rel);
			return (idle && File.Exists(text2)) ? text2 : null;
		}
		catch
		{
			return null;
		}
	}

	private static List<string> UpdateFolderTree(string gta)
	{
		string text = Path.Combine(gta, "update");
		List<string> lines = new List<string> { "=== ПАПКА update НА ДИСКЕ: " + text + " ===" };
		try
		{
			if (Directory.Exists(text))
			{
				Walk(new DirectoryInfo(text), 0);
			}
			else
			{
				lines.Add("нет папки");
			}
		}
		catch (Exception ex)
		{
			lines.Add("не прочитана: " + ex.Message);
		}
		return lines;
		void Walk(DirectoryInfo dir, int depth)
		{
			string text2 = new string(' ', depth * 2);
			foreach (FileInfo item in dir.EnumerateFiles().OrderBy((FileInfo f) => f.Name, StringComparer.OrdinalIgnoreCase))
			{
				lines.Add($"{text2}  {item.Name}  {item.Length:N0} б  {item.LastWriteTime:dd.MM.yyyy HH:mm}");
			}
			foreach (DirectoryInfo item2 in dir.EnumerateDirectories().OrderBy((DirectoryInfo d) => d.Name, StringComparer.OrdinalIgnoreCase))
			{
				lines.Add(text2 + "  " + item2.Name + "/");
				if ((item2.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					lines.Add(text2 + "    (ссылка, не обходится)");
				}
				else
				{
					try
					{
						Walk(item2, depth + 1);
					}
					catch (Exception ex2)
					{
						lines.Add(text2 + "    не прочитана: " + ex2.Message);
					}
				}
			}
		}
	}

	private static string ArenaEntries(string updateRpf)
	{
		try
		{
			List<string> list = (from p in LiveArenaInstaller.PlainEntries(updateRpf)
				where p.Contains("arena") || p.Contains("vex_") || p.Contains("mizaro") || p.StartsWith("miami_")
				select p).OrderBy((string p) => p, StringComparer.Ordinal).ToList();
			return (list.Count == 0) ? "нет" : ($"{list.Count}: " + string.Join(", ", list.Take(60)));
		}
		catch (Exception ex)
		{
			return "не прочитан: " + ex.Message;
		}
	}

	private static void AppendClientDigest(List<string> summary, string path)
	{
		try
		{
			List<string> source = (from l in ReadShared(path).Split('\n')
				select l.TrimEnd('\r')).ToList();
			summary.Add("");
			summary.Add("=== ПОСЛЕДНИЙ СЕАНС MAJESTIC: " + Path.GetFileName(path) + " ===");
			summary.Add("--- ошибки (последние 40, без штатного шума) ---");
			Regex err = new Regex("crash|exception|fatal|\\[error\\]|failed|ERR_", RegexOptions.IgnoreCase);
			summary.AddRange(from x in (from x in source.Select((string l, int i) => (l: l, i: i))
					where err.IsMatch(x.l) && !Regex.IsMatch(x.l, "Store not found|Failed to find store", RegexOptions.IgnoreCase)
					select x).TakeLast(40)
				select $"  {x.i + 1}: {x.l.Trim()}");
			summary.Add("--- последние 30 строк файла ---");
			summary.AddRange(from l in source.Where((string l) => l.Length > 0).TakeLast(30)
				select "  " + l.Trim());
		}
		catch
		{
		}
	}

	private static IEnumerable<string> MajesticGraphicsSummary(IReadOnlyList<string> mlDirs, string gfx)
	{
		string logsDir = mlDirs.Select((string d) => Path.Combine(d, "logs")).FirstOrDefault((string d) => File.Exists(Path.Combine(d, "main.log")));
		if (logsDir == null)
		{
			yield break;
		}
		MajesticLaunchInfo launch = MajesticLauncherLog.ReadLastLaunch(logsDir);
		if (launch != null)
		{
			bool? modSupport = launch.ModSupport;
			string text;
			if (modSupport.HasValue)
			{
				text = ((modSupport != true) ? "ВЫКЛ" : "вкл");
			}
			else
			{
				text = "не видно";
			}
			string value = text;
			string value2;
			if (launch.ReshadeInjected)
			{
				value2 = "внедрён в игру";
			}
			else
			{
				value2 = (launch.ReshadeDetected ? "лежит в mods\\graphics, но НЕ внедрён" : "не найден");
			}
			yield return $"Majestic, последний запуск {launch.At:dd.MM.yyyy HH:mm}: поддержка модов {value}, ReShade {value2}";
		}
		MajesticLocator majesticLocator = MajesticLocator.Locate();
		(bool? Value, DateTime WrittenAt) tuple = majesticLocator.ReadPrefsModSupport();
		bool? item = tuple.Value;
		DateTime item2 = tuple.WrittenAt;
		string text4;
		if (majesticLocator.PrefsFilePaths.Count != 0)
		{
			string text2 = string.Join(", ", majesticLocator.PrefsFilePaths.Select(Path.GetFileName));
			string text3;
			if (item.HasValue)
			{
				bool valueOrDefault = item == true;
				text3 = $", enableModSupport={(valueOrDefault ? "true" : "false")} ({item2:dd.MM HH:mm})";
			}
			else
			{
				text3 = ", флага нет";
			}
			text4 = text2 + text3;
		}
		else
		{
			text4 = "файлов нет - Miami не может сам включить моды, только игрок в настройках Majestic";
		}
		yield return "  настройки Majestic (prefs*.json): " + text4;
		IReadOnlyList<MajesticGraphicsModEvent> readOnlyList = MajesticLauncherLog.ReadGraphicsModEvents(logsDir);
		if (readOnlyList.Count > 0)
		{
			yield return "  графика из каталога Majestic: " + string.Join("; ", from e in readOnlyList.TakeLast(8)
				select $"{e.At:dd.MM HH:mm} {(e.Installed ? "поставил" : "удалил")} {e.ModId}");
		}
		FileInfo fileInfo = new FileInfo(Path.Combine(gfx, "ReShade.log"));
		if (fileInfo.Exists && launch != null && launch.At > DateTime.MinValue && fileInfo.LastWriteTime < launch.At)
		{
			yield return $"  ВНИМАНИЕ: ReShade.log от {fileInfo.LastWriteTime:dd.MM HH:mm} старше последнего запуска - " + "в нём прошлый сеанс, в последнем ReShade не загружался";
		}
	}

	private static string MajesticSessionModsLine(string logsDir)
	{
		IReadOnlyList<MajesticPack> readOnlyList = MajesticPacks.Detect(logsDir);
		if (readOnlyList.Count == 0)
		{
			return "  Majestic, последний заход: модов из каталога и паков из настроек нет";
		}
		List<string> list = (from g in readOnlyList.Where((MajesticPack p) => p.Catalog).GroupBy((MajesticPack p) => p.Name, StringComparer.OrdinalIgnoreCase)
			select MajesticPacks.Label(g.First()) + " [" + string.Join(", ", g.Select((MajesticPack p) => p.Kind)) + "]").ToList();
		List<string> list2 = (from p in readOnlyList
			where !p.Catalog
			select p.Name).ToList();
		return "  Majestic, последний заход: моды из каталога Majestic - " + ((list.Count > 0) ? string.Join("; ", list) : "нет") + "; паки из настроек - " + ((list2.Count > 0) ? string.Join(", ", list2) : "нет");
	}

	private static void Grab(Job job, string src, string sub, int maxKb, int maxAgeDays = 0, int skipOverKb = 0)
	{
		FileInfo fileInfo;
		try
		{
			fileInfo = new FileInfo(src);
			if (!fileInfo.Exists)
			{
				return;
			}
		}
		catch
		{
			return;
		}
		string text = sub + "\\" + fileInfo.Name;
		if (maxAgeDays > 0 && fileInfo.LastWriteTime < DateTime.Now.AddDays(-maxAgeDays))
		{
			job.Skipped.Add($"{text,-52} {fileInfo.Length / 1024,8:N0} KB  {fileInfo.LastWriteTime:dd.MM HH:mm}  (старше {maxAgeDays} дн.)");
			return;
		}
		if (skipOverKb > 0 && fileInfo.Length > (long)skipOverKb * 1024L)
		{
			job.Skipped.Add($"{text,-52} {fileInfo.Length / 1024,8:N0} KB  {fileInfo.LastWriteTime:dd.MM HH:mm}  (больше {skipOverKb / 1024} МБ)");
			return;
		}
		try
		{
			using FileStream fileStream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			ZipArchiveEntry zipArchiveEntry = job.Zip.CreateEntry(text.Replace('\\', '/'), CompressionLevel.Optimal);
			zipArchiveEntry.LastWriteTime = fileInfo.LastWriteTime;
			using Stream stream = zipArchiveEntry.Open();
			long num = (long)maxKb * 1024L;
			if (maxKb > 0 && fileStream.Length > num)
			{
				fileStream.Seek(-num, SeekOrigin.End);
				byte[] array = new byte[num];
				int i;
				int num2;
				for (i = 0; i < num; i += num2)
				{
					num2 = fileStream.Read(array, i, (int)(num - i));
					if (num2 <= 0)
					{
						break;
					}
				}
				int num3 = Array.IndexOf(array, (byte)10, 0, i);
				int num4 = ((num3 >= 0 && num3 < i - 1) ? (num3 + 1) : 0);
				byte[] bytes = Encoding.ASCII.GetBytes($"### MiamiLogs: truncated, last {(i - num4) / 1024} KB of {fileInfo.Length / 1024} KB ###\r\n");
				stream.Write(bytes);
				stream.Write(array, num4, i - num4);
				job.Report.Add($"{text,-52} {fileInfo.Length / 1024,8:N0} KB  {fileInfo.LastWriteTime:dd.MM HH:mm}  (обрезан до последних {maxKb} КБ)");
			}
			else
			{
				fileStream.CopyTo(stream);
				job.Report.Add($"{text,-52} {fileInfo.Length / 1024,8:N0} KB  {fileInfo.LastWriteTime:dd.MM HH:mm}");
			}
			job.Files++;
		}
		catch (Exception ex)
		{
			job.Report.Add($"{text,-52} НЕ СКОПИРОВАН: {ex.Message}");
		}
	}

	private static void AddText(Job job, string name, string text)
	{
		using StreamWriter streamWriter = new StreamWriter(job.Zip.CreateEntry(name.Replace('\\', '/'), CompressionLevel.Optimal).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
		streamWriter.Write(text);
	}

	private static string ReadShared(string path)
	{
		using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using StreamReader streamReader = new StreamReader(stream);
		return streamReader.ReadToEnd();
	}

	private static List<string> Files(string dir, string pattern)
	{
		try
		{
			return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern).ToList() : new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static List<string> Dirs(string dir, string pattern)
	{
		try
		{
			return Directory.Exists(dir) ? Directory.GetDirectories(dir, pattern).ToList() : new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static string? FindMultiplayer(List<string> mlDirs)
	{
		string text = null;
		Regex regex = new Regex("multiplayerPath:\\s*'([^']+)'");
		foreach (string mlDir in mlDirs)
		{
			foreach (string item in Files(Path.Combine(mlDir, "logs"), "main*.log").OrderBy(Path.GetFileName))
			{
				try
				{
					Match match = regex.Matches(ReadShared(item)).LastOrDefault();
					if (match != null)
					{
						text = match.Groups[1].Value.Replace("\\\\", "\\");
					}
				}
				catch
				{
				}
			}
		}
		if (text != null && Directory.Exists(text))
		{
			return text;
		}
		return mlDirs.Select((string d) => Path.Combine(d, "Multiplayer")).FirstOrDefault(Directory.Exists);
	}

	private static string? FindRage()
	{
		List<string> list = new List<string>();
		(RegistryKey, string)[] array = new (RegistryKey, string)[3]
		{
			(Registry.CurrentUser, "Software\\RAGE-MP"),
			(Registry.LocalMachine, "SOFTWARE\\RAGE-MP"),
			(Registry.LocalMachine, "SOFTWARE\\WOW6432Node\\RAGE-MP")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (registryKey, name) = array[i];
			try
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
				list.Add(registryKey2?.GetValue("rage_path") as string);
			}
			catch
			{
			}
		}
		list.Add("C:\\RAGEMP");
		list.Add("D:\\RAGEMP");
		list.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RAGEMP"));
		return list.FirstOrDefault((string c) => !string.IsNullOrEmpty(c) && Directory.Exists(c));
	}

	private static List<string> DlcSoundHosts(string gtaRoot)
	{
		List<string> list = new List<string>();
		try
		{
			string path = AppDataRoot.BackupDir("sounds", "awc");
			string path2 = Path.Combine(path, "_hostmap.json");
			if (!File.Exists(path2))
			{
				return list;
			}
			Dictionary<string, string> dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path2));
			if (dictionary == null)
			{
				return list;
			}
			string defaultRoot = AwcHostBackups.DefaultRoot;
			foreach (var (text3, rel) in dictionary)
			{
				string text4 = HotSwapPaths.NormalizeRel(rel);
				if (!text4.StartsWith("update\\x64\\dlcpacks\\", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string text5 = Path.Combine(gtaRoot, text4);
				if (File.Exists(text5))
				{
					string[] array = text4.Split('\\');
					string text6 = ((array.Length > 3) ? array[3] : text4);
					byte[] array2 = PatchCustomizationSupport.ReadAudioFileFromArchive(text5, text3);
					string text7 = AwcHostBackups.Existing(defaultRoot, text4);
					byte[] array3 = ((text7 != null) ? PatchCustomizationSupport.ReadAudioFileFromArchive(text7, text3) : null);
					string value = "копия архива Rockstar";
					if (array3 == null || array3.Length <= 0)
					{
						string path3 = Path.Combine(path, text3);
						array3 = (File.Exists(path3) ? File.ReadAllBytes(path3) : null);
						value = "бэкап .awc, мог сняться с уже изменённого архива";
					}
					string value2;
					if (array2 == null)
					{
						value2 = "звука в архиве нет";
					}
					else if (array3 == null || array3.Length <= 0)
					{
						value2 = "оригинала для сверки нет";
					}
					else
					{
						value2 = (array2.AsSpan().SequenceEqual(array3) ? "оригинал" : ("НЕ оригинал, в архиве звук набора: сервер может выкинуть с ошибкой " + text6 + ", лечится проверкой файлов в Rockstar Games Launcher"));
					}
					list.Add($"{text6}\\dlc.rpf {text3}: {value2} (сверка: {value}; архив изменён {File.GetLastWriteTime(text5):dd.MM.yyyy HH:mm})");
				}
			}
		}
		catch (Exception ex)
		{
			list.Add($"не проверено ({ex.GetType().Name}: {ex.Message})");
		}
		return list;
	}

	private static List<string> Foreign(string dir)
	{
		try
		{
			return (from n in (from p in ForeignPatterns.SelectMany((string p) => Directory.EnumerateFileSystemEntries(dir, p))
					select Path.GetFileName(p)).Distinct(StringComparer.OrdinalIgnoreCase)
				orderby n
				select n).ToList();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static bool IsAdmin()
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return false;
		}
	}

	private static string Wmi(string cls, Func<ManagementBaseObject, string> fmt, string scope = "root\\cimv2")
	{
		string text = WmiAll(cls, fmt, scope);
		if (text.Length <= 0)
		{
			return cls + ": нет данных";
		}
		return text.Split(" | ")[0];
	}

	private static string WmiAll(string cls, Func<ManagementBaseObject, string> fmt, string scope = "root\\cimv2")
	{
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(scope, "SELECT * FROM " + cls);
			managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(5.0);
			List<string> list = new List<string>();
			foreach (ManagementBaseObject item in managementObjectSearcher.Get())
			{
				using (item)
				{
					try
					{
						list.Add(fmt(item));
					}
					catch
					{
					}
				}
			}
			return string.Join(" | ", list);
		}
		catch
		{
			return "не ответил";
		}
	}
}
