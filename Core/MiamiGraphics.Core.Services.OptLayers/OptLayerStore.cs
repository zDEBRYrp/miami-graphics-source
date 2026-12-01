using System;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerStore
{
	private readonly string _dir;

	private static readonly object Gate = new object();

	private string StatePath => Path.Combine(_dir, "state.json");

	public OptLayerStore(string dir)
	{
		_dir = dir;
	}

	private string BackupPath(string id)
	{
		return Path.Combine(_dir, "backup", id + ".bin");
	}

	public OptLayerState Load()
	{
		lock (Gate)
		{
			try
			{
				return AtomicFile.ReadJson<OptLayerState>(StatePath) ?? new OptLayerState();
			}
			catch
			{
				return new OptLayerState();
			}
		}
	}

	public void Update(Action<OptLayerState> edit)
	{
		lock (Gate)
		{
			OptLayerState optLayerState = Load();
			edit(optLayerState);
			Directory.CreateDirectory(_dir);
			AtomicFile.WriteJson(StatePath, optLayerState);
		}
	}

	public OptLayerRecord Get(OptLayerState s, string id)
	{
		OptLayerRecord optLayerRecord = s.Layers.FirstOrDefault((OptLayerRecord l) => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));
		if (optLayerRecord == null)
		{
			optLayerRecord = new OptLayerRecord
			{
				Id = id
			};
			s.Layers.Add(optLayerRecord);
		}
		return optLayerRecord;
	}

	public void SaveBackup(string id, byte[] bytes)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(BackupPath(id)));
		AtomicFile.WriteAllBytes(BackupPath(id), bytes);
	}

	public byte[]? ReadBackup(string id)
	{
		try
		{
			return File.Exists(BackupPath(id)) ? File.ReadAllBytes(BackupPath(id)) : null;
		}
		catch
		{
			return null;
		}
	}

	public void DropBackup(string id)
	{
		try
		{
			File.Delete(BackupPath(id));
		}
		catch
		{
		}
	}
}
