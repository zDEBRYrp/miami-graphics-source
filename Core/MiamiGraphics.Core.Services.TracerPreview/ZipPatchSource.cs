using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace MiamiGraphics.Core.Services.TracerPreview;

public sealed class ZipPatchSource : ITracerPatchSource, IDisposable
{
	private readonly ZipArchive _zip;

	private readonly Dictionary<string, ZipArchiveEntry> _byName = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);

	private readonly List<string> _names = new List<string>();

	public IReadOnlyList<string> Names => _names;

	public ZipPatchSource(string zipPath)
	{
		_zip = ZipFile.OpenRead(zipPath);
		foreach (ZipArchiveEntry entry in _zip.Entries)
		{
			if (!entry.FullName.EndsWith("/"))
			{
				_names.Add(entry.FullName);
				_byName[entry.FullName] = entry;
			}
		}
	}

	public string? PhysicalPath(string name)
	{
		return null;
	}

	public byte[]? Read(string name)
	{
		if (!_byName.TryGetValue(name, out ZipArchiveEntry value))
		{
			return null;
		}
		using Stream stream = value.Open();
		using MemoryStream memoryStream = new MemoryStream((int)Math.Min(value.Length, 2147483647L));
		stream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public void Dispose()
	{
		_zip.Dispose();
	}
}
