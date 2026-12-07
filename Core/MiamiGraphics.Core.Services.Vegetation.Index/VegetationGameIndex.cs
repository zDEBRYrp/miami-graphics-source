using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using MiamiGraphics.Core.System;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.Services.Vegetation.Index;

public sealed class VegetationGameIndex
{
	private sealed record Want(string Name, string? Archive, string? Inner, string? VanillaAddress);

	private sealed class Ctx
	{
		public required string Root;

		public required Dictionary<string, Want> Wants;

		public readonly ConcurrentQueue<string> Log = new ConcurrentQueue<string>();

		public readonly ConcurrentBag<VegSource> Candidates = new ConcurrentBag<VegSource>();

		public readonly HashSet<string> BaseReplaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public readonly List<(string Pack, string Archive, string Inner, RpfItem Item, string Stamp, long Seq)> Patches = new List<(string, string, string, RpfItem, string, long)>();

		public readonly Dictionary<string, List<(string Disk, string Start)>> PlatformPacks = new Dictionary<string, List<(string, string)>>(StringComparer.OrdinalIgnoreCase);

		public List<string> DlcList = new List<string>();

		public void L(string line)
		{
			Log.Enqueue(line);
		}

		public bool Wanted(string name)
		{
			return Wants.ContainsKey(name);
		}
	}

	private sealed record Snapshot(string Inventory, Dictionary<string, long> Archives);

	public const int FormatVersion = 1;

	public const string UpdateRel = "update/update.rpf";

	public const string Update2Rel = "update/update2.rpf";

	private const string SnapshotFile = "base-snapshot.json";

	private const int KeepCacheFiles = 4;

	private readonly Dictionary<string, VegSource> _sources;

	private readonly Func<IDisposable>? _lockUpdateRpf;

	private volatile Func<CancellationToken, IDisposable>? _lockUpdateRpfCt;

	private bool _dirty;

	public string GtaRoot { get; }

	public string Fingerprint { get; }

	public string InventoryVersion { get; }

	public IReadOnlyCollection<string> Names { get; }

	public IReadOnlyList<string> Missing { get; }

	public IReadOnlyList<string> Patched { get; }

	public IReadOnlyList<string> Log { get; }

	public double Seconds { get; private set; }

	public bool FromCache { get; private set; }

	public IEnumerable<VegSource> Sources => _sources.Values;

	public int Count => _sources.Count;

	public VegetationIndexInfo Info => new VegetationIndexInfo(_sources.Count, Missing.Count, Patched.Count, Fingerprint, Math.Round(Seconds, 2));

	public IReadOnlyDictionary<VegLayer, int> LayerCounts => (from s in _sources.Values
		group s by s.Layer).ToDictionary((IGrouping<VegLayer, VegSource> g) => g.Key, (IGrouping<VegLayer, VegSource> g) => g.Count());

	private static int Degree => BackgroundWork.Degree(Math.Max(2, Environment.ProcessorCount));

	private VegetationGameIndex(string gtaRoot, string fingerprint, string inventoryVersion, IEnumerable<VegSource> sources, IReadOnlyCollection<string> names, IReadOnlyList<string> missing, IReadOnlyList<string> patched, IReadOnlyList<string> log, Func<IDisposable>? lockUpdateRpf)
	{
		GtaRoot = gtaRoot;
		Fingerprint = fingerprint;
		InventoryVersion = inventoryVersion;
		_sources = new Dictionary<string, VegSource>(StringComparer.OrdinalIgnoreCase);
		foreach (VegSource source in sources)
		{
			source.Owner = this;
			_sources[source.Name] = source;
		}
		Names = names;
		Missing = missing;
		Patched = patched;
		Log = log;
		_lockUpdateRpf = lockUpdateRpf;
	}

	public VegSource? Find(string name)
	{
		if (!_sources.TryGetValue(name, out VegSource value))
		{
			return null;
		}
		return value;
	}

	public byte[] Read(VegSource source)
	{
		return Read(source, CancellationToken.None);
	}

	public byte[] Read(VegSource source, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();
		string text = Path.Combine(GtaRoot, source.ArchivePath);
		using (source.IsUpdateArchive ? AcquireUpdateRpf(ct) : null)
		{
			ct.ThrowIfCancellationRequested();
			if (!File.Exists(text))
			{
				throw new VegIndexStaleException(source.ArchivePath + ": архива больше нет.");
			}
			if (!string.IsNullOrEmpty(source.ArchiveStamp) && StampOf(text) != source.ArchiveStamp)
			{
				throw new VegIndexStaleException(source.ArchivePath + ": архив поменялся после индекса.");
			}
			using SafeFileHandle handle = RpfReader.Open(text);
			if (source.Size <= 0 || source.Size > int.MaxValue)
			{
				throw new InvalidDataException($"{source.Name}: длина {source.Size}.");
			}
			byte[] array = new byte[source.Size];
			if (RandomAccess.Read(handle, array, source.At) != array.Length)
			{
				throw new VegIndexStaleException(source.Name + ": запись за краем архива.");
			}
			if (source.Resource)
			{
				RpfReader.FixResourceHeader(array, source.SystemFlags, source.GraphicsFlags);
				if (array.Length > 16 && (array[16] & 6) == 6)
				{
					throw new VegIndexStaleException(source.Name + ": по адресу индекса не ресурс.");
				}
			}
			return array;
		}
	}

	public void UseUpdateRpfLock(Func<CancellationToken, IDisposable>? lockUpdateRpf)
	{
		_lockUpdateRpfCt = lockUpdateRpf;
	}

