using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.SvoyRedux;

public sealed class SvoyLayerView : IDisposable
{
	public sealed record Op(string Path, string Name, byte[]? Bytes, bool Delete, bool Compressed);

	private sealed class Node
	{
		public required string Name;

		public byte[]? Bytes;

		public string? File;

		public bool Deleted;

		public bool Compressed;
	}

	private sealed record Saved(Dictionary<string, Node> Over, Dictionary<string, string> NewDirs, HashSet<string> GoneDirs, HashSet<string> NestedChanged);

	private sealed class ViewDir : IArchiveDirectory
	{
		private readonly SvoyLayerView _v;

		private readonly IArchiveDirectory? _base;

		private readonly string _parent;

		private string? _path;

		private string _name;

		internal string Path => _path ?? throw new InvalidOperationException("svoy.layer_dir_unnamed");

		public string Name
		{
			get
			{
				return _name;
			}
			set
			{
				if (_path == null)
				{
					_name = value;
					_path = Join(_parent, value);
					_v.AddDir(_path, value);
				}
				else if (!string.Equals(_name, value, StringComparison.OrdinalIgnoreCase))
				{
					throw new NotSupportedException("svoy.layer_rename");
				}
			}
		}

		internal IArchiveDirectory? Base => _base;

		internal string Parent => _parent;

		public ViewDir(SvoyLayerView v, string path, string name, IArchiveDirectory? baseDir)
		{
			_v = v;
			_path = path;
			_name = name;
			_parent = ParentOf(path);
			_base = baseDir;
		}

		public ViewDir(SvoyLayerView v, string parent)
		{
			_v = v;
			_parent = parent;
			_name = "";
		}

		private IArchiveDirectory? BaseChild(string name)
		{
			return _base?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		}

		public IArchiveDirectory[] GetDirectories()
		{
			List<IArchiveDirectory> list = new List<IArchiveDirectory>();
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			if (_base != null)
			{
				IArchiveDirectory[] directories = _base.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory in directories)
				{
					string text = Join(Path, archiveDirectory.Name);
					if (hashSet.Add(text) && !_v.DirGone(text))
					{
						list.Add(new ViewDir(_v, text, archiveDirectory.Name, archiveDirectory));
					}
				}
			}
			foreach (var (text4, name) in _v._newDirs)
			{
				if (ParentOf(text4) == Path && hashSet.Add(text4) && !_v.DirGone(text4))
				{
					list.Add(new ViewDir(_v, text4, name, null));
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
			return new ViewDir(_v, Path);
		}

		public void DeleteDirectory(IArchiveDirectory directory)
		{
			if (!(directory is ViewDir viewDir))
			{
				throw new NotSupportedException("svoy.layer_foreign_dir");
			}
			_v.DeleteDir(viewDir.Path, viewDir.Name);
		}

		public IArchiveFile[] GetFiles()
		{
			List<IArchiveFile> list = new List<IArchiveFile>();
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			if (_base != null)
			{
				IArchiveFile[] files = _base.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					string text = Join(Path, archiveFile.Name);
					if (!hashSet.Add(text))
					{
						continue;
					}
					if (_v._over.TryGetValue(text, out Node value))
					{
						if (!value.Deleted)
						{
							list.Add(new ViewFile(_v, text, Path));
						}
						continue;
					}
					IArchiveFile item;
					if (!(archiveFile is IArchiveBinaryFile baseFile))
					{
						IArchiveFile archiveFile2 = new BaseResFile(archiveFile);
						item = archiveFile2;
					}
					else
					{
						IArchiveFile archiveFile2 = new BaseBinFile(_v, text, Path, baseFile);
						item = archiveFile2;
					}
					list.Add(item);
				}
			}
			foreach (var (text3, node2) in _v._over)
			{
				if (!node2.Deleted && ParentOf(text3) == Path && hashSet.Add(text3))
				{
					list.Add(new ViewFile(_v, text3, Path));
				}
			}
			return list.ToArray();
		}

		public IArchiveFile GetFile(string name)
		{
			return GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		}

		public IArchiveBinaryFile CreateBinaryFile()
		{
			return new ViewFile(_v, null, Path);
		}

