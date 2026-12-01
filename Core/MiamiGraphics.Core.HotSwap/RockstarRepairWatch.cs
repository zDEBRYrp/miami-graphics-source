using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MiamiGraphics.Core.HotSwap;

public static class RockstarRepairWatch
{
	public readonly record struct Snapshot(IReadOnlyList<string> Processes, IReadOnlyList<string> Partials)
	{
		public bool RepairInProgress => Partials.Count > 0;

		public bool LauncherAlive => Processes.Any((string p) => p.StartsWith("Launcher ", StringComparison.OrdinalIgnoreCase) || p.StartsWith("LauncherPatcher ", StringComparison.OrdinalIgnoreCase));

		public string Describe()
		{
			return $"процессы Rockstar: [{((Processes.Count == 0) ? "нет" : string.Join(", ", Processes))}], следы докачки: [{((Partials.Count == 0) ? "нет" : string.Join(", ", Partials))}]";
		}
	}

	public sealed class RepairMark
	{
		public string? Rel { get; set; }

		public string? WasStamp { get; set; }

		public string? NowStamp { get; set; }

		public string? Who { get; set; }

		public string? AtUtc { get; set; }
	}

	public static readonly string[] LauncherProcesses = new string[6] { "Launcher", "RockstarService", "SocialClubHelper", "LauncherPatcher", "RockstarErrorHandler", "PlayGTAV" };

	private static readonly string[] PartialSuffixes = new string[4] { ".part", ".partial", ".download", ".rgl_tmp" };

	private const string OwnTempSuffix = ".mgswap.tmp";

	private const int PartialFreshMinutes = 10;

	public static Snapshot Probe(string gtaRoot)
	{
		List<string> list = new List<string>();
		try
		{
			Process[] processes = Process.GetProcesses();
			foreach (Process p in processes)
			{
				try
				{
					if (LauncherProcesses.Any((string n) => string.Equals(p.ProcessName, n, StringComparison.OrdinalIgnoreCase)))
					{
						list.Add($"{p.ProcessName} (pid {p.Id})");
					}
				}
				catch
				{
				}
				finally
				{
					p.Dispose();
				}
			}
		}
		catch
		{
		}
		List<string> list2 = new List<string>();
		try
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in HotSwapPaths.RelPaths.Concat(HotSwapPaths.AwcHostRelPaths(gtaRoot)))
			{
				string directoryName = Path.GetDirectoryName(HotSwapPaths.GamePath(gtaRoot, item));
				if (!string.IsNullOrWhiteSpace(directoryName) && Directory.Exists(directoryName))
				{
					hashSet.Add(directoryName);
				}
			}
			DateTime utcNow = DateTime.UtcNow;
			foreach (string item2 in hashSet)
			{
				foreach (string f in Directory.EnumerateFiles(item2, "*", SearchOption.TopDirectoryOnly))
				{
					if (f.EndsWith(".mgswap.tmp", StringComparison.OrdinalIgnoreCase) || !PartialSuffixes.Any((string s) => f.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
					{
						continue;
					}
					try
					{
						FileInfo fileInfo = new FileInfo(f);
						if (fileInfo.Exists && !((utcNow - fileInfo.LastWriteTimeUtc).TotalMinutes > 10.0))
						{
							list2.Add(Path.GetFileName(f));
						}
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
		return new Snapshot(list, list2);
	}

	private static string MarkPath(string gtaRoot)
	{
		return Path.Combine(HotSwapPaths.ImageRoot(gtaRoot), "repair.json");
	}

	public static void Mark(string gtaRoot, string rel, string wasStamp, string nowStamp, string who)
	{
		try
		{
			if (Read(gtaRoot) == null)
			{
				string path = MarkPath(gtaRoot);
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, JsonSerializer.Serialize(new RepairMark
				{
					Rel = rel,
					WasStamp = wasStamp,
					NowStamp = nowStamp,
					Who = who,
					AtUtc = DateTime.UtcNow.ToString("O")
				}, new JsonSerializerOptions
				{
					WriteIndented = true
				}));
				HotSwapLog.Write("rockstar", $"обнаружен ремонт Rockstar: {rel} переписан под нами (был {wasStamp}, стал {nowStamp}); {who}. " + "Образ собран под старую версию игры - подмена запрещена до пересборки.");
			}
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("rockstar", "не записался маркер ремонта", ex);
		}
	}

	public static RepairMark? Read(string gtaRoot)
	{
		try
		{
			string path = MarkPath(gtaRoot);
			if (!File.Exists(path))
			{
				return null;
			}
			return JsonSerializer.Deserialize<RepairMark>(File.ReadAllText(path));
		}
		catch
		{
			return null;
		}
	}

	public static void Clear(string gtaRoot)
	{
		try
		{
			File.Delete(MarkPath(gtaRoot));
		}
		catch
		{
		}
	}
}
