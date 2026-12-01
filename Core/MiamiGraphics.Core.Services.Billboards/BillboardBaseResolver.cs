using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardBaseResolver
{
	private sealed class CacheDoc
	{
		public string Stamp { get; set; } = "";

		public List<CacheItem> Items { get; set; } = new List<CacheItem>();
	}

	private sealed class CacheItem
	{
		public string Name { get; set; } = "";

		public string Path { get; set; } = "";

		public int Registered { get; set; }

		public long Size { get; set; }
	}

	private const int MaxDepth = 4;

	public const string LayerPrefix = "@miami_mapping/";

	public const string MajesticLayerPrefix = "@miami_majestic/";

	private static readonly (string Prefix, int Registered, string What)[] Layers = new (string, int, string)[2]
	{
		("@miami_majestic/", 1000000, "пак мест Majestic"),
		("@miami_mapping/", 2000000, "пак мест «Маппинга»")
	};

	private readonly Dictionary<string, string> _layers;

	private static readonly string[] ImplicitRoots = new string[3] { "x64", "common", "dlc_patch" };

	private readonly string _updateRpf;

	private readonly Dictionary<string, List<BillboardCandidate>> _byName;

	private readonly object _readLock = new object();

	public string UpdateStamp { get; }

	public long BuildMs { get; private init; }

	public bool FromCache { get; private init; }

	public IReadOnlyCollection<BillboardCandidate> All => _byName.Values.SelectMany((List<BillboardCandidate> x) => x).ToList();

	private BillboardBaseResolver(string updateRpf, string stamp, Dictionary<string, List<BillboardCandidate>> byName, Dictionary<string, string>? layers = null)
	{
		_updateRpf = updateRpf;
		UpdateStamp = stamp;
		_byName = byName;
		_layers = layers ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	public static string? MappingLayerOf(string updateRpf)
	{
		return LayerOf(updateRpf, "@miami_mapping/");
	}

	public static string? LayerOf(string updateRpf, string prefix)
	{
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(updateRpf));
		if (directoryName == null)
		{
			return null;
		}
		string text = Path.Combine(directoryName, "x64", "dlcpacks", prefix.Trim('@', '/'), "dlc.rpf");
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	private static Dictionary<string, string> LayersOf(string updateRpf)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		(string, int, string)[] layers = Layers;
		for (int i = 0; i < layers.Length; i++)
		{
			string item = layers[i].Item1;
			string text = LayerOf(updateRpf, item);
			if (text != null)
			{
				dictionary[item] = text;
			}
		}
		return dictionary;
	}

	public static string BaseStampOf(string updateRpf)
	{
		string text = StampOf(updateRpf);
		if (text.Length == 0)
		{
			return "";
		}
		string text2 = MappingLayerOf(updateRpf);
		if (text2 != null)
		{
			text = text + "+" + StampOf(text2);
		}
		string text3 = LayerOf(updateRpf, "@miami_majestic/");
		if (text3 != null)
		{
			text = text + "+mj" + StampOf(text3);
		}
		return text;
	}

	internal static string StampOf(string path)
	{
		FileInfo fileInfo = new FileInfo(path);
		if (!fileInfo.Exists)
		{
			return "";
		}
		return $"{fileInfo.Length}-{fileInfo.LastWriteTimeUtc.Ticks}";
	}

	public static BillboardBaseResolver Build(string updateRpf, string cacheDir, IReadOnlyCollection<string> names, IReadOnlyCollection<string> ownPaths)
	{
		long tickCount = Environment.TickCount64;
		string text = BaseStampOf(updateRpf);
		Dictionary<string, string> dictionary = LayersOf(updateRpf);
		Dictionary<string, List<BillboardCandidate>> byName = new Dictionary<string, List<BillboardCandidate>>(StringComparer.OrdinalIgnoreCase);
		if (text.Length == 0)
		{
			return new BillboardBaseResolver(updateRpf, "", byName);
		}
		HashSet<string> hashSet = new HashSet<string>(from n in names ?? Array.Empty<string>()
			where !string.IsNullOrWhiteSpace(n)
			select n.Trim().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase);
		List<string> list = (from p in ownPaths ?? Array.Empty<string>()
			where !string.IsNullOrWhiteSpace(p)
			select p.Replace('\\', '/').Trim().TrimStart('/')
				.ToLowerInvariant()).Distinct().OrderBy((string p) => p, StringComparer.Ordinal).ToList();
		string text2 = null;
		if (!string.IsNullOrEmpty(cacheDir))
		{
			string s = "v1\n" + text + "\n" + string.Join("\n", hashSet.OrderBy((string n) => n, StringComparer.Ordinal)) + "\n--\n" + string.Join("\n", list);
			string text3 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant().Substring(0, 32);
			text2 = Path.Combine(cacheDir, "base-" + text3 + ".json");
			Dictionary<string, List<BillboardCandidate>> dictionary2 = TryLoad(text2, text);
			if (dictionary2 != null)
			{
				return new BillboardBaseResolver(updateRpf, text, dictionary2, dictionary)
				{
					FromCache = true
				};
			}
		}
		Dictionary<string, List<BillboardCandidate>> byName2 = new Dictionary<string, List<BillboardCandidate>>(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count > 0)
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
				List<string> dataFiles = ReadDataFiles(rageArchiveWrapper.Root);
				Walk(rageArchiveWrapper.Root, "", 4, hashSet, list, dataFiles, byName2);
			}
			catch (IOException ex)
			{
				throw new IOException("update.rpf занят другой установкой, действующую основу не прочитать: " + ex.Message, ex);
			}
			catch (Exception ex2) when (!(ex2 is OperationCanceledException))
			{
				throw new InvalidDataException("update.rpf не читается, действующую основу не построить: " + ex2.Message, ex2);
			}
			(string, int, string)[] layers = Layers;
			for (int num = 0; num < layers.Length; num++)
			{
				var (text4, registered, what) = layers[num];
				if (dictionary.TryGetValue(text4, out var value))
				{
					WalkLayer(value, text4, registered, what, hashSet, byName2);
				}
			}
			if (BaseStampOf(updateRpf) != text)
			{
				throw new IOException("update.rpf изменился во время обхода, действующую основу надо построить заново.");
			}
		}
		if (text2 != null)
		{
			Save(text2, text, byName2);
		}
		return new BillboardBaseResolver(updateRpf, text, byName2, dictionary)
		{
			BuildMs = Environment.TickCount64 - tickCount
		};
	}

	private static void WalkLayer(string layer, string prefix, int registered, string what, HashSet<string> wanted, Dictionary<string, List<BillboardCandidate>> byName)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(layer);
			List<string> list = new List<string>();
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			string key;
			if (archiveFile != null)
			{
				foreach (XElement item2 in XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
				{
					if (string.Equals(item2.Element("fileType")?.Value, "RPF_FILE", StringComparison.OrdinalIgnoreCase))
					{
						string text = item2.Element("filename")?.Value ?? "";
						int num = text.IndexOf(":/", StringComparison.Ordinal);
						string item;
						if (num >= 0)
						{
							key = text;
							int num2 = num + 2;
							item = prefix + key.Substring(num2, key.Length - num2).Trim('/').ToLowerInvariant();
						}
						else
						{
							item = "";
						}
						list.Add(item);
					}
				}
			}
			Dictionary<string, List<BillboardCandidate>> dictionary = new Dictionary<string, List<BillboardCandidate>>(StringComparer.OrdinalIgnoreCase);
			Walk(rageArchiveWrapper.Root, prefix, 4, wanted, new List<string>(), list, dictionary);
			foreach (KeyValuePair<string, List<BillboardCandidate>> item3 in dictionary)
			{
				item3.Deconstruct(out key, out var value);
				string key2 = key;
				List<BillboardCandidate> source = value;
				if (!byName.TryGetValue(key2, out List<BillboardCandidate> value2))
				{
					value2 = (byName[key2] = new List<BillboardCandidate>());
				}
				value2.AddRange(source.Select((BillboardCandidate c) => (c.Registered < 0) ? c : c with
				{
					Registered = registered + c.Registered
				}));
			}
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			throw new InvalidDataException(what + " не читается, действующую основу не построить: " + ex.Message, ex);
		}
	}

	private static List<string> ReadDataFiles(IArchiveDirectory root)
	{
		List<string> list = new List<string>();
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return list;
		}
		foreach (XElement item in XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			list.Add(ZalazyService.UpdateRelPath(item.Element("filename")?.Value)?.TrimEnd('/') ?? "");
		}
		return list;
	}

	internal static bool IsLive(BillboardCandidate c)
	{
		if (c.Registered >= 0)
		{
			return true;
		}
		string text = c.Path.Replace('\\', '/').TrimStart('/');
		int num = text.IndexOf('/');
		if (num <= 0)
		{
			return false;
		}
		string value = text.Substring(0, num);
		string[] implicitRoots = ImplicitRoots;
		for (int i = 0; i < implicitRoots.Length; i++)
		{
			if (implicitRoots[i].Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsOwn(string path, List<string> own)
	{
		foreach (string item in own)
		{
			if (path.StartsWith(item, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static int RegisteredOf(string path, List<string> dataFiles)
	{
		int result = -1;
		for (int i = 0; i < dataFiles.Count; i++)
		{
			string text = dataFiles[i];
			if (text.Length != 0)
			{
				if (path.Length > text.Length && path[text.Length] == '/' && path.StartsWith(text, StringComparison.OrdinalIgnoreCase))
				{
					result = i;
				}
				else if (path.Equals(text, StringComparison.OrdinalIgnoreCase))
				{
					result = i;
				}
			}
		}
		return result;
	}

	private static void Walk(IArchiveDirectory dir, string prefix, int depth, HashSet<string> wanted, List<string> own, List<string> dataFiles, Dictionary<string, List<BillboardCandidate>> byName)
	{
		IArchiveFile[] files;
		IArchiveDirectory[] directories;
		try
		{
			files = dir.GetFiles();
			directories = dir.GetDirectories();
		}
		catch
		{
			return;
		}
		IArchiveFile[] array = files;
		foreach (IArchiveFile archiveFile in array)
		{
			string text = prefix + archiveFile.Name.ToLowerInvariant();
			if (IsOwn(text, own))
			{
				continue;
			}
			if (wanted.Contains(archiveFile.Name))
			{
				long size = 0L;
				try
				{
					size = archiveFile.Size;
				}
				catch
				{
				}
				if (!byName.TryGetValue(archiveFile.Name, out List<BillboardCandidate> value))
				{
					value = (byName[archiveFile.Name] = new List<BillboardCandidate>());
				}
				value.Add(new BillboardCandidate(text, RegisteredOf(text, dataFiles), size));
			}
			if (depth <= 0 || !archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = InteriorVanillaSource.OpenNested(archiveFile);
				if (rageArchiveWrapper != null)
				{
					Walk(rageArchiveWrapper.Root, text + "/", depth - 1, wanted, own, dataFiles, byName);
				}
			}
			catch
			{
			}
		}
		IArchiveDirectory[] array2 = directories;
		foreach (IArchiveDirectory archiveDirectory in array2)
		{
			string text2 = prefix + archiveDirectory.Name.ToLowerInvariant() + "/";
			if (!IsOwn(text2, own))
			{
				Walk(archiveDirectory, text2, depth, wanted, own, dataFiles, byName);
			}
		}
	}

	public BillboardCandidate? Find(string fileName)
	{
		if (string.IsNullOrEmpty(fileName) || !_byName.TryGetValue(fileName.Trim(), out List<BillboardCandidate> value) || value.Count == 0)
		{
			return null;
		}
		BillboardCandidate billboardCandidate = null;
		foreach (BillboardCandidate item in value)
		{
			if (IsLive(item) && ((object)billboardCandidate == null || item.Registered > billboardCandidate.Registered))
			{
				billboardCandidate = item;
			}
		}
		return billboardCandidate;
	}

	public byte[]? Read(BillboardCandidate c)
	{
		ArgumentNullException.ThrowIfNull(c, "c");
		string path = c.Path.Replace('\\', '/');
		string text = Layers.Select(((string Prefix, int Registered, string What) l) => l.Prefix).FirstOrDefault((string p) => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));
		bool flag = text != null;
		string text2;
		if (!flag)
		{
			text2 = path;
		}
		else
		{
			string text3 = path;
			int length = text.Length;
			text2 = text3.Substring(length, text3.Length - length);
		}
		string[] array = text2.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return null;
		}
		lock (_readLock)
		{
			if (BaseStampOf(_updateRpf) != UpdateStamp)
			{
				throw new IOException("update.rpf изменился после построения действующей основы, её надо построить заново.");
			}
			string value = null;
			if (flag && !_layers.TryGetValue(text, out value))
			{
				return null;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(value ?? _updateRpf);
				return BillboardArchiveNav.Read(rageArchiveWrapper.Root, array, null);
			}
			catch (IOException ex)
			{
				throw new IOException("update.rpf занят другой установкой, " + c.Path + " не прочитать: " + ex.Message, ex);
			}
		}
	}

	private static Dictionary<string, List<BillboardCandidate>>? TryLoad(string file, string stamp)
	{
		try
		{
			if (!File.Exists(file))
			{
				return null;
			}
			CacheDoc cacheDoc = JsonSerializer.Deserialize<CacheDoc>(File.ReadAllText(file));
			if (cacheDoc == null || cacheDoc.Stamp != stamp)
			{
				return null;
			}
			Dictionary<string, List<BillboardCandidate>> dictionary = new Dictionary<string, List<BillboardCandidate>>(StringComparer.OrdinalIgnoreCase);
			foreach (CacheItem item in cacheDoc.Items)
			{
				if (!dictionary.TryGetValue(item.Name, out var value))
				{
					value = (dictionary[item.Name] = new List<BillboardCandidate>());
				}
				value.Add(new BillboardCandidate(item.Path, item.Registered, item.Size));
			}
			return dictionary;
		}
		catch
		{
			return null;
		}
	}

	private static void Save(string file, string stamp, Dictionary<string, List<BillboardCandidate>> byName)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(file));
			CacheDoc value = new CacheDoc
			{
				Stamp = stamp,
				Items = byName.SelectMany((KeyValuePair<string, List<BillboardCandidate>> kv) => kv.Value.Select((BillboardCandidate c) => new CacheItem
				{
					Name = kv.Key.ToLowerInvariant(),
					Path = c.Path,
					Registered = c.Registered,
					Size = c.Size
				})).ToList()
			};
			File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(value));
			File.Move(file + ".tmp", file, overwrite: true);
		}
		catch
		{
		}
	}
}