		public IArchiveResourceFile CreateResourceFile()
		{
			throw new NotSupportedException("svoy.layer_resource");
		}

		public void DeleteFile(IArchiveFile file)
		{
			if (!(file is ViewFile viewFile))
			{
				if (file is BaseBinFile baseBinFile)
				{
					_v.DeleteFile(baseBinFile.Path, baseBinFile.Name);
					return;
				}
			}
			else
			{
				string path = viewFile.Path;
				if (path != null)
				{
					_v.DeleteFile(path, viewFile.Name);
					return;
				}
			}
			throw new NotSupportedException("svoy.layer_foreign_file");
		}
	}

	private sealed class ViewFile : IArchiveBinaryFile, IArchiveFile
	{
		private readonly SvoyLayerView _v;

		private readonly string _parent;

		private string? _name;

		internal string? Path { get; private set; }

		public string Name
		{
			get
			{
				return _name ?? "";
			}
			set
			{
				if (Path == null)
				{
					_name = value;
					Path = Join(_parent, value);
				}
				else if (!string.Equals(_name, value, StringComparison.OrdinalIgnoreCase))
				{
					throw new NotSupportedException("svoy.layer_rename");
				}
			}
		}

		private byte[] Bytes
		{
			get
			{
				if (Path == null || !_v._over.TryGetValue(Path, out Node value) || value.Deleted)
				{
					return Array.Empty<byte>();
				}
				return _v.NodeBytes(value);
			}
		}

		public long Size => Bytes.LongLength;

		public bool IsEncrypted
		{
			get
			{
				return false;
			}
			set
			{
				if (value)
				{
					throw new NotSupportedException("svoy.layer_encrypted");
				}
			}
		}

		public bool IsCompressed
		{
			get
			{
				return false;
			}
			set
			{
				if (Path != null)
				{
					_v.SetCompressed(Path, value);
				}
			}
		}

		public long UncompressedSize
		{
			get
			{
				return Bytes.LongLength;
			}
			set
			{
			}
		}

		public long CompressedSize => Bytes.LongLength;

		public ViewFile(SvoyLayerView v, string? path, string parent)
		{
			_v = v;
			Path = path;
			_parent = parent;
			if (path != null && v._over.TryGetValue(path, out Node value))
			{
				_name = value.Name;
			}
		}

		public void Import(string fileName)
		{
			Import(new MemoryStream(File.ReadAllBytes(fileName)));
		}

		public void Import(Stream stream)
		{
			if (Path == null)
			{
				throw new InvalidOperationException("svoy.layer_file_unnamed");
			}
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			bool compressed = _v._over.TryGetValue(Path, out Node value) && value.Compressed;
			_v.Put(Path, Name, memoryStream.ToArray(), compressed);
		}

		public void Export(string fileName)
		{
			File.WriteAllBytes(fileName, Bytes);
		}

		public void Export(Stream stream)
		{
			byte[] bytes = Bytes;
			stream.Write(bytes, 0, bytes.Length);
		}

		public Stream GetStream()
		{
			return new MemoryStream(Bytes, writable: false);
		}
	}

	private sealed class BaseBinFile : IArchiveBinaryFile, IArchiveFile
	{
		private readonly SvoyLayerView _v;

		private readonly IArchiveBinaryFile _base;

		private readonly string _parent;

		private ViewFile? _over;

		internal string Path { get; }

		public string Name
		{
			get
			{
				return _base.Name;
			}
			set
			{
				if (!string.Equals(_base.Name, value, StringComparison.OrdinalIgnoreCase))
				{
					throw new NotSupportedException("svoy.layer_rename");
				}
			}
		}

		public long Size => _over?.Size ?? _base.Size;

		public bool IsEncrypted
		{
			get
			{
				return _over?.IsEncrypted ?? _base.IsEncrypted;
			}
			set
			{
				if (_over != null)
				{
					_over.IsEncrypted = value;
				}
				else if (value != _base.IsEncrypted)
				{
					throw new NotSupportedException("svoy.layer_flags_without_import");
				}
			}
		}

