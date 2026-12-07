using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class GpsRoutesService
{
	public sealed record Probe(bool Present, bool Ours, bool VanillaKnown, int Changed, int Total)
	{
		public bool Foreign
		{
			get
			{
				if (Present && !Ours && VanillaKnown)
				{
					return Changed >= 10;
				}
				return false;
			}
		}
	}

	private sealed class State
	{
		public Dictionary<string, string>? Ours { get; set; }

		public bool HasBase { get; set; }
	}

	public const string PathsRpf = "x64/levels/gta5/paths.rpf";

	public const string FileName = "paths.rpf";

	public const int ForeignMinChanged = 10;

	internal static string? CleanCopyForTests { get; set; }

	private static State ReadState(string dir)
	{
		try
		{
			State state = AtomicFile.ReadJson<State>(Path.Combine(dir, "state.json"));
			if (state != null)
			{
				return state;
			}
		}
		catch
		{
		}
		return new State();
	}

	private static void WriteState(string dir, State s)
	{
		Directory.CreateDirectory(dir);
		AtomicFile.WriteAllText(Path.Combine(dir, "state.json"), JsonSerializer.Serialize(s));
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b));
	}

	private static string Leaf(string path)
	{
		int num = path.LastIndexOf('/') + 1;
		return path.Substring(num, path.Length - num).ToLowerInvariant();
	}

	public static Dictionary<string, string> PackFingerprint(byte[] pack)
	{
		Dictionary<string, string> res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		using (MemoryStream stream = new MemoryStream(pack, writable: false))
		{
			using IArchive archive = RageArchiveWrapper7.Open(stream, "paths.rpf", leaveOpen: true);
			Walk(archive.Root);
			return res;
		}
		void Walk(IArchiveDirectory d)
		{
			IArchiveFile[] files = d.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				if (GpsPathTransform.YndName.IsMatch(archiveFile.Name))
				{
					res[archiveFile.Name.ToLowerInvariant()] = Sha(PatchCustomizationSupport.GetRealFileBytes(archiveFile));
				}
			}
			IArchiveDirectory[] directories = d.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				Walk(directories[i]);
			}
		}
	}

	internal static byte[]? ReadPathsRpfRaw(string rpfPath, string archiveName)
	{
		using FileStream stream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using IArchive archive = RageArchiveWrapper7.Open(stream, archiveName, leaveOpen: true);
		IArchiveDirectory archiveDirectory = archive.Root;
		string[] parts = "x64/levels/gta5/paths.rpf".Split('/');
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		if (!(archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			return null;
		}
		using Stream stream2 = archiveBinaryFile.GetStream();
		using MemoryStream memoryStream = new MemoryStream();
		stream2.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	internal static FileInfo? CleanCopy()
	{
		try
		{
			string cleanCopyForTests = CleanCopyForTests;
			if (cleanCopyForTests != null)
			{
				return new FileInfo(cleanCopyForTests);
			}
			return GameBackupHome.CleanUpdateCopies().FirstOrDefault();
		}
		catch
		{
			return null;
		}
	}

	private static Dictionary<string, string>? VanillaFingerprint(string stateDir)
	{
		FileInfo fileInfo = CleanCopy();
		if (fileInfo == null)
		{
			return null;
		}
		string path = Path.Combine(stateDir, $"vanilla_{Path.GetFileNameWithoutExtension(fileInfo.Name)}_{fileInfo.Length}.json");
		try
		{
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
			}
		}
		catch
		{
		}
		byte[] array = ReadPathsRpfRaw(fileInfo.FullName, "update.rpf");
		if (array == null)
		{
			return null;
		}
		Dictionary<string, string> dictionary = PackFingerprint(array);
		try
		{
			Directory.CreateDirectory(stateDir);
			foreach (string item in Directory.EnumerateFiles(stateDir, "vanilla_*.json"))
			{
				File.Delete(item);
			}
			File.WriteAllText(path, JsonSerializer.Serialize(dictionary));
		}
		catch
		{
		}
		return dictionary;
	}

	public static Probe Detect(string updateRpf, string stateDir, MinimapGpsFiles.Store? minimapGps)
	{
		Dictionary<string, byte[]> dictionary = MinimapGpsFiles.ReadYnd(updateRpf);
		if (dictionary.Count == 0)
		{
			return new Probe(Present: false, Ours: false, VanillaKnown: false, 0, 0);
		}
		Dictionary<string, string> dictionary2 = dictionary.ToDictionary((KeyValuePair<string, byte[]> kv) => Leaf(kv.Key), (KeyValuePair<string, byte[]> kv) => Sha(kv.Value), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> ours = ReadState(stateDir).Ours;
		bool ours2 = ours != null && ours.Count > 0 && Enumerable.Count(dictionary2, (KeyValuePair<string, string> kv) => ours.TryGetValue(kv.Key, out string value2) && value2 == kv.Value) * 10 >= dictionary2.Count * 9;
		Dictionary<string, string> dictionary3 = VanillaFingerprint(stateDir);
		int num = 0;
		if (dictionary3 != null)
		{
			foreach (var (path, live) in dictionary)
			{
				string key = Leaf(path);
				if ((!dictionary3.TryGetValue(key, out var value) || !(value == dictionary2[key])) && (minimapGps == null || !minimapGps.LiveIsOurs(path, live)))
				{
					num++;
				}
			}
		}
		return new Probe(Present: true, ours2, dictionary3 != null, num, dictionary.Count);
	}

	public static bool Apply(string updateRpf, byte[] pack, string stateDir)
	{
		if (pack == null || pack.Length == 0)
		{
			throw new ArgumentException("paths.rpf bytes empty", "pack");
		}
		State state = ReadState(stateDir);
		Probe probe = Detect(updateRpf, stateDir, null);
		Directory.CreateDirectory(stateDir);
		if (!probe.Ours)
		{
			byte[] array = ReadPathsRpfRaw(updateRpf, Path.GetFileName(updateRpf));
			if (array != null)
			{
				File.WriteAllBytes(Path.Combine(stateDir, "base.rpf"), array);
				state.HasBase = true;
			}
			else
			{
				TryDelete(Path.Combine(stateDir, "base.rpf"));
				state.HasBase = false;
			}
		}
		bool flag = Write(updateRpf, pack);
		if (flag)
		{
			state.Ours = PackFingerprint(pack);
			WriteState(stateDir, state);
		}
		return flag;
	}

	public static bool? Remove(string updateRpf, string stateDir)
	{
		State state = ReadState(stateDir);
		if (!Detect(updateRpf, stateDir, null).Ours)
		{
			Forget(stateDir);
			return true;
		}
		string path = Path.Combine(stateDir, "base.rpf");
		byte[] array = ((state.HasBase && File.Exists(path)) ? File.ReadAllBytes(path) : CleanPathsRpf());
		if (array == null)
		{
			return null;
		}
		bool flag = Write(updateRpf, array);
		if (flag)
		{
			Forget(stateDir);
		}
		return flag;
	}

	public static bool? RestoreVanilla(string updateRpf, string stateDir)
	{
		byte[] array = CleanPathsRpf();
		if (array == null)
		{
			return null;
		}
		bool flag = Write(updateRpf, array);
		if (flag)
		{
			Forget(stateDir);
		}
		return flag;
	}

	private static byte[]? CleanPathsRpf()
	{
		FileInfo fileInfo = CleanCopy();
		if (fileInfo != null)
		{
			return ReadPathsRpfRaw(fileInfo.FullName, "update.rpf");
		}
		return null;
	}

	private static bool Write(string updateRpf, byte[] bytes)
	{
		if (PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpf, new KeyValuePair<string, byte[]>[1]
		{
			new KeyValuePair<string, byte[]>("x64/levels/gta5/paths.rpf", bytes)
		}, out int appliedCount, out List<string> _))
		{
			return appliedCount == 1;
		}
		return false;
	}

	private static void Forget(string stateDir)
	{
		TryDelete(Path.Combine(stateDir, "base.rpf"));
		State state = ReadState(stateDir);
		state.Ours = null;
		state.HasBase = false;
		try
		{
			WriteState(stateDir, state);
		}
		catch
		{
		}
	}

	private static void TryDelete(string p)
	{
		try
		{
			if (File.Exists(p))
			{
				File.Delete(p);
			}
		}
		catch
		{
		}
	}
}
