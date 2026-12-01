using System.Collections.Generic;
using System.IO;

namespace MiamiGraphics.Core.Services.TracerPreview;

public sealed class DirectoryPatchSource : ITracerPatchSource
{
	private readonly string _root;

	private readonly List<string> _names = new List<string>();

	public IReadOnlyList<string> Names => _names;

	public DirectoryPatchSource(string root)
	{
		_root = root;
		if (!Directory.Exists(root))
		{
			return;
		}
		foreach (FileSystemInfo item in new DirectoryInfo(root).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
		{
			if (item is FileInfo fileInfo)
			{
				_names.Add(Path.GetRelativePath(root, fileInfo.FullName).Replace('\\', '/'));
			}
		}
	}

	public string? PhysicalPath(string name)
	{
		return Path.Combine(_root, name.Replace('/', Path.DirectorySeparatorChar));
	}

	public byte[]? Read(string name)
	{
		string text = PhysicalPath(name);
		if (text == null || !File.Exists(text))
		{
			return null;
		}
		return File.ReadAllBytes(text);
	}
}