		public bool IsCompressed
		{
			get
			{
				return _over?.IsCompressed ?? _base.IsCompressed;
			}
			set
			{
				if (_over != null)
				{
					_over.IsCompressed = value;
				}
				else if (value != _base.IsCompressed)
				{
					throw new NotSupportedException("svoy.layer_flags_without_import");
				}
			}
		}

		public long UncompressedSize
		{
			get
			{
				return _over?.UncompressedSize ?? _base.UncompressedSize;
			}
			set
			{
			}
		}

		public long CompressedSize => _over?.CompressedSize ?? _base.CompressedSize;

		public BaseBinFile(SvoyLayerView v, string path, string parent, IArchiveBinaryFile baseFile)
		{
			_v = v;
			Path = path;
			_parent = parent;
			_base = baseFile;
		}

		public void Import(string fileName)
		{
			Import(new MemoryStream(File.ReadAllBytes(fileName)));
		}

		public void Import(Stream stream)
		{
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			_v.Put(Path, _base.Name, memoryStream.ToArray(), _base.IsCompressed);
			_over = new ViewFile(_v, Path, _parent);
		}

		public void Export(string fileName)
		{
			if (_over != null)
			{
				_over.Export(fileName);
				return;
			}
			_v.EnsureReadable(Path);
			_base.Export(fileName);
		}

		public void Export(Stream stream)
		{
			if (_over != null)
			{
				_over.Export(stream);
				return;
			}
			_v.EnsureReadable(Path);
			_base.Export(stream);
		}

		public Stream GetStream()
		{
			if (_over != null)
			{
				return _over.GetStream();
			}
			_v.EnsureReadable(Path);
			return _base.GetStream();
		}
	}

	private sealed class BaseResFile(IArchiveFile f) : IArchiveResourceFile, IArchiveFile
	{
		public string Name
		{
			get
			{
				return f.Name;
			}
			set
			{
				if (!string.Equals(f.Name, value, StringComparison.OrdinalIgnoreCase))
				{
					throw new NotSupportedException("svoy.layer_rename");
				}
			}
		}

		public long Size => f.Size;

		public void Import(string fileName)
		{
			throw new NotSupportedException("svoy.layer_resource");
		}

		public void Import(Stream stream)
		{
			throw new NotSupportedException("svoy.layer_resource");
		}

		public void Export(string fileName)
		{
			f.Export(fileName);
		}

		public void Export(Stream stream)
		{
			f.Export(stream);
		}
	}

	private readonly RageArchiveWrapper7? _base;

	private readonly Dictionary<string, Node> _over = new Dictionary<string, Node>(StringComparer.Ordinal);

	private readonly Dictionary<string, string> _newDirs = new Dictionary<string, string>(StringComparer.Ordinal);

	private readonly HashSet<string> _goneDirs = new HashSet<string>(StringComparer.Ordinal);

	private Dictionary<string, Op>? _layer;

	private List<string>? _layerOrder;

	private IArchiveDirectory? _testRoot;

	private readonly HashSet<string> _nestedChanged = new HashSet<string>(StringComparer.Ordinal);

	private IArchiveDirectory? BaseRoot => _base?.Root ?? _testRoot;

	public IArchiveDirectory Root => new ViewDir(this, "", "", BaseRoot);

	public int PatchEntries { get; private set; }

