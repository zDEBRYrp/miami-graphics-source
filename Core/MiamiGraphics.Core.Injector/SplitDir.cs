using System;
using System.Collections.Generic;
using System.Linq;
using RageLib.Archives;

namespace MiamiGraphics.Core.Injector;

public sealed class SplitDir : IArchiveDirectory
{
	private readonly UpdatePair _pair;

	private readonly SplitDir? _parent;

	private IArchiveDirectory? _a;

	private IArchiveDirectory? _b;

	private string _path;

	public bool Writable => _pair.WritesUpdate2;

	public string RelPath => _path;

	public bool HasUpdate2 => _pair.HasUpdate2;

	private bool Routed => Update2Places.IsRoutedDir(_path);

	private bool Pending
	{
		get
		{
			if (_a == null)
			{
				return _b == null;
			}
			return false;
		}
	}

	public string Name
	{
		get
		{
			return _a?.Name ?? _b?.Name ?? "";
		}
		set
		{
			if (Pending)
			{
				Materialize(value);
				return;
			}
			if (_a != null)
			{
				_a.Name = value;
			}
			if (_b != null)
			{
				_b.Name = value;
			}
			_path = Join(_parent?._path, value);
		}
	}

	internal SplitDir(UpdatePair pair, SplitDir? parent, string path, IArchiveDirectory? a, IArchiveDirectory? b)
	{
		_pair = pair;
		_parent = parent;
		_path = path;
		_a = a;
		_b = b;
	}

	public bool HasOnUpdate2(string name)
	{
		return _b?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	private void Materialize(string name)
	{
		_path = Join(_parent._path, name);
		if (Writable && Update2Places.OnUpdate2Path(_path))
		{
			IArchiveDirectory archiveDirectory = _parent.EnsureB();
			_b = archiveDirectory.CreateDirectory();
			_b.Name = name;
		}
		else
		{
			IArchiveDirectory archiveDirectory2 = _parent.EnsureA();
			_a = archiveDirectory2.CreateDirectory();
			_a.Name = name;
		}
	}

	private IArchiveDirectory EnsureB()
	{
		if (_b != null)
		{
			return _b;
		}
		if (_parent == null)
		{
			throw new InvalidOperationException("split root has no update2.rpf side");
		}
		IArchiveDirectory archiveDirectory = _parent.EnsureB();
		_b = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(Name, StringComparison.OrdinalIgnoreCase));
		if (_b == null)
		{
			_b = archiveDirectory.CreateDirectory();
			_b.Name = Name;
		}
		return _b;
	}

	private IArchiveDirectory EnsureA()
	{
		if (_a != null)
		{
			return _a;
		}
		if (_parent == null)
		{
			throw new InvalidOperationException("split root has no update.rpf side");
		}
		IArchiveDirectory archiveDirectory = _parent.EnsureA();
		_a = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(Name, StringComparison.OrdinalIgnoreCase));
		if (_a == null)
		{
			_a = archiveDirectory.CreateDirectory();
			_a.Name = Name;
		}
		return _a;
	}

	private static string Join(string? parent, string name)
	{
		if (!string.IsNullOrEmpty(parent))
		{
			return (parent + "/" + name).ToLowerInvariant();
		}
		return name.ToLowerInvariant();
	}

	public IArchiveDirectory[] GetDirectories()
	{
		if (Pending)
		{
			return Array.Empty<IArchiveDirectory>();
		}
		IArchiveDirectory[] obj = ((Writable && Routed) ? Array.Empty<IArchiveDirectory>() : (_a?.GetDirectories() ?? Array.Empty<IArchiveDirectory>()));
		IArchiveDirectory[] array = (_b?.GetDirectories() ?? Array.Empty<IArchiveDirectory>()).Where((IArchiveDirectory d) => Update2Places.OnUpdate2Path(Join(_path, d.Name))).ToArray();
		List<IArchiveDirectory> list = new List<IArchiveDirectory>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		IArchiveDirectory[] array2 = obj;
		foreach (IArchiveDirectory a in array2)
		{
			hashSet.Add(a.Name);
			IArchiveDirectory b = array.FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase));
			list.Add(new SplitDir(_pair, this, Join(_path, a.Name), a, b));
		}
		array2 = array;
		foreach (IArchiveDirectory archiveDirectory in array2)
		{
			if (hashSet.Add(archiveDirectory.Name))
			{
				list.Add(new SplitDir(_pair, this, Join(_path, archiveDirectory.Name), null, archiveDirectory));
			}
		}
		return list.ToArray();
	}

	public IArchiveDirectory GetDirectory(string name)
	{
		return GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	public IArchiveDirectory CreateDirectory()
	{
		return new SplitDir(_pair, this, _path, null, null);
	}

	public void DeleteDirectory(IArchiveDirectory directory)
	{
		if (!(directory is SplitDir splitDir))
		{
			throw new ArgumentException("directory is not from this split root", "directory");
		}
		if (splitDir._a != null)
		{
			_a?.DeleteDirectory(splitDir._a);
		}
		if (splitDir._b != null)
		{
			_b?.DeleteDirectory(splitDir._b);
		}
	}

	public IArchiveFile[] GetFiles()
	{
		if (Pending)
		{
			return Array.Empty<IArchiveFile>();
		}
		if (!Routed)
		{
			return _a?.GetFiles() ?? Array.Empty<IArchiveFile>();
		}
		IArchiveFile[] array = _b?.GetFiles() ?? Array.Empty<IArchiveFile>();
		if (Writable)
		{
			return array;
		}
		HashSet<string> names = new HashSet<string>(array.Select((IArchiveFile f) => f.Name), StringComparer.OrdinalIgnoreCase);
		return array.Concat((_a?.GetFiles() ?? Array.Empty<IArchiveFile>()).Where((IArchiveFile f) => !names.Contains(f.Name))).ToArray();
	}

	public IArchiveFile GetFile(string name)
	{
		return GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	public IArchiveBinaryFile CreateBinaryFile()
	{
		if (!Writable || !Routed)
		{
			return EnsureA().CreateBinaryFile();
		}
		return EnsureB().CreateBinaryFile();
	}

	public IArchiveResourceFile CreateResourceFile()
	{
		if (!Writable || !Routed)
		{
			return EnsureA().CreateResourceFile();
		}
		return EnsureB().CreateResourceFile();
	}

	public void DeleteFile(IArchiveFile file)
	{
		if (file != null)
		{
			if (Routed)
			{
				_b?.DeleteFile(file);
			}
			_a?.DeleteFile(file);
		}
	}
}
