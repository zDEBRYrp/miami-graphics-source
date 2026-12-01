using System;
using System.Collections.Generic;
using System.IO;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.OptLayers;

internal sealed class OptLayerContainerWriter : IDisposable
{
	private readonly RageArchiveWrapper7 _arc;

	private readonly HashSet<string> _names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private bool _closed;

	public string Dir { get; }

	public string FilePath { get; }

	public List<KeyValuePair<string, long>> Files { get; } = new List<KeyValuePair<string, long>>();

	public long Bytes { get; private set; }

	public OptLayerContainerWriter(string fileName)
	{
		Dir = Path.Combine(Path.GetTempPath(), "mg_opt_layer_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Dir);
		FilePath = Path.Combine(Dir, fileName);
		_arc = RageArchiveWrapper7.Create(FilePath);
	}

	public bool Add(string name, byte[] rsc)
	{
		if (!_names.Add(name))
		{
			return false;
		}
		IArchiveResourceFile archiveResourceFile = _arc.Root.CreateResourceFile();
		archiveResourceFile.Name = name;
		archiveResourceFile.Import(new MemoryStream(rsc, writable: false));
		Files.Add(new KeyValuePair<string, long>(name, rsc.Length));
		Bytes += rsc.Length;
		return true;
	}

	public void Close()
	{
		if (!_closed)
		{
			_closed = true;
			_arc.archive_.Encryption = RageArchiveEncryption7.None;
			_arc.Flush();
			_arc.Dispose();
		}
	}

	public void Dispose()
	{
		if (!_closed)
		{
			_closed = true;
			try
			{
				_arc.Dispose();
			}
			catch
			{
			}
		}
	}
}