	public static string Norm(string path)
	{
		string text = (path ?? "").Replace('\\', '/').Trim();
		if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			int length = "update:/".Length;
			text = text2.Substring(length, text2.Length - length);
		}
		return string.Join('/', text.Split('/', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
	}

	private SvoyLayerView(RageArchiveWrapper7? baseArc)
	{
		_base = baseArc;
	}

	public static SvoyLayerView Open(string cleanBase, string? patchDir)
	{
		SvoyLayerView svoyLayerView = new SvoyLayerView(RageArchiveWrapper7.OpenRead(cleanBase));
		try
		{
			if (patchDir != null)
			{
				svoyLayerView.LoadPatch(patchDir);
			}
			return svoyLayerView;
		}
		catch
		{
			svoyLayerView.Dispose();
			throw;
		}
	}

	internal static SvoyLayerView OverRoot(IArchiveDirectory root)
	{
		return new SvoyLayerView(null)
		{
			_testRoot = root
		};
	}

	public void Dispose()
	{
		_base?.Dispose();
	}

	private void LoadPatch(string patchDir)
	{
		string path = Path.Combine(patchDir, "manifest.json");
		if (!File.Exists(path))
		{
			return;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
		if (!jsonDocument.RootElement.TryGetProperty("Actions", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			string text = (item.TryGetProperty("Type", out var value2) ? value2.ToString() : "");
			string text2 = ((item.TryGetProperty("TargetPath", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
			if (string.IsNullOrWhiteSpace(text2) || (text2.IndexOf(':') > 0 && !text2.StartsWith("update:", StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}
			string text3 = Norm(text2);
			if (text3.Length == 0)
			{
				continue;
			}
			string text4 = text2.Replace('\\', '/').TrimEnd('/');
			string error = text4;
			int num = text4.LastIndexOf('/') + 1;
			text4 = error.Substring(num, error.Length - num);
			if (text.Equals("Delete", StringComparison.OrdinalIgnoreCase))
			{
				_over[text3] = new Node
				{
					Name = text4,
					Deleted = true
				};
			}
			else
			{
				string text5 = ((item.TryGetProperty("SourcePath", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
				if (text5 == null || !SafePath.TryResolveInside(patchDir, text5, out string fullPath, out error) || !File.Exists(fullPath))
				{
					continue;
				}
				_over[text3] = new Node
				{
					Name = text4,
					File = fullPath
				};
			}
			string[] array = text3.Split('/');
			for (int i = 0; i < array.Length - 1; i++)
			{
				if (array[i].EndsWith(".rpf", StringComparison.Ordinal))
				{
					_nestedChanged.Add(string.Join('/', array.Take(i + 1)));
				}
			}
			PatchEntries++;
		}
	}

	private void EnsureReadable(string path)
	{
		if (_nestedChanged.Contains(path))
		{
			throw new NotSupportedException("svoy.layer_nested_changed");
		}
	}

	public void BeginLayer()
	{
		_layer = new Dictionary<string, Op>(StringComparer.Ordinal);
		_layerOrder = new List<string>();
	}

	public IReadOnlyList<Op> EndLayer()
	{
		List<Op> result = _layerOrder?.Select((string p) => _layer[p]).ToList() ?? new List<Op>();
		_layer = null;
		_layerOrder = null;
		return result;
	}

	public object Checkpoint()
	{
		return new Saved(_over.ToDictionary((KeyValuePair<string, Node> kv) => kv.Key, (KeyValuePair<string, Node> kv) => new Node
		{
			Name = kv.Value.Name,
			Bytes = kv.Value.Bytes,
			File = kv.Value.File,
			Deleted = kv.Value.Deleted,
			Compressed = kv.Value.Compressed
		}, StringComparer.Ordinal), new Dictionary<string, string>(_newDirs, StringComparer.Ordinal), new HashSet<string>(_goneDirs, StringComparer.Ordinal), new HashSet<string>(_nestedChanged, StringComparer.Ordinal));
	}

	public void AbortLayer(object checkpoint)
	{
		Saved saved = (Saved)checkpoint;
		_over.Clear();
		string key;
		foreach (KeyValuePair<string, Node> item in saved.Over)
		{
			item.Deconstruct(out key, out var value);
			string key2 = key;
			Node value2 = value;
			_over[key2] = value2;
		}
		_newDirs.Clear();
		foreach (KeyValuePair<string, string> newDir in saved.NewDirs)
		{
			newDir.Deconstruct(out key, out var value3);
			string key3 = key;
			string value4 = value3;
			_newDirs[key3] = value4;
		}
		_goneDirs.Clear();
		_goneDirs.UnionWith(saved.GoneDirs);
		_nestedChanged.Clear();
		_nestedChanged.UnionWith(saved.NestedChanged);
		_layer = null;
		_layerOrder = null;
	}

	private void Record(string path, Op op)
	{
		if (_layer == null)
		{
			throw new InvalidOperationException("svoy.layer_not_started");
		}
		if (!_layer.ContainsKey(path))
		{
			_layerOrder.Add(path);
		}
		_layer[path] = op;
	}

	private void Put(string path, string name, byte[] bytes, bool compressed)
	{
		_over[path] = new Node
		{
			Name = name,
			Bytes = bytes,
			Compressed = compressed
		};
		Record(path, new Op(path, name, bytes, Delete: false, compressed));
	}

	private void SetCompressed(string path, bool compressed)
	{
		if (_over.TryGetValue(path, out Node value) && !value.Deleted && value.Bytes != null)
		{
			value.Compressed = compressed;
			if (_layer != null && _layer.TryGetValue(path, out Op value2) && !value2.Delete)
			{
				_layer[path] = value2 with
				{
					Compressed = compressed
				};
			}
		}
	}

	private void DeleteFile(string path, string name)
	{
		_over[path] = new Node
		{
			Name = name,
			Deleted = true
		};
		Record(path, new Op(path, name, null, Delete: true, Compressed: false));
	}

	private void AddDir(string path, string name)
	{
		_goneDirs.Remove(path);
		if (!BaseHasDir(path))
		{
			_newDirs[path] = name;
		}
	}

	private void DeleteDir(string path, string name)
	{
		_newDirs.Remove(path);
		_goneDirs.Add(path);
		foreach (string item in _over.Keys.Where((string k) => k.StartsWith(path + "/", StringComparison.Ordinal)).ToList())
		{
			_over.Remove(item);
		}
		Record(path, new Op(path, name, null, Delete: true, Compressed: false));
	}

	private bool DirGone(string path)
	{
		foreach (string goneDir in _goneDirs)
		{
			if (path == goneDir || path.StartsWith(goneDir + "/", StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	private bool BaseHasDir(string path)
	{
		IArchiveDirectory archiveDirectory = BaseRoot;
		if (archiveDirectory == null)
		{
			return false;
		}
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in array)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return false;
			}
		}
		return true;
	}

	private byte[] NodeBytes(Node n)
	{
		if (n.Bytes == null && n.File != null)
		{
			n.Bytes = File.ReadAllBytes(n.File);
		}
		return n.Bytes ?? Array.Empty<byte>();
	}

	public void PutFile(string path, byte[] bytes, bool compressed = false)
	{
		string text = Norm(path);
		string[] array = text.Split('/');
		if (text.Length == 0)
		{
			throw new ArgumentException("path", "path");
		}
		for (int i = 0; i < array.Length - 1; i++)
		{
			if (array[i].EndsWith(".rpf", StringComparison.Ordinal))
			{
				throw new NotSupportedException("svoy.layer_nested_path");
			}
		}
		string[] array2 = (path ?? "").Replace('\\', '/').Trim('/').Split('/');
		for (int j = 0; j < array.Length - 1; j++)
		{
			string text2 = string.Join('/', array.Take(j + 1));
			if (DirGone(text2) || (!BaseHasDir(text2) && !_newDirs.ContainsKey(text2)))
			{
				AddDir(text2, (j < array2.Length) ? array2[j] : array[j]);
			}
		}
		Put(text, (array2.Length == array.Length) ? array2[^1] : array[^1], bytes, compressed);
	}

	public byte[]? Read(string path)
	{
		string text = Norm(path);
		string[] parts = text.Split('/');
		for (int i = 0; i < parts.Length - 1; i++)
		{
			if (parts[i].EndsWith(".rpf", StringComparison.Ordinal))
			{
				throw new NotSupportedException("svoy.layer_nested_path");
			}
		}
		EnsureReadable(text);
		if (_over.TryGetValue(text, out Node value))
		{
			if (!value.Deleted)
			{
				return NodeBytes(value);
			}
			return null;
		}
		int num = text.LastIndexOf('/');
		if (DirGone((num < 0) ? "" : text.Substring(0, num)))
		{
			return null;
		}
		IArchiveDirectory archiveDirectory = BaseRoot;
		if (archiveDirectory == null)
		{
			return null;
		}
		int j;
		for (j = 0; j < parts.Length - 1; j++)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[j], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			return ZalazyService.ReadEntryDecoded(archiveFile, text);
		}
		return null;
	}

	public byte[]? ReadDeep(string path)
	{
		string text = Norm(path);
		if (_over.TryGetValue(text, out Node value))
		{
			if (!value.Deleted)
			{
				return NodeBytes(value);
			}
			return null;
		}
		string[] parts = text.Split('/');
		List<int> list = (from i in Enumerable.Range(0, parts.Length - 1)
			where parts[i].EndsWith(".rpf", StringComparison.Ordinal)
			select i).ToList();
		if (list.Count == 0)
		{
			return Read(text);
		}
		for (int num = list.Count - 1; num >= 0; num--)
		{
			string key = string.Join('/', parts.Take(list[num] + 1));
			if (_over.TryGetValue(key, out Node value2))
			{
				if (value2.Deleted)
				{
					return null;
				}
				using Stream rpf = NodeStream(value2);
				return ReadInArchive(rpf, value2.Name, parts[(list[num] + 1)..]);
			}
		}
		string path2 = string.Join('/', parts.Take(list[0] + 1));
		if (DirGone(ParentOf(path2)) || !(BaseFile(path2) is IArchiveBinaryFile archiveBinaryFile))
		{
			return null;
		}
		using Stream rpf2 = archiveBinaryFile.GetStream();
		return ReadInArchive(rpf2, archiveBinaryFile.Name, parts[(list[0] + 1)..]);
	}

	private static Stream NodeStream(Node n)
	{
		if (n.Bytes != null || n.File == null)
		{
			return new MemoryStream(n.Bytes ?? Array.Empty<byte>(), writable: false);
		}
		return new FileStream(n.File, FileMode.Open, FileAccess.Read, FileShare.Read);
	}

	private static byte[]? ReadInArchive(Stream rpf, string name, string[] rest)
	{
		using IArchive archive = RageArchiveWrapper7.Open(rpf, name, leaveOpen: true);
		IArchiveDirectory archiveDirectory = archive.Root;
		int i;
		for (i = 0; i < rest.Length - 1; i++)
		{
			if (rest[i].EndsWith(".rpf", StringComparison.Ordinal))
			{
				if (!(archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(rest[i], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
				{
					return null;
				}
				using Stream rpf2 = archiveBinaryFile.GetStream();
				return ReadInArchive(rpf2, archiveBinaryFile.Name, rest[(i + 1)..]);
			}
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(rest[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				return null;
			}
			archiveDirectory = archiveDirectory2;
		}
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(rest[^1], StringComparison.OrdinalIgnoreCase));
		return (archiveFile == null) ? null : ZalazyService.ReadEntryDecoded(archiveFile);
	}

	private IArchiveFile? BaseFile(string path)
	{
		string[] parts = path.Split('/');
		IArchiveDirectory archiveDirectory = BaseRoot;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		}
		return archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	public void PutDeep(string path, byte[] bytes, bool compressed)
	{
		string text = Norm(path);
		string[] parts = text.Split('/');
		List<int> list = (from i in Enumerable.Range(0, parts.Length - 1)
			where parts[i].EndsWith(".rpf", StringComparison.Ordinal)
			select i).ToList();
		if (list.Count == 0)
		{
			PutFile(path, bytes, compressed);
			return;
		}
		foreach (int item in list)
		{
			_nestedChanged.Add(string.Join('/', parts.Take(item + 1)));
		}
		string text2 = (path ?? "").Replace('\\', '/').TrimEnd('/');
		string text3 = text2;
		int num = text2.LastIndexOf('/') + 1;
		Put(text, text3.Substring(num, text3.Length - num), bytes, compressed);
	}

	public bool Exists(string path)
	{
		return ReadDeep(path) != null;
	}

	public void DeleteDeep(string path)
	{
		string text = Norm(path);
		string[] array = text.Split('/');
		for (int i = 0; i < array.Length - 1; i++)
		{
			if (array[i].EndsWith(".rpf", StringComparison.Ordinal))
			{
				_nestedChanged.Add(string.Join('/', array.Take(i + 1)));
			}
		}
		string text2 = (path ?? "").Replace('\\', '/').TrimEnd('/');
		string text3 = text2;
		int num = text2.LastIndexOf('/') + 1;
		DeleteFile(text, text3.Substring(num, text3.Length - num));
	}

	public bool ArchivesOnPathExist(string path)
	{
		string[] array = Norm(path).Split('/');
		for (int i = 0; i < array.Length - 1; i++)
		{
			if (!array[i].EndsWith(".rpf", StringComparison.Ordinal))
			{
				continue;
			}
			string text = string.Join('/', array.Take(i + 1));
			if (_over.TryGetValue(text, out Node value))
			{
				if (value.Deleted)
				{
					return false;
				}
			}
			else if (array.Take(i).Any((string x) => x.EndsWith(".rpf", StringComparison.Ordinal)))
			{
				if (ReadDeep(text) == null)
				{
					return false;
				}
			}
			else if (DirGone(ParentOf(text)) || BaseFile(text) == null)
			{
				return false;
			}
		}
		return true;
	}

	public bool? CompressedAt(string path)
	{
		string text = Norm(path);
		if (_over.TryGetValue(text, out Node value))
		{
			if (!value.Deleted)
			{
				return value.Compressed;
			}
			return null;
		}
		if (text.Split('/')[..^1].Any((string x) => x.EndsWith(".rpf", StringComparison.Ordinal)))
		{
			return null;
		}
		if (!(BaseFile(text) is IArchiveBinaryFile archiveBinaryFile))
		{
			return null;
		}
		return archiveBinaryFile.IsCompressed;
	}

	public List<string> FindDeepWhere(Func<string, bool> leafMatch, int maxHits = int.MaxValue)
	{
		List<string> res = new List<string>();
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		IArchiveDirectory baseRoot = BaseRoot;
		if (baseRoot != null)
		{
			List<string> list = new List<string>();
			CollectWhere(baseRoot, "", leafMatch, list, 0);
			foreach (string item in list)
			{
				string[] array = item.Split('/');
				bool flag = (_over.TryGetValue(item, out Node value) && value.Deleted) || DirGone(ParentOf(item));
				for (int i = 0; i < array.Length - 1; i++)
				{
					if (flag)
					{
						break;
					}
					if (array[i].EndsWith(".rpf", StringComparison.Ordinal) && _over.ContainsKey(string.Join('/', array.Take(i + 1))))
					{
						flag = true;
					}
				}
				if (!flag)
				{
					Hit(item);
				}
			}
		}
		foreach (var (text2, node2) in _over)
		{
			if (node2.Deleted)
			{
				continue;
			}
			if (leafMatch(node2.Name))
			{
				Hit(text2);
			}
			if (!text2.EndsWith(".rpf", StringComparison.Ordinal))
			{
				continue;
			}
			try
			{
				using Stream stream = NodeStream(node2);
				using IArchive archive = RageArchiveWrapper7.Open(stream, node2.Name, leaveOpen: true);
				List<string> list2 = new List<string>();
				CollectWhere(archive.Root, text2, leafMatch, list2, 0);
				foreach (string item2 in list2)
				{
					Hit(item2);
				}
			}
			catch
			{
			}
		}
		return res;
		void Hit(string p)
		{
			if (res.Count < maxHits && seen.Add(p))
			{
				res.Add(p);
			}
		}
	}

	private static void CollectWhere(IArchiveDirectory dir, string prefix, Func<string, bool> leafMatch, List<string> res, int depth)
	{
		if (depth > 8)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (leafMatch(archiveFile.Name))
			{
				res.Add(Join(prefix, archiveFile.Name));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			CollectWhere(archiveDirectory, Join(prefix, archiveDirectory.Name), leafMatch, res, depth + 1);
		}
		files = dir.GetFiles();
		foreach (IArchiveFile archiveFile2 in files)
		{
			if (!(archiveFile2 is IArchiveBinaryFile archiveBinaryFile) || !archiveFile2.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using IArchive archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				CollectWhere(archive.Root, Join(prefix, archiveFile2.Name), leafMatch, res, depth + 1);
			}
			catch
			{
			}
		}
	}

	public List<string> FindInOver(string leaf)
	{
		List<string> list = new List<string>();
		string text = leaf.ToLowerInvariant();
		foreach (var (text3, node2) in _over)
		{
			if (node2.Deleted)
			{
				continue;
			}
			string[] array = text3.Split('/');
			if (array[^1] == text && array.Take(array.Length - 1).Any((string x) => x.EndsWith(".rpf", StringComparison.Ordinal)))
			{
				list.Add(text3);
			}
			else
			{
				if (!text3.EndsWith(".rpf", StringComparison.Ordinal))
				{
					continue;
				}
				try
				{
					using Stream stream = NodeStream(node2);
					using IArchive archive = RageArchiveWrapper7.Open(stream, node2.Name, leaveOpen: true);
					Collect(archive.Root, text3, text, null, list, 0);
				}
				catch
				{
				}
			}
		}
		return list;
	}

	public List<string> FindInBase(string leaf, params string[] archiveHints)
	{
		List<string> list = new List<string>();
		IArchiveDirectory baseRoot = BaseRoot;
		if (baseRoot != null)
		{
			Collect(baseRoot, "", leaf.ToLowerInvariant(), archiveHints, list, 0);
		}
		return list.Where((string p) =>
		{
			string[] array = p.Split('/');
			for (int i = 0; i < array.Length - 1; i++)
			{
				if (array[i].EndsWith(".rpf", StringComparison.Ordinal) && _over.ContainsKey(string.Join('/', array.Take(i + 1))))
				{
					return false;
				}
			}
			return !DirGone(ParentOf(p));
		}).ToList();
	}

	private static void Collect(IArchiveDirectory dir, string prefix, string leaf, string[]? hints, List<string> res, int depth)
	{
		if (depth > 8)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.Equals(leaf, StringComparison.OrdinalIgnoreCase))
			{
				res.Add(Join(prefix, archiveFile.Name));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			Collect(archiveDirectory, Join(prefix, archiveDirectory.Name), leaf, hints, res, depth + 1);
		}
		files = dir.GetFiles();
		foreach (IArchiveFile f in files)
		{
			if (!(f is IArchiveBinaryFile archiveBinaryFile) || !f.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || (hints != null && hints.Length > 0 && !hints.Any((string h) => f.Name.Contains(h, StringComparison.OrdinalIgnoreCase))))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using IArchive archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				Collect(archive.Root, Join(prefix, f.Name), leaf, hints, res, depth + 1);
			}
			catch
			{
			}
		}
	}

	public static Dictionary<string, object?> ToCoreLayer(IReadOnlyList<Op> ops, string dir, string id, int priority, string? owner)
	{
		Directory.CreateDirectory(dir);
		List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
		int num = 0;
		foreach (Op op in ops)
		{
			if (op.Delete)
			{
				list.Add(new Dictionary<string, object>
				{
					["path"] = op.Path,
					["delete"] = true
				});
				continue;
			}
			string value = new string(op.Name.Select((char ch) => (!Enumerable.Contains(Path.GetInvalidFileNameChars(), ch)) ? ch : '_').ToArray());
			string text = Path.Combine(dir, $"{num++:D4}_{value}");
			File.WriteAllBytes(text, op.Bytes);
			list.Add(new Dictionary<string, object>
			{
				["path"] = op.Path,
				["file"] = text,
				["compression"] = (op.Compressed ? "auto" : "store")
			});
		}
		Dictionary<string, object> dictionary = new Dictionary<string, object>
		{
			["id"] = id,
			["priority"] = priority,
			["kind"] = "redux",
			["ops"] = list
		};
		if (!string.IsNullOrEmpty(owner))
		{
			dictionary["owner"] = owner;
		}
		return dictionary;
	}

	private static string Join(string dir, string name)
	{
		if (dir.Length != 0)
		{
			return dir + "/" + name.ToLowerInvariant();
		}
		return name.ToLowerInvariant();
	}

	private static string ParentOf(string path)
	{
		int num = path.LastIndexOf('/');
		if (num >= 0)
		{
			return path.Substring(0, num);
		}
		return "";
	}
}