	private IDisposable? AcquireUpdateRpf(CancellationToken ct)
	{
		Func<CancellationToken, IDisposable> lockUpdateRpfCt = _lockUpdateRpfCt;
		if (lockUpdateRpfCt != null)
		{
			return lockUpdateRpfCt(ct);
		}
		return _lockUpdateRpf?.Invoke();
	}

	internal string Sha256Of(VegSource source)
	{
		string result = Convert.ToHexString(SHA256.HashData(Read(source))).ToLowerInvariant();
		_dirty = true;
		return result;
	}

	public void RememberBytes(VegSource source, byte[] bytes)
	{
		if (!source.IdentityKnown)
		{
			source.SetIdentity("sha:" + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
			_dirty = true;
		}
	}

	public static string StampOf(string disk)
	{
		FileInfo fileInfo = new FileInfo(disk);
		if (!fileInfo.Exists)
		{
			return "-";
		}
		return $"{fileInfo.Length}:{new DateTimeOffset(fileInfo.LastWriteTimeUtc).ToUnixTimeMilliseconds()}";
	}

	public static IReadOnlyList<string> GameArchives(string gtaRoot)
	{
		List<string> list = new List<string>();
		Add(Path.Combine(gtaRoot, "update", "update.rpf"));
		Add(Path.Combine(gtaRoot, "update", "update2.rpf"));
		foreach (string item in SafeFiles(gtaRoot, "x64*.rpf", SearchOption.TopDirectoryOnly))
		{
			Add(item);
		}
		string[] array = new string[2]
		{
			Path.Combine(gtaRoot, "x64", "dlcpacks"),
			Path.Combine(gtaRoot, "update", "x64", "dlcpacks")
		};
		foreach (string text in array)
		{
			if (!Directory.Exists(text))
			{
				continue;
			}
			foreach (string item2 in SafeDirs(text))
			{
				if (VegetationDlcLayout.IsOwnPackName(Path.GetFileName(item2)))
				{
					continue;
				}
				foreach (string item3 in SafeFiles(item2, "*.rpf", SearchOption.AllDirectories))
				{
					Add(item3);
				}
			}
		}
		return list;
		void Add(string full)
		{
			if (File.Exists(full))
			{
				list.Add(Rel(gtaRoot, full));
			}
		}
	}

	public static string ComputeFingerprint(string gtaRoot, string inventoryVersion)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("fmt:").Append(1).Append('\n')
			.Append("inv:")
			.Append(inventoryVersion)
			.Append('\n');
		foreach (string item in GameArchives(gtaRoot))
		{
			stringBuilder.Append(item).Append('|').Append(StampOf(Path.Combine(gtaRoot, item)))
				.Append('\n');
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).ToLowerInvariant().Substring(0, 24);
	}

	public static VegetationGameIndex LoadOrBuild(string gtaRoot, VegetationInventory inventory, IEnumerable<string>? extraNames, string cacheDir, Func<IDisposable>? lockUpdateRpf, IProgress<VegProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		gtaRoot = Path.GetFullPath(gtaRoot);
		Dictionary<string, Want> dictionary = Wanted(inventory, extraNames);
		string text = ComputeFingerprint(gtaRoot, inventory.Sha256);
		Directory.CreateDirectory(cacheDir);
		VegetationGameIndex vegetationGameIndex = TryLoad(Path.Combine(cacheDir, text + ".json.gz"), gtaRoot, text, inventory.Sha256, lockUpdateRpf);
		if (vegetationGameIndex != null)
		{
			HashSet<string> hashSet = new HashSet<string>(vegetationGameIndex.Names, StringComparer.OrdinalIgnoreCase);
			if (dictionary.Keys.All(hashSet.Contains))
			{
				vegetationGameIndex.Seconds = stopwatch.Elapsed.TotalSeconds;
				vegetationGameIndex.FromCache = true;
				progress?.Report(new VegProgress("index", "resolve", 1, 1));
				return vegetationGameIndex;
			}
			foreach (string name in vegetationGameIndex.Names)
			{
				if (!dictionary.ContainsKey(name))
				{
					dictionary[name] = new Want(name, null, null, null);
				}
			}
		}
		VegetationGameIndex vegetationGameIndex2 = Build(gtaRoot, inventory, dictionary, cacheDir, lockUpdateRpf, progress, ct);
		vegetationGameIndex2.Save(cacheDir);
		return vegetationGameIndex2;
	}

	public static VegetationGameIndex Build(string gtaRoot, VegetationInventory inventory, IEnumerable<string>? extraNames, string? cacheDir, Func<IDisposable>? lockUpdateRpf, IProgress<VegProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return Build(Path.GetFullPath(gtaRoot), inventory, Wanted(inventory, extraNames), cacheDir, lockUpdateRpf, progress, ct);
	}

