using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed class VegetationDlcReader : IDisposable
{
	private sealed record Slot(string Physical, long At, long Length, bool Resource, uint GraphicsFlags, RpfFile Owner, RpfFileEntry Entry);

	private static readonly ConcurrentDictionary<string, (string Stamp, VegetationDlcReader Reader)> Cache = new ConcurrentDictionary<string, (string, VegetationDlcReader)>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, Slot> _slots = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);

	public IReadOnlyCollection<string> Names => _slots.Keys;

	public bool Has(string name)
	{
		return _slots.ContainsKey(name);
	}

	public long SizeOf(string name)
	{
		if (!_slots.TryGetValue(name, out Slot value))
		{
			return -1L;
		}
		return value.Length;
	}

	private VegetationDlcReader()
	{
	}

	public static VegetationDlcReader For(string gtaRoot)
	{
		List<string> source = VegetationDlcLayout.Packs.Select((VegetationDlcPack p) => VegetationDlcLayout.DlcRpfPath(gtaRoot, p)).ToList();
		string text = string.Join("|", source.Select((string p) =>
		{
			FileInfo fileInfo = new FileInfo(p);
			return fileInfo.Exists ? $"{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}" : "-";
		}));
		string fullPath = Path.GetFullPath(gtaRoot);
		if (Cache.TryGetValue(fullPath, out (string, VegetationDlcReader) value) && value.Item1 == text)
		{
			return value.Item2;
		}
		VegetationDlcReader vegetationDlcReader = new VegetationDlcReader();
		foreach (string item in source.Where(File.Exists))
		{
			vegetationDlcReader.Index(item);
		}
		Cache[fullPath] = (text, vegetationDlcReader);
		return vegetationDlcReader;
	}

	public static VegetationDlcReader OpenPack(string dlcRpfPath)
	{
		VegetationDlcReader vegetationDlcReader = new VegetationDlcReader();
		vegetationDlcReader.Index(dlcRpfPath);
		return vegetationDlcReader;
	}

	public static byte[]? TryRead(string gtaRoot, string name)
	{
		return For(gtaRoot).TryRead(name);
	}

	public static void Forget(string gtaRoot)
	{
		try
		{
			Cache.TryRemove(Path.GetFullPath(gtaRoot), out (string, VegetationDlcReader) _);
		}
		catch
		{
		}
	}

	private void Index(string dlcRpf)
	{
		VanillaGameIndex.EnsureKeys();
		RpfFile rpfFile = new RpfFile(dlcRpf, "dlc.rpf");
		string error = null;
		rpfFile.ScanStructure((string _) =>
		{
		}, (string e) =>
		{
			if (error == null)
			{
				error = e;
			}
		});
		if (error != null)
		{
			throw new InvalidDataException(dlcRpf + ": пакет не читается (" + error + ").");
		}
		string fullPath = Path.GetFullPath(dlcRpf);
		foreach (RpfFile child in rpfFile.Children ?? new List<RpfFile>())
		{
			foreach (RpfFileEntry item in from x in (child.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
				where x.File == child
				select x)
			{
				if (!string.Equals(item.Name, "miami_vegetation_host.json", StringComparison.OrdinalIgnoreCase))
				{
					long at = child.StartPos + (long)item.FileOffset * 512L;
					if (item is RpfResourceFileEntry rpfResourceFileEntry)
					{
						_slots[item.Name] = new Slot(fullPath, at, rpfResourceFileEntry.FileSize, Resource: true, rpfResourceFileEntry.GraphicsFlags, child, item);
					}
					else if (item is RpfBinaryFileEntry rpfBinaryFileEntry)
					{
						_slots[item.Name] = new Slot(fullPath, at, rpfBinaryFileEntry.GetFileSize(), Resource: false, 0u, child, item);
					}
				}
			}
		}
	}

	public byte[]? TryRead(string name)
	{
		if (!_slots.TryGetValue(name, out Slot value))
		{
			return null;
		}
		if (!value.Resource)
		{
			return value.Owner.ExtractFile(value.Entry);
		}
		if (value.Length <= 0 || value.Length > int.MaxValue)
		{
			return null;
		}
		byte[] array = new byte[value.Length];
		using (FileStream fileStream = new FileStream(value.Physical, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		{
			fileStream.Position = value.At;
			if (fileStream.ReadAtLeast(array, array.Length, throwOnEndOfStream: false) != array.Length)
			{
				return null;
			}
		}
		if (value.Length >= 16777215)
		{
			array[2] = 67;
			array[5] = 0;
			array[7] = 0;
			array[14] = (byte)(value.GraphicsFlags >> 16);
		}
		return array;
	}

	public void Dispose()
	{
	}
}
