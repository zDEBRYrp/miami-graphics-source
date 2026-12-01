using System;
using System.Collections.Generic;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.Services.Vegetation.Index;

public sealed class RpfTree : IDisposable
{
	private readonly Dictionary<string, RpfToc?> _nested = new Dictionary<string, RpfToc>(StringComparer.OrdinalIgnoreCase);

	private readonly List<string> _errors = new List<string>();

	public string Disk { get; }

	public SafeFileHandle Handle { get; }

	public RpfToc Root { get; }

	public IReadOnlyList<string> Errors => _errors;

	public int TocReads { get; private set; } = 1;

	public RpfTree(string disk)
	{
		Disk = disk;
		Handle = RpfReader.Open(disk);
		try
		{
			Root = RpfReader.ReadRoot(Handle, disk);
		}
		catch
		{
			Handle.Dispose();
			throw;
		}
	}

	public RpfToc? Archive(string path)
	{
		path = path.Replace('\\', '/').Trim('/');
		if (path.Length == 0)
		{
			return Root;
		}
		if (_nested.TryGetValue(path, out RpfToc value))
		{
			return value;
		}
		RpfToc rpfToc = null;
		(string Archive, string Inner) tuple = SplitLastArchive(path);
		string item = tuple.Archive;
		string item2 = tuple.Inner;
		RpfItem rpfItem = Archive(item)?.Find(item2);
		if ((object)rpfItem != null && rpfItem.IsArchive)
		{
			try
			{
				rpfToc = RpfReader.ReadNested(Handle, rpfItem);
				TocReads++;
			}
			catch (Exception ex)
			{
				_errors.Add(path + ": " + ex.Message);
			}
		}
		_nested[path] = rpfToc;
		return rpfToc;
	}

	public (RpfToc Owner, RpfItem Item)? Locate(string path)
	{
		path = path.Replace('\\', '/').Trim('/');
		(string Archive, string Inner) tuple = SplitLastArchive(path);
		string item = tuple.Archive;
		string item2 = tuple.Inner;
		RpfToc rpfToc = Archive(item);
		RpfItem rpfItem = rpfToc?.Find(item2);
		if (rpfToc == null || !(rpfItem != null))
		{
			return null;
		}
		return (rpfToc, rpfItem);
	}

	public IEnumerable<(string Path, RpfToc Owner, RpfItem Item)> Walk(Func<string, bool>? descend = null, string start = "")
	{
		RpfToc toc = Archive(start);
		if (toc == null)
		{
			yield break;
		}
		string prefix = ((start.Length == 0) ? "" : (start.Trim('/') + "/"));
		foreach (RpfItem item in toc.Items)
		{
			string text = prefix + item.Path;
			if (item.IsArchive)
			{
				if (descend != null && !descend(text))
				{
					yield return (Path: text, Owner: toc, Item: item);
					continue;
				}
				foreach (var item2 in Walk(descend, text))
				{
					yield return item2;
				}
			}
			else
			{
				yield return (Path: text, Owner: toc, Item: item);
			}
		}
	}

	public byte[] Read(RpfToc owner, RpfItem item)
	{
		return RpfReader.Read(Handle, owner, item);
	}

	public static (string Archive, string Inner) SplitLastArchive(string path)
	{
		string[] array = path.Split('/');
		int num = -1;
		for (int i = 0; i < array.Length - 1; i++)
		{
			if (array[i].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				num = i;
			}
		}
		if (num < 0)
		{
			return (Archive: "", Inner: path);
		}
		return (Archive: string.Join('/', array, 0, num + 1), Inner: string.Join('/', array, num + 1, array.Length - num - 1));
	}

	public void Dispose()
	{
		Handle.Dispose();
	}
}