	public void Save(string cacheDir)
	{
		Directory.CreateDirectory(cacheDir);
		string text = Path.Combine(cacheDir, Fingerprint + ".json.gz");
		string text2 = text + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		using (FileStream stream = new FileStream(text2, FileMode.Create, FileAccess.Write, FileShare.None))
		{
			using GZipStream utf8Json = new GZipStream(stream, CompressionLevel.Fastest);
			using Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(utf8Json);
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteNumber("version", 1);
			utf8JsonWriter.WriteString("fingerprint", Fingerprint);
			utf8JsonWriter.WriteString("inventory", InventoryVersion);
			utf8JsonWriter.WriteString("root", GtaRoot);
			utf8JsonWriter.WriteString("built", DateTime.UtcNow.ToString("O"));
			utf8JsonWriter.WriteNumber("seconds", Math.Round(Seconds, 3));
			Strings(utf8JsonWriter, "names", Names.OrderBy((string n) => n, StringComparer.Ordinal));
			Strings(utf8JsonWriter, "missing", Missing);
			Strings(utf8JsonWriter, "patched", Patched);
			Strings(utf8JsonWriter, "log", Log);
			utf8JsonWriter.WriteStartArray("sources");
			foreach (VegSource item in _sources.Values.OrderBy((VegSource s) => s.Name, StringComparer.Ordinal))
			{
				utf8JsonWriter.WriteStartObject();
				utf8JsonWriter.WriteString("n", item.Name);
				utf8JsonWriter.WriteString("a", item.ArchivePath);
				utf8JsonWriter.WriteString("p", item.InnerPath);
				utf8JsonWriter.WriteNumber("l", (int)item.Layer);
				if (item.Origin.Length > 0)
				{
					utf8JsonWriter.WriteString("o", item.Origin);
				}
				utf8JsonWriter.WriteNumber("r", item.Rank);
				utf8JsonWriter.WriteNumber("at", item.At);
				utf8JsonWriter.WriteNumber("sz", item.Size);
				if (item.Resource)
				{
					utf8JsonWriter.WriteNumber("sf", item.SystemFlags);
					utf8JsonWriter.WriteNumber("gf", item.GraphicsFlags);
				}
				utf8JsonWriter.WriteString("st", item.ArchiveStamp);
				string knownIdentity = item.KnownIdentity;
				if (knownIdentity != null)
				{
					utf8JsonWriter.WriteString("id", knownIdentity);
				}
				utf8JsonWriter.WriteEndObject();
			}
			utf8JsonWriter.WriteEndArray();
			utf8JsonWriter.WriteEndObject();
		}
		File.Move(text2, text, overwrite: true);
		_dirty = false;
		try
		{
			foreach (FileInfo item2 in (from f in new DirectoryInfo(cacheDir).GetFiles("*.json.gz")
				orderby f.LastWriteTimeUtc descending
				select f).Skip(4))
			{
				item2.Delete();
			}
		}
		catch
		{
		}
	}

	public bool SaveIdentities(string cacheDir)
	{
		if (!_dirty)
		{
			return false;
		}
		Save(cacheDir);
		return true;
	}

	private static void Strings(Utf8JsonWriter w, string name, IEnumerable<string> values)
	{
		w.WriteStartArray(name);
		foreach (string value in values)
		{
			w.WriteStringValue(value);
		}
		w.WriteEndArray();
	}

