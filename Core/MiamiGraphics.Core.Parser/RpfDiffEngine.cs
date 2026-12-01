using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MiamiGraphics.Core.Services;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Parser;

public class RpfDiffEngine
{
	public void CompareDirectories(IArchiveDirectory cleanDir, IArchiveDirectory moddedDir, string currentPath, string patchDir, List<PatchAction> actions)
	{
		Dictionary<string, IArchiveFile> dictionary = cleanDir?.GetFiles().Where((IArchiveFile f) => !RpfEntrySanity.NameIsGarbage(f.Name)).ToDictionary((IArchiveFile f) => f.Name.ToLower()) ?? new Dictionary<string, IArchiveFile>();
		Dictionary<string, IArchiveFile> dictionary2 = moddedDir?.GetFiles().Where((IArchiveFile f) => !RpfEntrySanity.NameIsGarbage(f.Name)).ToDictionary((IArchiveFile f) => f.Name.ToLower()) ?? new Dictionary<string, IArchiveFile>();
		foreach (KeyValuePair<string, IArchiveFile> item in dictionary2)
		{
			string key = item.Key;
			IArchiveFile value = item.Value;
			string text = currentPath + key;
			bool flag = key.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
			if (!dictionary.ContainsKey(key))
			{
				byte[] realFileBytes = GetRealFileBytes(value);
				string sha = CalculateSha256(realFileBytes);
				ExportRealBytesToDisk(realFileBytes, text, patchDir);
				actions.Add(new PatchAction
				{
					Type = ActionType.Import,
					TargetPath = text,
					SourcePath = SourcePathFor(text),
					Size = realFileBytes.Length,
					Sha256 = sha,
					IsWholeReplaceNestedRpf = flag
				});
				continue;
			}
			IArchiveFile archiveFile = dictionary[key];
			if (!IsFileModified(archiveFile, value, out byte[] moddedBytes))
			{
				continue;
			}
			if (flag)
			{
				bool flag2 = false;
				try
				{
					using Stream stream = ((IArchiveBinaryFile)archiveFile).GetStream();
					using Stream stream2 = ((IArchiveBinaryFile)value).GetStream();
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, key, leaveOpen: true);
					using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream2, key, leaveOpen: true);
					CompareDirectories(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, text + "/", patchDir, actions);
					flag2 = true;
				}
				catch (Exception)
				{
					flag2 = false;
				}
				if (!flag2)
				{
					string sha2 = CalculateSha256(moddedBytes);
					ExportRealBytesToDisk(moddedBytes, text, patchDir);
					actions.Add(new PatchAction
					{
						Type = ActionType.Replace,
						TargetPath = text,
						SourcePath = SourcePathFor(text),
						Size = moddedBytes.Length,
						Sha256 = sha2,
						IsWholeReplaceNestedRpf = true
					});
				}
			}
			else
			{
				string sha3 = CalculateSha256(moddedBytes);
				ExportRealBytesToDisk(moddedBytes, text, patchDir);
				actions.Add(new PatchAction
				{
					Type = ActionType.Replace,
					TargetPath = text,
					SourcePath = SourcePathFor(text),
					Size = moddedBytes.Length,
					Sha256 = sha3,
					IsWholeReplaceNestedRpf = false
				});
			}
		}
		foreach (KeyValuePair<string, IArchiveFile> item2 in dictionary)
		{
			if (!dictionary2.ContainsKey(item2.Key))
			{
				actions.Add(new PatchAction
				{
					Type = ActionType.Delete,
					TargetPath = currentPath + item2.Key,
					Size = 0L,
					Sha256 = ""
				});
			}
		}
		Dictionary<string, IArchiveDirectory> dictionary3 = cleanDir?.GetDirectories().Where((IArchiveDirectory d) => !RpfEntrySanity.NameIsGarbage(d.Name)).ToDictionary((IArchiveDirectory d) => d.Name.ToLower()) ?? new Dictionary<string, IArchiveDirectory>();
		foreach (KeyValuePair<string, IArchiveDirectory> item3 in moddedDir?.GetDirectories().Where((IArchiveDirectory d) => !RpfEntrySanity.NameIsGarbage(d.Name)).ToDictionary((IArchiveDirectory d) => d.Name.ToLower()) ?? new Dictionary<string, IArchiveDirectory>())
		{
			dictionary3.TryGetValue(item3.Key, out var value2);
			CompareDirectories(value2, item3.Value, currentPath + item3.Key + "/", patchDir, actions);
		}
	}

	private byte[] GetRealFileBytes(IArchiveFile file)
	{
		if (file is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				byte[] array2 = ((GTA5Constants.PC_NG_KEYS != null && GTA5Constants.PC_NG_KEYS.Length > num) ? GTA5Constants.PC_NG_KEYS[num] : null);
				if (array2 != null && array2.Length != 0)
				{
					array = GTA5Crypto.Decrypt(array, array2);
				}
				else
				{
					Console.WriteLine($"[RpfDiffEngine] WARN: no NG key for {archiveBinaryFile.Name} (idx={num})");
				}
			}
			if (archiveBinaryFile.IsCompressed)
			{
				byte[] array3 = TryInflate(array);
				if ((array3 == null || array3.Length != archiveBinaryFile.UncompressedSize) && !archiveBinaryFile.IsEncrypted)
				{
					byte[] array4 = TryInflateNg(array, archiveBinaryFile);
					if (array4 != null && array4.Length == archiveBinaryFile.UncompressedSize)
					{
						return array4;
					}
				}
				return array3 ?? throw new InvalidDataException("не распаковывается: " + archiveBinaryFile.Name);
			}
			return array;
		}
		using MemoryStream memoryStream2 = new MemoryStream();
		file.Export(memoryStream2);
		byte[] array5 = memoryStream2.ToArray();
		NormalizeRsc7Magic(array5);
		return array5;
	}

	private static byte[] TryInflate(byte[] data)
	{
		try
		{
			using DeflateStream deflateStream = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
			using MemoryStream memoryStream = new MemoryStream();
			deflateStream.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	private static byte[] TryInflateNg(byte[] data, IArchiveBinaryFile file)
	{
		uint num = (uint)((int)GTA5Hash.CalculateHash(file.Name) + (int)file.UncompressedSize + 61) % 101u;
		byte[] array = ((GTA5Constants.PC_NG_KEYS != null && GTA5Constants.PC_NG_KEYS.Length > num) ? GTA5Constants.PC_NG_KEYS[num] : null);
		if (array == null || array.Length == 0)
		{
			return null;
		}
		return TryInflate(GTA5Crypto.Decrypt((byte[])data.Clone(), array));
	}

	private static void NormalizeRsc7Magic(byte[] data)
	{
		if (data != null && data.Length >= 4 && data[0] == 82 && data[1] == 83 && data[2] == 67 && data[3] == 7)
		{
			data[3] = 55;
		}
	}

	private bool IsFileModified(IArchiveFile clean, IArchiveFile modded, out byte[] moddedBytes)
	{
		moddedBytes = GetRealFileBytes(modded);
		byte[] realFileBytes = GetRealFileBytes(clean);
		if (realFileBytes.Length != moddedBytes.Length)
		{
			return true;
		}
		string text = CalculateSha256(realFileBytes);
		string text2 = CalculateSha256(moddedBytes);
		return text != text2;
	}

	private void ExportRealBytesToDisk(byte[] data, string targetPath, string patchDir)
	{
		string path = Path.Combine(patchDir, DiskSafePath(targetPath).Replace("/", "\\"));
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllBytes(path, data);
	}

	private static string SourcePathFor(string targetPath)
	{
		return "patch_files/" + DiskSafePath(targetPath);
	}

	internal static string DiskSafePath(string targetPath)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		string[] array = targetPath.Split('/');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i];
			if (text.Length == 0)
			{
				continue;
			}
			StringBuilder stringBuilder = new StringBuilder(text.Length);
			for (int j = 0; j < text.Length; j++)
			{
				char c = text[j];
				bool flag = j == text.Length - 1 && (c == '.' || c == ' ');
				if ((Array.IndexOf(invalidFileNameChars, c) >= 0) | flag)
				{
					StringBuilder stringBuilder2 = stringBuilder.Append('%');
					int num = c;
					stringBuilder2.Append(num.ToString("X2"));
				}
				else
				{
					stringBuilder.Append(c);
				}
			}
			array[i] = stringBuilder.ToString();
		}
		return string.Join("/", array);
	}

	private string CalculateSha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
	}
}
