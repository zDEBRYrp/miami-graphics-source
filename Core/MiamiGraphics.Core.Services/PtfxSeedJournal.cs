using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public sealed class PtfxSeedJournal
{
	public sealed record Entry(string UpdateRpf, string TargetPath, string Sha256, bool ContentXmlAdded, string BaseArchive, DateTime At);

	private readonly string _path;

	public static string DefaultPath => Path.Combine(AppDataRoot.DefaultBase, "config", "optimization_ptfx_seeded.json");

	public PtfxSeedJournal(string path)
	{
		_path = path;
	}

	public Entry? Find(string updateRpf, string targetPath)
	{
		return Load().FirstOrDefault((Entry e) => Same(e, updateRpf, targetPath));
	}

	public void Put(Entry entry)
	{
		List<Entry> list = (from e in Load()
			where !Same(e, entry.UpdateRpf, entry.TargetPath)
			select e).ToList();
		list.Add(entry with
		{
			UpdateRpf = Key(entry.UpdateRpf)
		});
		Save(list);
	}

	public void Remove(string updateRpf, string targetPath)
	{
		List<Entry> list = Load();
		if (list.RemoveAll((Entry e) => Same(e, updateRpf, targetPath)) > 0)
		{
			Save(list);
		}
	}

	private static bool Same(Entry e, string updateRpf, string targetPath)
	{
		if (string.Equals(Key(e.UpdateRpf), Key(updateRpf), StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(e.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static string Key(string path)
	{
		try
		{
			return Path.GetFullPath(path);
		}
		catch
		{
			return path;
		}
	}

	private List<Entry> Load()
	{
		try
		{
			if (!File.Exists(_path))
			{
				return new List<Entry>();
			}
			return JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(_path)) ?? new List<Entry>();
		}
		catch
		{
			return new List<Entry>();
		}
	}

	private void Save(List<Entry> list)
	{
		string directoryName = Path.GetDirectoryName(_path);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string text = _path + "." + Guid.NewGuid().ToString("N") + ".part";
		try
		{
			File.WriteAllText(text, JsonSerializer.Serialize(list, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			File.Move(text, _path, overwrite: true);
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
	}
}
