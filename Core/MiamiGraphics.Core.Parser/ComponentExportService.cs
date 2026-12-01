using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Parser;

public class ComponentExportService
{
	public void ExportResolvedComponents(string workDir, string patchDir, IArchiveDirectory moddedRoot, ResolvedComponentMap componentMap)
	{
		string text = Path.Combine(workDir, "components");
		Directory.CreateDirectory(text);
		foreach (KeyValuePair<string, ComponentInfo> component in componentMap.Components)
		{
			string key = component.Key;
			ComponentInfo value = component.Value;
			if (value == null || !value.IsFound || value.InternalPaths == null || value.InternalPaths.Count == 0)
			{
				continue;
			}
			string text2 = Path.Combine(text, key);
			Directory.CreateDirectory(text2);
			foreach (string item in value.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (!TryCopyFromPatchFiles(patchDir, text2, item))
				{
					TryExtractFromArchive(moddedRoot, text2, item);
				}
			}
			WriteInfoJson(text2, value);
		}
	}

	private bool TryCopyFromPatchFiles(string patchDir, string componentDir, string internalPath)
	{
		string text = Path.Combine(patchDir, RpfDiffEngine.DiskSafePath(internalPath).Replace("/", "\\"));
		if (!File.Exists(text))
		{
			return false;
		}
		string text2 = Path.Combine(componentDir, RpfDiffEngine.DiskSafePath(internalPath).Replace("/", "\\"));
		string directoryName = Path.GetDirectoryName(text2);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		File.Copy(text, text2, overwrite: true);
		return true;
	}

	private bool TryExtractFromArchive(IArchiveDirectory root, string componentDir, string internalPath)
	{
		try
		{
			string[] array = internalPath.Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length == 0)
			{
				return false;
			}
			if (TryExtractRecursive(root, array, 0, out byte[] bytes))
			{
				string path = Path.Combine(componentDir, RpfDiffEngine.DiskSafePath(internalPath).Replace("/", "\\"));
				string directoryName = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(directoryName))
				{
					Directory.CreateDirectory(directoryName);
				}
				File.WriteAllBytes(path, bytes);
				return true;
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[ComponentExport] Ошибка извлечения " + internalPath + ": " + ex.Message);
		}
		return false;
	}

	private bool TryExtractRecursive(IArchiveDirectory dir, string[] parts, int index, out byte[] bytes)
	{
		bytes = null;
		if (index >= parts.Length)
		{
			return false;
		}
		string current = parts[index];
		if (index == parts.Length - 1)
		{
			IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(current, StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			bytes = GetRealFileBytes(archiveFile);
			return true;
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(current, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return TryExtractRecursive(archiveDirectory, parts, index + 1, out bytes);
		}
		if (dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(current, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile && current.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			using (Stream stream = archiveBinaryFile.GetStream())
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				return TryExtractRecursive(rageArchiveWrapper.Root, parts, index + 1, out bytes);
			}
		}
		return false;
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
				byte[] array2 = GTA5Constants.PC_NG_KEYS[num];
				if (array2 != null && array2.Length != 0)
				{
					array = GTA5Crypto.Decrypt(array, array2);
				}
				else
				{
					Console.WriteLine($"[ComponentExport] WARN: Нет NG ключа для {archiveBinaryFile.Name} (idx={num})");
				}
			}
			if (archiveBinaryFile.IsCompressed)
			{
				using (DeflateStream src = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress))
				{
					using MemoryStream memoryStream2 = new MemoryStream();
					StreamLimits.CopyToLimited(src, memoryStream2, 536870912L);
					return memoryStream2.ToArray();
				}
			}
			return array;
		}
		using MemoryStream memoryStream3 = new MemoryStream();
		file.Export(memoryStream3);
		return memoryStream3.ToArray();
	}

	private void WriteInfoJson(string componentDir, ComponentInfo component)
	{
		string path = Path.Combine(componentDir, "component_info.json");
		string contents = JsonSerializer.Serialize(component, new JsonSerializerOptions
		{
			WriteIndented = true
		});
		File.WriteAllText(path, contents);
	}
}