	private static VegetationGameIndex? TryLoad(string path, string gtaRoot, string fp, string inventoryVersion, Func<IDisposable>? lockUpdateRpf)
	{
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			using GZipStream utf8Json = new GZipStream(stream, CompressionMode.Decompress);
			using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
			JsonElement root = jsonDocument.RootElement;
			if (root.GetProperty("version").GetInt32() != 1)
			{
				return null;
			}
			if (root.GetProperty("fingerprint").GetString() != fp || root.GetProperty("inventory").GetString() != inventoryVersion)
			{
				return null;
			}
			if (!string.Equals(root.GetProperty("root").GetString(), gtaRoot, StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			List<VegSource> list = new List<VegSource>();
			foreach (JsonElement item in root.GetProperty("sources").EnumerateArray())
			{
				VegSource vegSource = new VegSource
				{
					Name = item.GetProperty("n").GetString(),
					ArchivePath = item.GetProperty("a").GetString(),
					InnerPath = item.GetProperty("p").GetString(),
					Layer = (VegLayer)item.GetProperty("l").GetInt32(),
					Origin = (item.TryGetProperty("o", out var value) ? (value.GetString() ?? "") : ""),
					Rank = item.GetProperty("r").GetInt64(),
					At = item.GetProperty("at").GetInt64()
				};
				JsonElement value2 = item.GetProperty("sz");
				vegSource.Size = value2.GetInt64();
				vegSource.Resource = item.TryGetProperty("sf", out value2);
				vegSource.SystemFlags = (item.TryGetProperty("sf", out var value3) ? value3.GetUInt32() : 0u);
				vegSource.GraphicsFlags = (item.TryGetProperty("gf", out var value4) ? value4.GetUInt32() : 0u);
				vegSource.ArchiveStamp = item.GetProperty("st").GetString() ?? "";
				VegSource vegSource2 = vegSource;
				if (item.TryGetProperty("id", out var value5))
				{
					vegSource2.SetIdentity(value5.GetString());
				}
				list.Add(vegSource2);
			}
			HashSet<string> names = new HashSet<string>(Arr("names"), StringComparer.OrdinalIgnoreCase);
			return new VegetationGameIndex(gtaRoot, fp, inventoryVersion, list, names, Arr("missing"), Arr("patched"), Arr("log"), lockUpdateRpf)
			{
				Seconds = root.GetProperty("seconds").GetDouble()
			};
			List<string> Arr(string n)
			{
				return (from e in root.GetProperty(n).EnumerateArray()
					select e.GetString() ?? "").ToList();
			}
		}
		catch
		{
			return null;
		}
	}

	private static Dictionary<string, Want> Wanted(VegetationInventory inventory, IEnumerable<string>? extraNames)
	{
		Dictionary<string, Want> wants = new Dictionary<string, Want>(StringComparer.OrdinalIgnoreCase);
		foreach (VegFile file in inventory.Files)
		{
			Add(file.Name, file.At);
		}
		foreach (VegGrassMap grassMap in inventory.GrassMaps)
		{
			Add(grassMap.Name, grassMap.At);
		}
		foreach (VegStub stub in inventory.Stubs)
		{
			Add(stub.Name, stub.At);
		}
		foreach (string item3 in extraNames ?? Enumerable.Empty<string>())
		{
			if (string.IsNullOrWhiteSpace(item3))
			{
				continue;
			}
			string text = item3.Trim().Replace('\\', '/');
			if (text.Contains(':'))
			{
				string text2 = text;
				int num = text.LastIndexOf('/') + 1;
				string text3 = text2.Substring(num, text2.Length - num);
				if (text3.Contains(':'))
				{
					text2 = text3;
					num = text3.IndexOf(':') + 1;
					text3 = text2.Substring(num, text2.Length - num);
				}
				Add(text3, text);
			}
			else
			{
				string text2 = text;
				int num = text.LastIndexOf('/') + 1;
				Add(text2.Substring(num, text2.Length - num), null);
			}
		}
		return wants;
		void Add(string name, string? at)
		{
			name = name.Trim().ToLowerInvariant();
			if (name.Length != 0 && !wants.ContainsKey(name))
			{
				string archive = null;
				string inner = null;
				if (at != null)
				{
					(string Archive, string Path) tuple = VegetationInventory.SplitAt(at);
					string item = tuple.Archive;
					string item2 = tuple.Path;
					archive = item;
					inner = item2.Replace('\\', '/').Trim('/').ToLowerInvariant();
				}
				wants[name] = new Want(name, archive, inner, at);
			}
		}
	}

	internal static long RankOf(VegLayer layer, int order, long seq)
	{
		return (layer switch
		{
			VegLayer.Base => 0L, 
			VegLayer.Update => 1L, 
			VegLayer.Update2 => 2L, 
			VegLayer.Overlay => 3 + Math.Min(order, 990), 
			VegLayer.Dlc => 1000 + 2L * (long)order, 
			VegLayer.DlcPatch => 1001 + 2L * (long)order, 
			_ => 0L, 
		} << 32) | (seq & 0xFFFFFFFFu);
	}

	private static VegetationGameIndex Build(string gtaRoot, VegetationInventory inventory, Dictionary<string, Want> wants, string? cacheDir, Func<IDisposable>? lockUpdateRpf, IProgress<VegProgress>? progress, CancellationToken ct)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (!Directory.Exists(gtaRoot))
		{
			throw new DirectoryNotFoundException("Нет папки игры: " + gtaRoot + ".");
		}
		VanillaGameIndex.EnsureKeys();
		string fingerprint = ComputeFingerprint(gtaRoot, inventory.Sha256);
		Ctx ctx = new Ctx
		{
			Root = gtaRoot,
			Wants = wants
		};
		List<string> list = SafeFiles(gtaRoot, "x64*.rpf", SearchOption.TopDirectoryOnly).ToList();
		int total = list.Count + 3;
		int done = 0;
		ScanUpdate(ctx, Path.Combine(gtaRoot, "update", "update.rpf"), "update/update.rpf", VegLayer.Update, lockUpdateRpf, ct);
		Step("scan");
		string text = Path.Combine(gtaRoot, "update", "update2.rpf");
		if (File.Exists(text))
		{
			ScanUpdate(ctx, text, "update/update2.rpf", VegLayer.Update2, null, ct);
		}
		else
		{
			ctx.L("update2.rpf: нет");
		}
		Step("scan");
		ScanBase(ctx, list, cacheDir, inventory.Sha256, ct, () =>
		{
			Step("scan");
		});
		total += ctx.DlcList.Count;
		progress?.Report(new VegProgress("index", "scan", done, total));
		ScanPacks(ctx, ct, () =>
		{
			Step("scan");
		});
		HashSet<string> found = new HashSet<string>(ctx.Candidates.Select((VegSource c) => c.Name), StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = wants.Keys.Where((string n) => !found.Contains(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count > 0)
		{
			int value = WalkBase(ctx, list, hashSet, ct);
			ctx.L($"обход базы за {hashSet.Count} именами без адреса: нашлось {value}");
		}
		Step("resolve");
		List<VegSource> list2 = (from g in ctx.Candidates.GroupBy((VegSource c) => c.Name, StringComparer.OrdinalIgnoreCase)
			select g.OrderByDescending((VegSource c) => c.Rank).ThenBy((VegSource c) => c.Address, StringComparer.Ordinal).First()).ToList();
		HashSet<string> have = new HashSet<string>(list2.Select((VegSource w) => w.Name), StringComparer.OrdinalIgnoreCase);
		List<string> list3 = wants.Keys.Where((string n) => !have.Contains(n)).OrderBy((string n) => n, StringComparer.Ordinal).ToList();
		List<string> list4 = (from w in list2
			where wants.TryGetValue(w.Name, out Want value2) && value2.VanillaAddress != null && !string.Equals(Norm(value2.VanillaAddress), Norm(w.InventoryAddress), StringComparison.OrdinalIgnoreCase)
			select w.Name).OrderBy((string n) => n, StringComparer.Ordinal).ToList();
		foreach (IGrouping<VegLayer, VegSource> item in from w in list2
			group w by w.Layer into g
			orderby g.Key
			select g)
		{
			ctx.L($"слой {item.Key}: {item.Count()} файлов");
		}
		ctx.L($"нет в игре: {list3.Count}, не как в чистой игре: {list4.Count}");
		VegetationGameIndex result = new VegetationGameIndex(gtaRoot, fingerprint, inventory.Sha256, list2, wants.Keys.ToList(), list3, list4, ctx.Log.ToList(), lockUpdateRpf)
		{
			Seconds = stopwatch.Elapsed.TotalSeconds
		};
		IProgress<VegProgress>? progress2 = progress;
		if (progress2 != null)
		{
			progress2.Report(new VegProgress("index", "resolve", total, total));
			return result;
		}
		return result;
		void Step(string phase)
		{
			progress?.Report(new VegProgress("index", phase, Interlocked.Increment(ref done), total));
		}
	}

	private static string Norm(string address)
	{
		return address.Replace('\\', '/').ToLowerInvariant();
	}

	private static void ScanUpdate(Ctx ctx, string disk, string rel, VegLayer layer, Func<IDisposable>? lockUpdateRpf, CancellationToken ct)
	{
		if (!File.Exists(disk))
		{
			ctx.L(rel + ": нет");
			return;
		}
		string stamp;
		long seq;
		int hits;
		using (lockUpdateRpf?.Invoke())
		{
			stamp = StampOf(disk);
			using RpfTree rpfTree = new RpfTree(disk);
			bool flag = layer == VegLayer.Update;
			List<string> list = new List<string>();
			if (flag)
			{
				string text = RpfReader.ReadText(rpfTree.Handle, rpfTree.Root, "content.xml");
				list = ((text != null) ? ParseOverlays(text) : new List<string>());
				string text2 = RpfReader.ReadText(rpfTree.Handle, rpfTree.Root, "common/data/dlclist.xml");
				if (text2 == null)
				{
					ctx.L("update.rpf: нет common/data/dlclist.xml - паки не берутся");
				}
				ctx.DlcList = ((text2 != null) ? ParseDlcList(text2) : new List<string>());
				ctx.L($"update.rpf: паков в dlclist {ctx.DlcList.Count}, оверлеев в content.xml {list.Count}");
			}
			HashSet<string> hashSet = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
			seq = 0L;
			int num = 0;
			int num2 = 0;
			hits = 0;
			foreach (RpfItem item5 in rpfTree.Root.Items)
			{
				ct.ThrowIfCancellationRequested();
				string path = item5.Path;
				if (path.StartsWith("dlc_patch/", StringComparison.Ordinal))
				{
					string[] array = path.Split('/', 3);
					if (array.Length < 3)
					{
						continue;
					}
					string item = array[1];
					num2++;
					if (item5.IsArchive)
					{
						foreach (var (item2, _, rpfItem) in rpfTree.Walk(null, path))
						{
							if (!rpfItem.IsArchive && ctx.Wanted(rpfItem.Name))
							{
								lock (ctx.Patches)
								{
									ctx.Patches.Add((item, rel, item2, rpfItem, stamp, seq++));
								}
							}
						}
					}
					else if (ctx.Wanted(item5.Name))
					{
						lock (ctx.Patches)
						{
							ctx.Patches.Add((item, rel, path, item5, stamp, seq++));
						}
					}
				}
				else
				{
					if (hashSet.Contains(path) || !path.StartsWith("x64/", StringComparison.Ordinal))
					{
						continue;
					}
					if (path.StartsWith("x64/levels/", StringComparison.Ordinal) && !path.StartsWith("x64/levels/gta5/script", StringComparison.Ordinal))
					{
						num++;
					}
					if (item5.IsArchive)
					{
						lock (ctx.BaseReplaced)
						{
							HashSet<string> baseReplaced = ctx.BaseReplaced;
							string text3 = path;
							baseReplaced.Add(text3.Substring(4, text3.Length - 4));
						}
						foreach (var (inner, owner, item3) in rpfTree.Walk(null, path))
						{
							Take(inner, owner, item3, layer, "", 0);
						}
					}
					else
					{
						Take(path, rpfTree.Root, item5, layer, "", 0);
					}
				}
			}
			for (int i = 0; i < list.Count; i++)
			{
				string text4 = list[i];
				RpfItem rpfItem2 = rpfTree.Root.Find(text4);
				if (rpfItem2 == null)
				{
					ctx.L("оверлей " + text4 + ": прописан, файла нет");
					continue;
				}
				int num3 = hits;
				if (rpfItem2.IsArchive)
				{
					foreach (var (inner2, owner2, item4) in rpfTree.Walk(null, text4))
					{
						Take(inner2, owner2, item4, VegLayer.Overlay, text4, i);
					}
				}
				else
				{
					Take(text4, rpfTree.Root, rpfItem2, VegLayer.Overlay, text4, i);
				}
				if (hits > num3)
				{
					ctx.L($"оверлей {text4}: файлов растительности {hits - num3}");
				}
			}
			if (!flag)
			{
				ctx.L((num == 0 && num2 == 0) ? $"{Path.GetFileName(disk)}: карт и dlc_patch нет (только скрипты, шейдеры, тексты), файлов растительности {hits}" : $"{Path.GetFileName(disk)}: x64/levels {num}, dlc_patch {num2}, файлов растительности {hits} - слой поверх update.rpf");
			}
			foreach (string error in rpfTree.Errors)
			{
				ctx.L(rel + ": " + error);
			}
		}
		void Take(string inner3, RpfToc rpfToc, RpfItem rpfItem3, VegLayer l, string origin, int order)
		{
			if (!rpfItem3.IsArchive && ctx.Wanted(rpfItem3.Name))
			{
				hits++;
				ctx.Candidates.Add(Source(rpfItem3, rel, inner3, l, origin, RankOf(l, order, seq++), stamp));
			}
		}
	}

	private static VegSource Source(RpfItem item, string archive, string inner, VegLayer layer, string origin, long rank, string stamp)
	{
		return new VegSource
		{
			Name = item.Name.ToLowerInvariant(),
			ArchivePath = archive,
			InnerPath = inner,
			Layer = layer,
			Origin = origin,
			Rank = rank,
			At = item.At,
			Size = item.Size,
			Resource = item.Resource,
			SystemFlags = item.SystemFlags,
			GraphicsFlags = item.GraphicsFlags,
			ArchiveStamp = stamp
		};
	}

	private static IEnumerable<string> ArchivePrefixes(string inner)
	{
		string[] parts = inner.Split('/');
		for (int i = 0; i < parts.Length - 1; i++)
		{
			if (parts[i].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				yield return string.Join('/', parts, 0, i + 1);
			}
		}
	}

	private static void ScanBase(Ctx ctx, List<string> bases, string? cacheDir, string inventoryVersion, CancellationToken ct, Action step)
	{
		Snapshot snapshot = null;
		string text = ((cacheDir == null) ? null : Path.Combine(cacheDir, "base-snapshot.json"));
		try
		{
			if (text != null && File.Exists(text))
			{
				Snapshot snapshot2 = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(text));
				if (snapshot2 != null && snapshot2.Inventory == inventoryVersion)
				{
					snapshot = snapshot2;
				}
			}
		}
		catch
		{
			snapshot = null;
		}
		Dictionary<string, List<Want>> byArchive = (from w in ctx.Wants.Values
			where w.Archive != null && Regex.IsMatch(w.Archive, "^x64[a-z]\\.rpf$", RegexOptions.IgnoreCase)
			group w by w.Archive.ToLowerInvariant()).ToDictionary((IGrouping<string, Want> g) => g.Key, (IGrouping<string, Want> g) => g.ToList());
		ConcurrentDictionary<string, long> sizes = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
		ConcurrentBag<string> notAtAddress = new ConcurrentBag<string>();
		ConcurrentBag<(string Pack, string Disk, string Start)> platform = new ConcurrentBag<(string, string, string)>();
		HashSet<string> need = ctx.DlcList.Where((string x) => x.StartsWith("platform:", StringComparison.Ordinal)).Select((string x) =>
		{
			int length = "platform:".Length;
			return x.Substring(length, x.Length - length);
		}).ToHashSet(StringComparer.OrdinalIgnoreCase);
		Parallel.ForEach(bases, new ParallelOptions
		{
			MaxDegreeOfParallelism = Degree,
			CancellationToken = ct
		}, (string disk) =>
		{
			using (BackgroundWork.LowerThread())
			{
				string text2 = Path.GetFileName(disk).ToLowerInvariant();
				try
				{
					string stamp = StampOf(disk);
					using RpfTree rpfTree = new RpfTree(disk);
					sizes[text2] = new FileInfo(disk).Length;
					foreach (RpfItem item3 in rpfTree.Root.Items)
					{
						if (item3.IsArchive && item3.Path.StartsWith("dlcpacks/", StringComparison.Ordinal))
						{
							string[] array = item3.Path.Split('/');
							if (array.Length == 3 && need.Contains(array[1]))
							{
								platform.Add((array[1], disk, item3.Path));
							}
						}
					}
					bool flag = snapshot != null && snapshot.Archives.TryGetValue(text2, out var value2) && value2 != new FileInfo(disk).Length;
					if (!byArchive.TryGetValue(text2, out var value3))
					{
						return;
					}
					if (flag)
					{
						ctx.L(text2 + ": размер не как в снимке - обход оглавлений");
						HashSet<string> hashSet = value3.Select((Want w) => w.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
						foreach (var (inner, _, rpfItem) in rpfTree.Walk())
						{
							if (!rpfItem.IsArchive && hashSet.Remove(rpfItem.Name))
							{
								AddBase(ctx, rpfItem, text2, inner, stamp);
							}
						}
						{
							foreach (string item4 in hashSet)
							{
								notAtAddress.Add(item4);
							}
							return;
						}
					}
					foreach (Want item5 in value3)
					{
						(RpfToc, RpfItem)? tuple3 = rpfTree.Locate(item5.Inner);
						if (tuple3.HasValue)
						{
							(RpfToc, RpfItem) valueOrDefault = tuple3.GetValueOrDefault();
							if (string.Equals(valueOrDefault.Item2.Name, item5.Name, StringComparison.OrdinalIgnoreCase))
							{
								AddBase(ctx, valueOrDefault.Item2, text2, item5.Inner, stamp);
								continue;
							}
						}
						notAtAddress.Add(item5.Name);
					}
					foreach (string error in rpfTree.Errors)
					{
						ctx.L(text2 + ": " + error);
					}
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					ctx.L(text2 + ": не прочитан (" + ex.Message + ")");
				}
				finally
				{
					step();
				}
			}
		});
		foreach (var (key, item, item2) in platform.OrderBy(((string Pack, string Disk, string Start) p) => p.Start, StringComparer.Ordinal))
		{
			if (!ctx.PlatformPacks.TryGetValue(key, out List<(string, string)> value))
			{
				value = (ctx.PlatformPacks[key] = new List<(string, string)>());
			}
			value.Add((item, item2));
		}
		if (!notAtAddress.IsEmpty)
		{
			ctx.L($"база: по адресу описи не нашлось {notAtAddress.Count} имён");
		}
		if (!(snapshot == null) || text == null || sizes.Count <= 0)
		{
			return;
		}
		try
		{
			File.WriteAllText(text, JsonSerializer.Serialize(new Snapshot(inventoryVersion, sizes.OrderBy((KeyValuePair<string, long> k) => k.Key).ToDictionary((KeyValuePair<string, long> k) => k.Key, (KeyValuePair<string, long> k) => k.Value))));
		}
		catch
		{
		}
	}

	private static void AddBase(Ctx ctx, RpfItem item, string archive, string inner, string stamp)
	{
		foreach (string item2 in ArchivePrefixes(inner))
		{
			if (ctx.BaseReplaced.Contains(item2))
			{
				return;
			}
		}
		ctx.Candidates.Add(Source(item, archive, inner, VegLayer.Base, "", RankOf(VegLayer.Base, 0, 0L), stamp));
	}

	private static int WalkBase(Ctx ctx, List<string> bases, HashSet<string> names, CancellationToken ct)
	{
		int found = 0;
		Parallel.ForEach(bases, new ParallelOptions
		{
			MaxDegreeOfParallelism = Degree,
			CancellationToken = ct
		}, (string disk) =>
		{
			using (BackgroundWork.LowerThread())
			{
				string text = Path.GetFileName(disk).ToLowerInvariant();
				try
				{
					string stamp = StampOf(disk);
					using RpfTree rpfTree = new RpfTree(disk);
					foreach (var (inner, _, rpfItem) in rpfTree.Walk((string p) => !p.StartsWith("dlcpacks/", StringComparison.Ordinal)))
					{
						if (!rpfItem.IsArchive && names.Contains(rpfItem.Name))
						{
							AddBase(ctx, rpfItem, text, inner, stamp);
							Interlocked.Increment(ref found);
						}
					}
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					ctx.L(text + ": обход не удался (" + ex.Message + ")");
				}
			}
		});
		return found;
	}

	private static void ScanPacks(Ctx ctx, CancellationToken ct, Action step)
	{
		List<(int, string, List<(string, string)>)> list = new List<(int, string, List<(string, string)>)>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < ctx.DlcList.Count; i++)
		{
			string text = ctx.DlcList[i];
			bool flag = text.StartsWith("platform:", StringComparison.Ordinal);
			string text2;
			if (!flag)
			{
				text2 = text;
			}
			else
			{
				string text3 = text;
				int length = "platform:".Length;
				text2 = text3.Substring(length, text3.Length - length);
			}
			string text4 = text2;
			if (!hashSet.Add(text4))
			{
				continue;
			}
			if (VegetationDlcLayout.IsOwnPackName(text4))
			{
				ctx.L($"dlclist #{i} {text4}: свой пакет - не берётся");
				continue;
			}
			if (flag)
			{
				if (ctx.PlatformPacks.TryGetValue(text4, out List<(string, string)> value))
				{
					list.Add((i, text4, value));
					continue;
				}
				ctx.L($"dlclist #{i} {text}: нет ни в одном x64*.rpf");
				continue;
			}
			string text5 = Path.Combine(ctx.Root, "update", "x64", "dlcpacks", text4);
			if (!Directory.Exists(text5))
			{
				text5 = Path.Combine(ctx.Root, "x64", "dlcpacks", text4);
			}
			if (!Directory.Exists(text5))
			{
				ctx.L($"dlclist #{i} {text4}: папки нет");
				continue;
			}
			List<(string, string)> list2 = (from f in (from f in SafeFiles(text5, "*.rpf", SearchOption.TopDirectoryOnly)
					orderby (!Path.GetFileName(f).Equals("dlc.rpf", StringComparison.OrdinalIgnoreCase)) ? 1 : 0
					select f).ThenBy((string f) => f, StringComparer.OrdinalIgnoreCase)
				select (f: f, "")).ToList();
			if (list2.Count == 0)
			{
				ctx.L($"dlclist #{i} {text4}: архивов нет");
			}
			else
			{
				list.Add((i, text4, list2));
			}
		}
		int unregistered = 0;
		Parallel.ForEach(list, new ParallelOptions
		{
			MaxDegreeOfParallelism = Degree,
			CancellationToken = ct
		}, ((int Order, string Pack, List<(string Disk, string Start)> Archives) job) =>
		{
			using (BackgroundWork.LowerThread())
			{
				long num = 0L;
				HashSet<string> mounts = null;
				bool flag2 = true;
				try
				{
					foreach (var item3 in job.Archives)
					{
						string item = item3.Disk;
						string item2 = item3.Start;
						string text6 = Rel(ctx.Root, item);
						string stamp = StampOf(item);
						RpfTree tree = new RpfTree(item);
						try
						{
							if (flag2)
							{
								flag2 = false;
								RpfToc toc = tree.Archive(item2);
								string text7 = ((toc == null) ? null : RpfReader.ReadText(tree.Handle, toc, "content.xml"));
								mounts = ((text7 == null) ? null : PackMounts(text7, (string efm) => (toc != null) ? RpfReader.ReadText(tree.Handle, toc, efm) : null));
							}
							string text8 = ((item2.Length == 0) ? "" : (item2 + "/"));
							foreach (var (text9, _, rpfItem) in tree.Walk(null, item2))
							{
								if (!rpfItem.IsArchive && ctx.Wanted(rpfItem.Name))
								{
									string text10;
									if (text8.Length <= 0 || !text9.StartsWith(text8, StringComparison.OrdinalIgnoreCase))
									{
										text10 = text9;
									}
									else
									{
										string text11 = text9;
										int length2 = text8.Length;
										text10 = text11.Substring(length2, text11.Length - length2);
									}
									string inPack = text10;
									if (!Mounted(mounts, inPack))
									{
										Interlocked.Increment(ref unregistered);
									}
									else
									{
										ctx.Candidates.Add(Source(rpfItem, text6, text9, VegLayer.Dlc, job.Pack, RankOf(VegLayer.Dlc, job.Order, num++), stamp));
									}
								}
							}
							foreach (string error in tree.Errors)
							{
								ctx.L(text6 + ": " + error);
							}
						}
						finally
						{
							if (tree != null)
							{
								((IDisposable)tree).Dispose();
							}
						}
					}
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					ctx.L($"пак {job.Pack}: не прочитан ({ex.Message})");
				}
				finally
				{
					step();
				}
			}
		});
		if (unregistered > 0)
		{
			ctx.L($"паки: {unregistered} файлов растительности в непрописанных архивах (игра их не видит)");
		}
		Dictionary<string, int> dictionary = list.ToDictionary(((int Order, string Pack, List<(string Disk, string Start)> Archives) j) => j.Pack, ((int Order, string Pack, List<(string Disk, string Start)> Archives) j) => j.Order, StringComparer.OrdinalIgnoreCase);
		foreach (var patch in ctx.Patches)
		{
			if (dictionary.TryGetValue(patch.Pack, out var value2))
			{
				VegLayer layer = VegLayer.DlcPatch;
				ctx.Candidates.Add(Source(patch.Item, patch.Archive, patch.Inner, layer, patch.Pack, RankOf(layer, value2, patch.Seq), patch.Stamp));
			}
		}
	}

	private static bool Mounted(HashSet<string>? mounts, string inPack)
	{
		if (mounts == null)
		{
			return true;
		}
		foreach (string item in ArchivePrefixes(inPack))
		{
			if (mounts.Contains(item))
			{
				return true;
			}
		}
		foreach (string mount in mounts)
		{
			if (mount.StartsWith("dir:", StringComparison.Ordinal))
			{
				string text = mount;
				if (inPack.StartsWith(text.Substring(4, text.Length - 4), StringComparison.OrdinalIgnoreCase) && ArchivePrefixes(inPack).Any())
				{
					return true;
				}
			}
		}
		return false;
	}

	public static HashSet<string> PackMounts(string contentXml, Func<string, string?>? readText = null)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		XDocument xDocument;
		try
		{
			xDocument = XDocument.Parse(contentXml);
		}
		catch
		{
			return hashSet;
		}
		foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			string text = item.Element("fileType")?.Value?.Trim() ?? "";
			string text2 = PackPath(item.Element("filename")?.Value);
			if (text2 == null)
			{
				continue;
			}
			string text3 = (item.Element("filename")?.Value ?? "").Trim();
			if (text.Equals("RPF_FILE", StringComparison.OrdinalIgnoreCase))
			{
				if (!text3.StartsWith("platform:", StringComparison.OrdinalIgnoreCase))
				{
					hashSet.Add(text2);
				}
			}
			else
			{
				if (!text.Equals("EXTRA_FOLDER_MOUNT_DATA", StringComparison.OrdinalIgnoreCase) || readText == null)
				{
					continue;
				}
				string text4;
				try
				{
					text4 = readText(text2);
				}
				catch
				{
					text4 = null;
				}
				if (text4 == null)
				{
					continue;
				}
				try
				{
					foreach (XElement item2 in XDocument.Parse(text4).Descendants("Item"))
					{
						string text5 = PackPath(item2.Element("path")?.Value);
						if (text5 != null)
						{
							hashSet.Add("dir:" + text5.TrimEnd('/') + "/");
						}
					}
				}
				catch
				{
				}
			}
		}
		return hashSet;
		static string? PackPath(string? value)
		{
			string text6 = (value ?? "").Trim().Replace("\\", "/");
			int num = text6.IndexOf(":/", StringComparison.Ordinal);
			if (num < 0)
			{
				return null;
			}
			string text7 = text6;
			int num2 = num + 2;
			return text7.Substring(num2, text7.Length - num2).TrimStart('/').Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase)
				.ToLowerInvariant();
		}
	}

	public static List<string> ParseDlcList(string xml)
	{
		return (from m in Regex.Matches(xml ?? "", "<Item>\\s*(platform|dlcpacks):[\\\\/]+(?:dlcPacks[\\\\/]+)?([^\\\\/<]+)[\\\\/]*\\s*</Item>", RegexOptions.IgnoreCase)
			select (m.Groups[1].Value.Equals("platform", StringComparison.OrdinalIgnoreCase) ? "platform:" : "") + m.Groups[2].Value.Trim().ToLowerInvariant()).ToList();
	}

	public static List<string> ParseOverlays(string contentXml)
	{
		List<string> list = new List<string>();
		XDocument xDocument;
		try
		{
			xDocument = XDocument.Parse(contentXml);
		}
		catch
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			if (!string.Equals(item.Element("fileType")?.Value?.Trim(), "RPF_FILE", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text = Rel(item.Element("filename")?.Value);
			if (text != null)
			{
				hashSet2.Add(text);
				if (!string.Equals(item.Element("disabled")?.Attribute("value")?.Value, "true", StringComparison.OrdinalIgnoreCase) && hashSet.Add(text))
				{
					list.Add(text);
				}
			}
		}
		foreach (XElement item2 in xDocument.Root?.Element("contentChangeSets")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			foreach (XElement item3 in item2.Element("filesToEnable")?.Elements("Item") ?? Enumerable.Empty<XElement>())
			{
				string text2 = Rel(item3.Value);
				if (text2 != null && hashSet2.Contains(text2) && hashSet.Add(text2))
				{
					list.Add(text2);
				}
			}
		}
		return list;
		static string? Rel(string? value)
		{
			string text3 = (value ?? "").Trim().Replace('\\', '/');
			if (!text3.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			string text4 = text3;
			int length = "update:/".Length;
			return text4.Substring(length, text4.Length - length).TrimStart('/').Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase)
				.ToLowerInvariant();
		}
	}

	private static string Rel(string root, string full)
	{
		return Path.GetRelativePath(root, full).Replace('\\', '/');
	}

	private static IEnumerable<string> SafeFiles(string dir, string pattern, SearchOption option)
	{
		try
		{
			return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern, option).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private static IEnumerable<string> SafeDirs(string dir)
	{
		try
		{
			return Directory.GetDirectories(dir).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToArray();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}
}
