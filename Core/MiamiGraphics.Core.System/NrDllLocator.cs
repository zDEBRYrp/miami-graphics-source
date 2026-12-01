using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace MiamiGraphics.Core.System;

public static class NrDllLocator
{
	public sealed record Candidate(string Path, Version? FileVersion, long SizeBytes, DateTime LastWriteUtc);

	public const string FileName = "nvngx_dlssnr.dll";

	public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(40.0);

	public const string NvidiaPublisher = "NVIDIA Corporation";

	public static bool IsTrusted(string path, Func<string, bool>? alsoAccept = null)
	{
		if (Authenticode.IsSignedBy(path, "NVIDIA Corporation"))
		{
			return true;
		}
		try
		{
			return alsoAccept?.Invoke(path) ?? false;
		}
		catch
		{
			return false;
		}
	}

	public static Candidate? Find(Action<string>? report = null, TimeSpan? budget = null, CancellationToken ct = default(CancellationToken), Func<string, bool>? alsoAccept = null)
	{
		CancellationToken token;
		List<Candidate> found;
		HashSet<string> seen;
		using (CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct))
		{
			cancellationTokenSource.CancelAfter(budget ?? DefaultBudget);
			token = cancellationTokenSource.Token;
			found = new List<Candidate>();
			seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (root, maxDepth) in FastRoots())
			{
				Probe(root, recurse: true, maxDepth);
			}
			if (found.Count > 0)
			{
				return Best(found);
			}
			foreach (string item in UserRoots())
			{
				Probe(item, recurse: true, 6);
			}
			if (found.Count > 0)
			{
				return Best(found);
			}
			foreach (string item2 in GameRoots())
			{
				Probe(item2, recurse: true, 10);
			}
			return (found.Count > 0) ? Best(found) : null;
		}
		void Probe(string? text, bool recurse, int maxDepth2 = 64)
		{
			if (string.IsNullOrWhiteSpace(text) || token.IsCancellationRequested || !Directory.Exists(text))
			{
				return;
			}
			try
			{
				report?.Invoke(text);
			}
			catch
			{
			}
			foreach (Candidate item3 in Scan(text, recurse, maxDepth2, token, alsoAccept))
			{
				if (seen.Add(item3.Path))
				{
					found.Add(item3);
				}
			}
		}
	}

	private static Candidate Best(List<Candidate> list)
	{
		return (from c in list
			orderby c.FileVersion ?? new Version(0, 0) descending, c.LastWriteUtc descending
			select c).First();
	}

	private static IEnumerable<Candidate> Scan(string root, bool recurse, int maxDepth, CancellationToken token, Func<string, bool>? alsoAccept)
	{
		EnumerationOptions enumerationOptions = new EnumerationOptions
		{
			RecurseSubdirectories = recurse,
			MaxRecursionDepth = maxDepth,
			IgnoreInaccessible = true,
			AttributesToSkip = FileAttributes.ReparsePoint,
			MatchCasing = MatchCasing.CaseInsensitive
		};
		IEnumerable<string> enumerable;
		try
		{
			enumerable = Directory.EnumerateFiles(root, "nvngx_dlssnr.dll", enumerationOptions);
		}
		catch
		{
			yield break;
		}
		using IEnumerator<string> e = enumerable.GetEnumerator();
		while (!token.IsCancellationRequested)
		{
			bool flag;
			try
			{
				flag = e.MoveNext();
			}
			catch
			{
				break;
			}
			if (!flag)
			{
				break;
			}
			Candidate candidate = Validate(e.Current, alsoAccept);
			if (candidate != null)
			{
				yield return candidate;
			}
		}
	}

	private static Candidate? Validate(string path, Func<string, bool>? alsoAccept)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length < 524288)
			{
				return null;
			}
			if (!IsTrusted(path, alsoAccept))
			{
				return null;
			}
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(path);
			Version fileVersion = null;
			if (versionInfo.FileMajorPart > 0 || versionInfo.FileMinorPart > 0 || versionInfo.FileBuildPart > 0)
			{
				fileVersion = new Version(versionInfo.FileMajorPart, versionInfo.FileMinorPart, versionInfo.FileBuildPart, versionInfo.FilePrivatePart);
			}
			return new Candidate(path, fileVersion, fileInfo.Length, fileInfo.LastWriteTimeUtc);
		}
		catch
		{
			return null;
		}
	}

	private static IEnumerable<(string? Root, int Depth)> FastRoots()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
		string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		yield return (Root: Path.Combine(folderPath, "majestic-launcher", "Multiplayer"), Depth: 4);
		yield return (Root: Path.Combine(programData, "NVIDIA"), Depth: 4);
		yield return (Root: Path.Combine(programData, "NVIDIA Corporation"), Depth: 4);
		yield return (Root: Path.Combine(localAppData, "NVIDIA"), Depth: 4);
		yield return (Root: Path.Combine(localAppData, "NVIDIA Corporation"), Depth: 4);
		yield return (Root: Path.Combine(programFiles, "NVIDIA Corporation"), Depth: 4);
		yield return (Root: Path.Combine(programFiles, "NVIDIA"), Depth: 4);
		yield return (Root: Path.Combine(programFilesX86, "NVIDIA Corporation"), Depth: 4);
		string path = Path.Combine(windows, "System32", "DriverStore", "FileRepository");
		if (Directory.Exists(path))
		{
			IEnumerable<string> enumerable;
			try
			{
				enumerable = Directory.EnumerateDirectories(path, "nv*", SearchOption.TopDirectoryOnly);
			}
			catch
			{
				enumerable = Array.Empty<string>();
			}
			foreach (string item2 in enumerable)
			{
				yield return (Root: item2, Depth: 3);
			}
		}
		yield return (Root: Path.Combine(windows, "System32"), Depth: 0);
		string item = null;
		try
		{
			item = new HardwareLocator().FindGtaPath();
		}
		catch
		{
		}
		yield return (Root: item, Depth: 2);
	}

	private static IEnumerable<string?> UserRoots()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		yield return Path.Combine(folderPath, "Downloads");
		yield return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
		yield return Environment.GetFolderPath(Environment.SpecialFolder.Personal);
	}

	private static IEnumerable<string?> GameRoots()
	{
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string steam = null;
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node\\Valve\\Steam") ?? Registry.LocalMachine.OpenSubKey("SOFTWARE\\Valve\\Steam");
			steam = registryKey?.GetValue("InstallPath")?.ToString();
		}
		catch
		{
		}
		if (!string.IsNullOrEmpty(steam))
		{
			string path = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
			if (File.Exists(path))
			{
				string input = "";
				try
				{
					input = File.ReadAllText(path);
				}
				catch
				{
				}
				foreach (Match item in Regex.Matches(input, "\"path\"\\s+\"([^\"]+)\""))
				{
					string text = Path.Combine(item.Groups[1].Value.Replace("\\\\", "\\"), "steamapps", "common");
					if (seen.Add(text))
					{
						yield return text;
					}
				}
			}
			string text2 = Path.Combine(steam, "steamapps", "common");
			if (seen.Add(text2))
			{
				yield return text2;
			}
		}
		string path2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
		if (Directory.Exists(path2))
		{
			IEnumerable<string> enumerable;
			try
			{
				enumerable = Directory.EnumerateFiles(path2, "*.item");
			}
			catch
			{
				enumerable = Array.Empty<string>();
			}
			foreach (string item2 in enumerable)
			{
				string text3 = null;
				try
				{
					using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(item2));
					if (jsonDocument.RootElement.TryGetProperty("InstallLocation", out var value))
					{
						text3 = value.GetString();
					}
				}
				catch
				{
				}
				if (!string.IsNullOrEmpty(text3) && seen.Add(text3))
				{
					yield return text3;
				}
			}
		}
		DriveInfo[] array;
		try
		{
			array = DriveInfo.GetDrives();
		}
		catch
		{
			array = Array.Empty<DriveInfo>();
		}
		DriveInfo[] array2 = array;
		foreach (DriveInfo d in array2)
		{
			if (d.DriveType != DriveType.Fixed)
			{
				continue;
			}
			string[] array3 = new string[5] { "Games", "Игры", "SteamLibrary", "Epic Games", "Program Files\\Epic Games" };
			foreach (string path3 in array3)
			{
				string text4 = Path.Combine(d.RootDirectory.FullName, path3);
				if (seen.Add(text4))
				{
					yield return text4;
				}
			}
		}
	}
}
