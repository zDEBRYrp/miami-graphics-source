using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaBase
{
	public sealed record GameOwnModel(string Model, string Archive, string? Ymap, IReadOnlyList<ArenaEntity> Entities);

	private readonly Dictionary<string, string> _files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, RpfFileEntry> _entries = new Dictionary<string, RpfFileEntry>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<uint, Archetype> _archetypes = new Dictionary<uint, Archetype>();

	private readonly Dictionary<uint, string> _names = new Dictionary<uint, string>();

	private readonly Dictionary<string, string> _txdParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private readonly List<ArenaMlo> _mlos = new List<ArenaMlo>();

	private readonly List<ArenaEntity> _outside = new List<ArenaEntity>();

	private readonly Dictionary<string, byte[]> _bytes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, byte[]> _overlay = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	private Dictionary<string, byte[]>? _plain;

	private readonly Dictionary<ArenaEntity, string> _entityYmap = new Dictionary<ArenaEntity, string>();

	public const string ArenaPlace = "arena";

	public const string PlaceFile = "place.txt";

	private static readonly HashSet<string> HospitalNeighbours = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "id1_33_firedept", "id1_33_id1_emissive_2", "id1_33_handy03", "id1_33_steps01", "id1_33_glue01", "id1_33_decal02" };

	public const string OutsideDir = "outside";

	private const string OutsidePrefix = "outside:";

	private Dictionary<string, JsonElement>? _vanillaDefs;

	private List<GameOwnModel>? _gameOwn;

	private Dictionary<string, string>? _sceneTex;

	private readonly HashSet<string> _sceneGame = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly object _sceneLock = new object();

	private readonly HashSet<string> _sceneBaseTex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private const string V4TexMark = "\u0001v4:";

	private readonly Dictionary<string, (string Pack, long Off, int Len, string Ext)> _sceneV4Tex = new Dictionary<string, (string, long, int, string)>(StringComparer.OrdinalIgnoreCase);

	public string RpfPath { get; }

	public IReadOnlyDictionary<string, string> Files => _files;

	public IReadOnlyDictionary<uint, Archetype> Archetypes => _archetypes;

	public IReadOnlyDictionary<uint, string> Names => _names;

	public IReadOnlyDictionary<string, string> TxdParents => _txdParents;

	public IReadOnlyList<ArenaMlo> Mlos => _mlos;

	public IReadOnlyList<ArenaEntity> Outside => _outside;

	public IReadOnlyCollection<string> OverlayNames => _overlay.Keys;

	public (global::System.Numerics.Vector3 center, float radius)[]? Bounds { get; private set; }

	public string Place { get; private set; } = "arena";

	public bool IsArena => Place == "arena";

	public string? VanillaDir { get; set; }

	public IReadOnlyList<GameOwnModel> GameOwn
	{
		get
		{
			if (_gameOwn != null)
			{
				return _gameOwn;
			}
			List<GameOwnModel> list = new List<GameOwnModel>();
			VanillaDef("");
			foreach (var (text2, jsonElement2) in _vanillaDefs ?? new Dictionary<string, JsonElement>())
			{
				if (!jsonElement2.TryGetProperty("overlay", out var value))
				{
					continue;
				}
				string text3 = value.GetString();
				if (text3 == null || text3.Length <= 0 || !jsonElement2.TryGetProperty("entities", out var value2))
				{
					continue;
				}
				List<ArenaEntity> list2 = new List<ArenaEntity>();
				foreach (JsonElement item in value2.EnumerateArray())
				{
					float[] array = F(item, "p");
					float[] array2 = F(item, "q");
					float[] array3 = F(item, "s");
					if (array.Length == 3 && array2.Length == 4 && array3.Length == 3)
					{
						list2.Add(new ArenaEntity
						{
							Archetype = text2.ToLowerInvariant(),
							ArchetypeHash = JenkHash.GenHash(text2.ToLowerInvariant()),
							Mlo = "exterior",
							Position = new global::System.Numerics.Vector3(array[0], array[1], array[2]),
							Orientation = new global::System.Numerics.Quaternion(array2[0], array2[1], array2[2], array2[3]),
							Scale = new global::System.Numerics.Vector3(array3[0], array3[1], array3[2])
						});
					}
				}
				string ymap = (jsonElement2.TryGetProperty("ymap", out var value3) ? value3.GetString() : null);
				if (list2.Count > 0)
				{
					list.Add(new GameOwnModel(text2, text3, ymap, list2));
				}
			}
			return _gameOwn = list;
			static float[] F(JsonElement e, string k)
			{
				if (!e.TryGetProperty(k, out var value4))
				{
					return Array.Empty<float>();
				}
				return (from x in value4.EnumerateArray()
					select x.GetSingle()).ToArray();
			}
		}
	}

	private ArenaBase(string rpfPath)
	{
		RpfPath = rpfPath;
	}

	public static ArenaBase Open(string dlcRpfPath, IReadOnlyDictionary<string, byte[]>? overlay = null, bool outsideSources = true)
	{
		ArenaBase arenaBase = new ArenaBase(Path.GetFullPath(dlcRpfPath));
		if (overlay != null)
		{
			foreach (KeyValuePair<string, byte[]> item in overlay)
			{
				arenaBase._overlay[item.Key] = item.Value;
			}
		}
		arenaBase.Index();
		string path = Path.Combine(Path.GetDirectoryName(arenaBase.RpfPath) ?? "", "place.txt");
		if (File.Exists(path))
		{
			string text = File.ReadAllText(path).Trim().ToLowerInvariant();
			if (text != null && text.Length > 0)
			{
				arenaBase.Place = text;
			}
		}
		string text2 = Path.Combine(Path.GetDirectoryName(arenaBase.RpfPath) ?? "", "vanilla");
		if (Directory.Exists(text2))
		{
			arenaBase.VanillaDir = text2;
		}
		string text3 = Path.Combine(Path.GetDirectoryName(arenaBase.RpfPath) ?? "", "outside");
		if (outsideSources && Directory.Exists(text3))
		{
			arenaBase.AddOutsideSources(text3);
		}
		return arenaBase;
	}

	public bool ExteriorVanillaIsOwn(string model)
	{
		switch (Place)
		{
		case "prison":
		case "army":
			return true;
		case "hospital":
			return model.StartsWith("id1_33_", StringComparison.OrdinalIgnoreCase) && !HospitalNeighbours.Contains(model);
		default:
			return false;
		}
	}

	private void AddOutsideSources(string dir)
	{
		foreach (string item in Directory.EnumerateFiles(dir))
		{
			string fileName = Path.GetFileName(item);
			if ((fileName.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".yft", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)) && !_files.ContainsKey(fileName) && !_overlay.ContainsKey(fileName))
			{
				_files[fileName] = "outside:" + Path.GetFullPath(item);
			}
		}
	}

	public static ArenaBase OpenFiles(string source, IReadOnlyDictionary<string, byte[]> files, IReadOnlyDictionary<string, byte[]>? overlay = null)
	{
		ArenaBase arenaBase = new ArenaBase(source)
		{
			_plain = new Dictionary<string, byte[]>(files, StringComparer.OrdinalIgnoreCase)
		};
		if (overlay != null)
		{
			foreach (KeyValuePair<string, byte[]> item in overlay)
			{
				arenaBase._overlay[item.Key] = item.Value;
			}
		}
		arenaBase.Index();
		return arenaBase;
	}

	public static ArenaBase OpenFolder(string dir, IReadOnlyDictionary<string, byte[]>? overlay = null)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
		{
			dictionary[Path.GetFileName(item)] = File.ReadAllBytes(item);
		}
		return OpenFiles(Path.GetFullPath(dir), dictionary, overlay);
	}

	public DrawableBase? LoadDrawable(string bareName)
	{
		byte[] array = Read(bareName + ".ydr");
		if (array != null)
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(array);
			return ydrFile.Drawable;
		}
		byte[] array2 = Read(bareName + ".yft");
		if (array2 != null)
		{
			YftFile yftFile = new YftFile();
			yftFile.Load(array2);
			return yftFile.Fragment?.Drawable;
		}
		return null;
	}

	public bool HasModel(string bareName)
	{
		if (!Has(bareName + ".ydr"))
		{
			return Has(bareName + ".yft");
		}
		return true;
	}

	public (string kind, byte[] bytes)? ReadVanilla(string name)
	{
		if (VanillaDir == null)
		{
			return null;
		}
		string[] array = new string[2] { "ydr", "yft" };
		foreach (string text in array)
		{
			string path = Path.Combine(VanillaDir, name + "." + text);
			if (File.Exists(path))
			{
				return (text, File.ReadAllBytes(path));
			}
		}
		return null;
	}

	public JsonElement? VanillaDef(string name)
	{
		if (VanillaDir == null)
		{
			return null;
		}
		if (_vanillaDefs == null)
		{
			string path = Path.Combine(VanillaDir, "vanilla.json");
			_vanillaDefs = (File.Exists(path) ? (JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(path)) ?? new Dictionary<string, JsonElement>()) : new Dictionary<string, JsonElement>());
			_vanillaDefs = new Dictionary<string, JsonElement>(_vanillaDefs, StringComparer.OrdinalIgnoreCase);
		}
		if (!_vanillaDefs.TryGetValue(name, out var value))
		{
			return null;
		}
		return value;
	}

	public string? GameOwnArchive(string fileName)
	{
		string bare = Path.GetFileNameWithoutExtension(fileName);
		return GameOwn.FirstOrDefault((GameOwnModel g) => g.Model.Equals(bare, StringComparison.OrdinalIgnoreCase))?.Archive;
	}

	public bool SceneTextureFromGame(string arch, string tex)
	{
		SceneTexture(arch, tex);
		lock (_sceneLock)
		{
			return _sceneGame.Contains(arch + "|" + tex);
		}
	}

	public bool SceneBaseUses(string tex)
	{
		SceneTexture("", tex);
		lock (_sceneLock)
		{
			return _sceneBaseTex.Contains(tex);
		}
	}

	public string? SceneTexture(string arch, string tex)
	{
		lock (_sceneLock)
		{
			if (_sceneTex == null)
			{
				_sceneTex = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				string text = Path.GetDirectoryName(RpfPath) ?? "";
				string path = Path.Combine(text, "scene.json");
				if (File.Exists(path))
				{
					try
					{
						using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
						JsonElement rootElement = jsonDocument.RootElement;
						if (rootElement.TryGetProperty("archetypes", out var value) && rootElement.TryGetProperty("textures", out var value2))
						{
							foreach (JsonProperty item in value.EnumerateObject())
							{
								if (!item.Value.TryGetProperty("meshes", out var value3))
								{
									continue;
								}
								foreach (JsonElement item2 in value3.EnumerateArray())
								{
									if (item.Value.TryGetProperty("src", out var value4) && value4.ValueKind == JsonValueKind.String && value4.GetString() == "base" && item2.TryGetProperty("tex", out var value5))
									{
										string text2 = value5.GetString();
										if (text2 != null)
										{
											_sceneBaseTex.Add(text2);
										}
									}
									if (!item2.TryGetProperty("tex", out var value6))
									{
										continue;
									}
									string text3 = value6.GetString();
									if (text3 == null || !item2.TryGetProperty("key", out var value7))
									{
										continue;
									}
									string text4 = value7.GetString();
									if (text4 == null || !value2.TryGetProperty(text4, out var value8))
									{
										continue;
									}
									string? text6;
									if (value8.TryGetProperty("file", out var value9))
									{
										string text5 = value9.GetString();
										if (text5 != null)
										{
											text6 = Path.Combine(text, text5);
											goto IL_01ed;
										}
									}
									text6 = V4TexRef(rootElement, value8, text, text4);
									goto IL_01ed;
									IL_01ed:
									string text7 = text6;
									if (text7 != null)
									{
										_sceneTex.TryAdd(item.Name + "|" + text3, text7);
										if (item2.TryGetProperty("where", out var value10) && value10.ValueKind == JsonValueKind.String && value10.GetString() == "vanilla")
										{
											_sceneGame.Add(item.Name + "|" + text3);
										}
									}
								}
							}
						}
					}
					catch
					{
					}
				}
			}
			if (!_sceneTex.TryGetValue(arch + "|" + tex, out string value11))
			{
				return null;
			}
			if (value11.StartsWith("\u0001v4:", StringComparison.Ordinal))
			{
				string text8 = value11;
				int length = "\u0001v4:".Length;
				return V4TexFile(text8.Substring(length, text8.Length - length));
			}
			return File.Exists(value11) ? value11 : null;
		}
	}

	private string? V4TexRef(JsonElement root, JsonElement te, string dir, string key)
	{
		try
		{
			if (!root.TryGetProperty("packs", out var value) || !value.TryGetProperty("tex", out var value2))
			{
				return null;
			}
			string text = (te.TryGetProperty("k", out var value3) ? value3.GetString() : null);
			JsonElement value5 = default;
			bool flag = text == "dds" && te.TryGetProperty("dds", out var value4) && value4.ValueKind == JsonValueKind.Object && value4.TryGetProperty("f", out value5);
			if (flag)
			{
				string text2 = value5.GetString();
				bool flag2 = ((text2 == "BC4" || text2 == "BC5") ? true : false);
				flag = flag2;
			}
			bool flag3 = flag && te.TryGetProperty("fb", out var value6) && value6.ValueKind == JsonValueKind.Array;
			if (!te.TryGetProperty(flag3 ? "fb" : "p", out var value7) || value7.ValueKind != JsonValueKind.Array || value7.GetArrayLength() < 3)
			{
				return null;
			}
			int @int = value7[0].GetInt32();
			if (@int >= 0 && @int < value2.GetArrayLength() && value2[@int].TryGetProperty("file", out var value8))
			{
				string text3 = value8.GetString();
				if (text3 != null)
				{
					string text2;
					if (flag3)
					{
						text2 = ".webp";
					}
					else
					{
						string text4;
						if (text == "dds")
						{
							text4 = ".dds";
						}
						else
						{
							text4 = ((!(text == "png")) ? ".webp" : ".png");
						}
						text2 = text4;
					}
					string item = text2;
					_sceneV4Tex[key] = (Path.Combine(dir, text3.Replace('/', Path.DirectorySeparatorChar)), value7[1].GetInt64(), value7[2].GetInt32(), item);
					return "\u0001v4:" + key;
				}
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	private string? V4TexFile(string key)
	{
		if (!_sceneV4Tex.TryGetValue(key, out (string, long, int, string) value))
		{
			return null;
		}
		try
		{
			string text = Path.Combine(Path.GetDirectoryName(RpfPath) ?? "", "v4tex");
			string text2 = string.Concat(key.Select((char c) => (!Enumerable.Contains(Path.GetInvalidFileNameChars(), c)) ? c : '_'));
			string text3 = Path.Combine(text, text2 + value.Item4);
			if (File.Exists(text3) && new FileInfo(text3).Length == value.Item3)
			{
				return text3;
			}
			Directory.CreateDirectory(text);
			byte[] array = new byte[value.Item3];
			using (FileStream fileStream = new FileStream(value.Item1, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				fileStream.Seek(value.Item2, SeekOrigin.Begin);
				fileStream.ReadExactly(array);
			}
			string text4 = text3 + ".tmp";
			File.WriteAllBytes(text4, array);
			File.Move(text4, text3, overwrite: true);
			return text3;
		}
		catch
		{
			return null;
		}
	}

	public string NameOf(uint hash)
	{
		if (!_names.TryGetValue(hash, out string value))
		{
			return $"0x{hash:X8}";
		}
		return value;
	}

	public bool Has(string fileName)
	{
		if (!_files.ContainsKey(fileName))
		{
			return _overlay.ContainsKey(fileName);
		}
		return true;
	}

	public bool IsOutsideSource(string fileName)
	{
		if (!_overlay.ContainsKey(fileName) && _files.TryGetValue(fileName, out string value))
		{
			return value.StartsWith("outside:", StringComparison.Ordinal);
		}
		return false;
	}

	public Dictionary<string, byte[]> Read(IEnumerable<string> fileNames)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (string item in fileNames.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			byte[] value3;
			string value4;
			if (_overlay.TryGetValue(item, out byte[] value))
			{
				dictionary[item] = value;
			}
			else if (_plain != null)
			{
				if (_plain.TryGetValue(item, out byte[] value2))
				{
					dictionary[item] = value2;
				}
			}
			else if (_bytes.TryGetValue(item, out value3))
			{
				dictionary[item] = value3;
			}
			else if (_files.TryGetValue(item, out value4) && value4.StartsWith("outside:", StringComparison.Ordinal))
			{
				string text = value4;
				int length = "outside:".Length;
				if (File.Exists(text.Substring(length, text.Length - length)))
				{
					Dictionary<string, byte[]> bytes = _bytes;
					text = value4;
					length = "outside:".Length;
					byte[] value5 = (bytes[item] = File.ReadAllBytes(text.Substring(length, text.Length - length)));
					dictionary[item] = value5;
				}
			}
			else if (_files.ContainsKey(item))
			{
				list.Add(item);
			}
		}
		if (list.Count > 0)
		{
			Dictionary<string, byte[]> dictionary2 = PatchCustomizationSupport.ExtractManyFromArchive(RpfPath, list.Select((string n) => _files[n]));
			foreach (string item2 in list)
			{
				if (dictionary2.TryGetValue(_files[item2], out var value6))
				{
					_bytes[item2] = value6;
					dictionary[item2] = value6;
				}
			}
		}
		return dictionary;
	}

	public byte[]? Read(string fileName)
	{
		if (!Read(new string[1] { fileName }).TryGetValue(fileName, out byte[] value))
		{
			return null;
		}
		return value;
	}

	public YdrFile? LoadYdr(string bareName)
	{
		byte[] array = Read(bareName + ".ydr");
		if (array == null)
		{
			return null;
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(array);
		return ydrFile;
	}

	public YtdFile? LoadYtd(string bareName)
	{
		byte[] array = Read(bareName + ".ytd");
		if (array == null)
		{
			return null;
		}
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(array);
		return ytdFile;
	}

	public YmapFile? LoadYmap(string fileName)
	{
		if (_overlay.TryGetValue(fileName, out byte[] value))
		{
			YmapFile ymapFile = new YmapFile();
			ymapFile.Load(value);
			return ymapFile;
		}
		if (_plain != null)
		{
			if (!_plain.TryGetValue(fileName, out byte[] value2))
			{
				return null;
			}
			YmapFile ymapFile2 = new YmapFile();
			ymapFile2.Load(value2);
			return ymapFile2;
		}
		if (!_entries.TryGetValue(fileName, out RpfFileEntry value3))
		{
			return null;
		}
		YmapFile ymapFile3 = new YmapFile();
		ymapFile3.Load(value3.File.ExtractFile(value3), value3);
		return ymapFile3;
	}

	public List<string> TxdChain(string? txd)
	{
		List<string> list = new List<string>();
		string text = txd;
		while (!string.IsNullOrEmpty(text) && !list.Contains(text, StringComparer.OrdinalIgnoreCase))
		{
			list.Add(text);
			text = (_txdParents.TryGetValue(text, out string value) ? value : null);
		}
		return list;
	}

	private void Index()
	{
		if (_plain != null)
		{
			foreach (string key2 in _plain.Keys)
			{
				_files[key2] = key2;
				string text = Path.GetFileNameWithoutExtension(key2).ToLowerInvariant();
				_names[JenkHash.GenHash(text)] = text;
				JenkIndex.Ensure(text);
			}
		}
		else
		{
			RpfFile rpfFile = new RpfFile(RpfPath, Path.GetFileName(RpfPath));
			rpfFile.ScanStructure((string _) =>
			{
			}, (string _) =>
			{
			});
			foreach (RpfFile f in All(rpfFile))
			{
				foreach (RpfFileEntry item3 in from x in (f.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
					where x.File == f
					select x)
				{
					string value = string.Join("/", item3.Path.Replace('\\', '/').Split('/').Skip(1));
					_files[item3.Name] = value;
					_entries[item3.Name] = item3;
					string text2 = Path.GetFileNameWithoutExtension(item3.Name).ToLowerInvariant();
					_names[JenkHash.GenHash(text2)] = text2;
					JenkIndex.Ensure(text2);
				}
			}
		}
		foreach (string key3 in _overlay.Keys)
		{
			string text3 = Path.GetFileNameWithoutExtension(key3).ToLowerInvariant();
			_names[JenkHash.GenHash(text3)] = text3;
			JenkIndex.Ensure(text3);
		}
		Dictionary<uint, (global::System.Numerics.Vector3, global::System.Numerics.Quaternion)> dictionary = new Dictionary<uint, (global::System.Numerics.Vector3, global::System.Numerics.Quaternion)>();
		if (_plain != null && _plain.TryGetValue("entities.json", out byte[] value2))
		{
			ReadEntitiesJson(value2, dictionary);
		}
		List<byte[]> list = new List<byte[]>();
		if (_plain != null && _plain.TryGetValue("gtxd.meta", out byte[] value3))
		{
			list.Add(value3);
		}
		RpfFileEntry value5;
		if (_overlay.TryGetValue("gtxd.meta", out byte[] value4))
		{
			list.Add(value4);
		}
		else if (_plain == null && _entries.TryGetValue("gtxd.meta", out value5))
		{
			list.Add(value5.File.ExtractFile(value5));
		}
		foreach (byte[] item4 in list)
		{
			try
			{
				foreach (XElement item5 in from x in XDocument.Parse(Encoding.UTF8.GetString(item4).TrimStart('\ufeff')).Descendants()
					where x.Name.LocalName.Equals("item", StringComparison.OrdinalIgnoreCase)
					select x)
				{
					string text4 = El(item5, "parent")?.Value?.Trim();
					string text5 = El(item5, "child")?.Value?.Trim();
					if (!string.IsNullOrEmpty(text4) && !string.IsNullOrEmpty(text5))
					{
						_txdParents[text5] = text4;
						string[] array = new string[2] { text5, text4 };
						for (int num = 0; num < array.Length; num++)
						{
							string text6 = array[num].ToLowerInvariant();
							_names.TryAdd(JenkHash.GenHash(text6), text6);
							JenkIndex.Ensure(text6);
						}
					}
				}
			}
			catch
			{
			}
		}
		List<MloArchetype> list2 = new List<MloArchetype>();
		List<YtypFile> list3 = new List<YtypFile>();
		if (_plain != null)
		{
			foreach (KeyValuePair<string, byte[]> item6 in _plain.Where((KeyValuePair<string, byte[]> kv) => kv.Key.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase) && !_overlay.ContainsKey(kv.Key)))
			{
				try
				{
					list3.Add(Named(item6.Key, item6.Value));
				}
				catch
				{
				}
			}
		}
		else
		{
			foreach (RpfFileEntry item7 in _entries.Values.Where((RpfFileEntry e) => e.Name.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase) && !_overlay.ContainsKey(e.Name)))
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(item7.File.ExtractFile(item7), item7);
				list3.Add(ytypFile);
			}
		}
		foreach (KeyValuePair<string, byte[]> item8 in _overlay.Where((KeyValuePair<string, byte[]> kv) => kv.Key.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			try
			{
				list3.Add(Named(item8.Key, item8.Value));
			}
			catch
			{
			}
		}
		Dictionary<uint, MloArchetype> dictionary2 = new Dictionary<uint, MloArchetype>();
		foreach (YtypFile item9 in list3)
		{
			Archetype[] array2 = item9.AllArchetypes ?? Array.Empty<Archetype>();
			foreach (Archetype archetype in array2)
			{
				_archetypes[archetype.Hash] = archetype;
				uint hash = archetype._BaseArchetypeDef.name.Hash;
				if (hash != 0 && hash != (uint)archetype.Hash)
				{
					_archetypes.TryAdd(hash, archetype);
				}
				if (archetype is MloArchetype mloArchetype)
				{
					dictionary2[mloArchetype.Hash] = mloArchetype;
				}
			}
		}
		list2.AddRange(dictionary2.Values);
		foreach (Archetype value8 in _archetypes.Values)
		{
			if (!_names.ContainsKey(value8.Hash) && !string.IsNullOrEmpty(value8.Name) && !value8.Name.StartsWith("hash_", StringComparison.OrdinalIgnoreCase) && !value8.Name.All(char.IsDigit))
			{
				_names[value8.Hash] = value8.Name.ToLowerInvariant();
			}
		}
		List<(YmapFile, bool)> list4 = new List<(YmapFile, bool)>();
		if (_plain != null)
		{
			foreach (KeyValuePair<string, byte[]> item10 in _plain.Where((KeyValuePair<string, byte[]> kv) => kv.Key.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && !_overlay.ContainsKey(kv.Key)))
			{
				YmapFile ymapFile = new YmapFile();
				try
				{
					ymapFile.Load(item10.Value);
				}
				catch
				{
					continue;
				}
				list4.Add((ymapFile, false));
			}
		}
		else
		{
			foreach (RpfFileEntry item11 in _entries.Values.Where((RpfFileEntry e) => e.Name.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && !_overlay.ContainsKey(e.Name)))
			{
				YmapFile ymapFile2 = new YmapFile();
				try
				{
					ymapFile2.Load(item11.File.ExtractFile(item11), item11);
				}
				catch
				{
					continue;
				}
				list4.Add((ymapFile2, false));
			}
		}
		foreach (KeyValuePair<string, byte[]> item12 in _overlay.Where((KeyValuePair<string, byte[]> kv) => kv.Key.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)))
		{
			YmapFile ymapFile3 = new YmapFile();
			try
			{
				ymapFile3.Load(item12.Value);
			}
			catch
			{
				continue;
			}
			list4.Add((ymapFile3, true));
		}
		foreach (var item13 in list4)
		{
			YmapFile item = item13.Item1;
			bool item2 = item13.Item2;
			YmapEntityDef[] array3 = item.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef ymapEntityDef in array3)
			{
				CEntityDef cEntityDef = ymapEntityDef._CEntityDef;
				if (item2 && !InBounds(new global::System.Numerics.Vector3(cEntityDef.position.X, cEntityDef.position.Y, cEntityDef.position.Z)))
				{
					continue;
				}
				if (ymapEntityDef.MloInstance == null)
				{
					rage__eLodType lodLevel = cEntityDef.lodLevel;
					if ((lodLevel == rage__eLodType.LODTYPES_DEPTH_HD || lodLevel == rage__eLodType.LODTYPES_DEPTH_ORPHANHD) ? true : false)
					{
						_outside.Add(Outdoor(cEntityDef));
					}
				}
				else
				{
					CEntityDef cEntityDef2 = ymapEntityDef._CEntityDef;
					dictionary[cEntityDef2.archetypeName.Hash] = (new global::System.Numerics.Vector3(cEntityDef2.position.X, cEntityDef2.position.Y, cEntityDef2.position.Z), new global::System.Numerics.Quaternion(cEntityDef2.rotation.X, cEntityDef2.rotation.Y, cEntityDef2.rotation.Z, cEntityDef2.rotation.W));
				}
			}
		}
		foreach (MloArchetype item14 in list2.OrderBy((MloArchetype m) => NameOf(m.Hash), StringComparer.OrdinalIgnoreCase))
		{
			if (_plain != null && !dictionary.ContainsKey(item14.Hash))
			{
				continue;
			}
			global::System.Numerics.Vector3 position;
			global::System.Numerics.Quaternion orientation;
			if (dictionary.TryGetValue(item14.Hash, out var value6))
			{
				(position, orientation) = value6;
			}
			else
			{
				global::System.Numerics.Vector3 zero = global::System.Numerics.Vector3.Zero;
				global::System.Numerics.Quaternion identity = global::System.Numerics.Quaternion.Identity;
				orientation = identity;
				position = zero;
			}
			ArenaMlo mlo = new ArenaMlo
			{
				Name = NameOf(item14.Hash),
				Position = position,
				Orientation = orientation,
				Placed = dictionary.ContainsKey(item14.Hash)
			};
			Dictionary<int, string> dictionary3 = new Dictionary<int, string>();
			MCMloRoomDef[] array4 = item14.rooms ?? Array.Empty<MCMloRoomDef>();
			foreach (MCMloRoomDef mCMloRoomDef in array4)
			{
				mlo.Rooms.Add(new ArenaRoom
				{
					Name = mCMloRoomDef.RoomName,
					Min = new global::System.Numerics.Vector3(mCMloRoomDef.BBMin.X, mCMloRoomDef.BBMin.Y, mCMloRoomDef.BBMin.Z),
					Max = new global::System.Numerics.Vector3(mCMloRoomDef.BBMax.X, mCMloRoomDef.BBMax.Y, mCMloRoomDef.BBMax.Z),
					Flags = mCMloRoomDef._Data.flags,
					ExteriorDepth = mCMloRoomDef._Data.exteriorVisibiltyDepth
				});
				uint[] array5 = mCMloRoomDef.AttachedObjects ?? Array.Empty<uint>();
				foreach (uint key in array5)
				{
					dictionary3[(int)key] = mCMloRoomDef.RoomName;
				}
			}
			int ytypEnts = item14.entities?.Length ?? 0;
			for (int num3 = 0; num3 < ytypEnts; num3++)
			{
				mlo.Entities.Add(MakeEntity(mlo, item14.entities[num3]._Data, dictionary3.TryGetValue(num3, out var value7) ? value7 : "", null));
			}
			MCMloPortalDef[] array6 = item14.portals ?? Array.Empty<MCMloPortalDef>();
			foreach (MCMloPortalDef mCMloPortalDef in array6)
			{
				CMloPortalDef data = mCMloPortalDef._Data;
				mlo.Portals.Add(new ArenaPortal
				{
					RoomFrom = (int)data.roomFrom,
					RoomTo = (int)data.roomTo,
					Flags = data.flags,
					MirrorPriority = data.mirrorPriority,
					Opacity = data.opacity,
					AudioOcclusion = data.audioOcclusion,
					Corners = (mCMloPortalDef.Corners ?? Array.Empty<SharpDX.Vector4>()).Select((SharpDX.Vector4 c) => new global::System.Numerics.Vector3(c.X, c.Y, c.Z)).ToArray(),
					Attached = (from i in mCMloPortalDef.AttachedObjects ?? Array.Empty<uint>()
						where i < ytypEnts
						select mlo.Entities[(int)i]).ToList()
				});
			}
			MCMloEntitySet[] array7 = item14.entitySets ?? Array.Empty<MCMloEntitySet>();
			foreach (MCMloEntitySet mCMloEntitySet in array7)
			{
				for (int num4 = 0; num4 < (mCMloEntitySet.Entities?.Length ?? 0); num4++)
				{
					int num5 = ((mCMloEntitySet.Locations != null && num4 < mCMloEntitySet.Locations.Length) ? ((int)mCMloEntitySet.Locations[num4]) : (-1));
					string room = ((num5 >= 0 && item14.rooms != null && num5 < item14.rooms.Length) ? item14.rooms[num5].RoomName : "");
					mlo.Entities.Add(MakeEntity(mlo, mCMloEntitySet.Entities[num4]._Data, room, mCMloEntitySet._Data.name.ToString()));
				}
			}
			_mlos.Add(mlo);
		}
		static XElement? El(XElement e, string n)
		{
			return e.Elements().FirstOrDefault((XElement x) => x.Name.LocalName.Equals(n, StringComparison.OrdinalIgnoreCase));
		}
		static YtypFile Named(string name, byte[] bytes)
		{
			YtypFile ytypFile2 = new YtypFile();
			ytypFile2.Load(bytes);
			ytypFile2.Name = name;
			if (ytypFile2.RpfFileEntry != null)
			{
				ytypFile2.RpfFileEntry.Name = name;
				ytypFile2.RpfFileEntry.NameLower = name.ToLowerInvariant();
			}
			return ytypFile2;
		}
	}

	private bool InBounds(global::System.Numerics.Vector3 p)
	{
		if (Bounds == null)
		{
			return true;
		}
		(global::System.Numerics.Vector3, float)[] bounds = Bounds;
		for (int i = 0; i < bounds.Length; i++)
		{
			var (value, num) = bounds[i];
			if (global::System.Numerics.Vector3.DistanceSquared(value, p) <= num * num)
			{
				return true;
			}
		}
		return false;
	}

	public string? EntityYmap(ArenaEntity e)
	{
		if (!_entityYmap.TryGetValue(e, out string value))
		{
			return null;
		}
		return value;
	}

	private void ReadEntitiesJson(byte[] json, Dictionary<uint, (global::System.Numerics.Vector3 pos, global::System.Numerics.Quaternion ori)> placed)
	{
		using (JsonDocument jsonDocument = JsonDocument.Parse(json))
		{
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.TryGetProperty("bounds", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				Bounds = (from b in value.EnumerateArray()
					select (V(b.GetProperty("c")), b.GetProperty("r").GetSingle())).ToArray();
			}
			if (rootElement.TryGetProperty("entities", out var value2))
			{
				foreach (JsonElement item in value2.EnumerateArray())
				{
					string text = (item.TryGetProperty("ymap", out var value3) ? value3.GetString() : null);
					if (text == null || !_overlay.ContainsKey(text))
					{
						string text2 = item.GetProperty("a").GetString().ToLowerInvariant();
						uint num = JenkHash.GenHash(text2);
						_names[num] = text2;
						JenkIndex.Ensure(text2);
						global::System.Numerics.Quaternion quaternion = Q(item.GetProperty("q"));
						if (quaternion != global::System.Numerics.Quaternion.Identity)
						{
							quaternion = global::System.Numerics.Quaternion.Inverse(quaternion);
						}
						global::System.Numerics.Vector3 scale = (item.TryGetProperty("s", out var value4) ? V(value4) : global::System.Numerics.Vector3.One);
						ArenaEntity arenaEntity = new ArenaEntity
						{
							ArchetypeHash = num,
							Archetype = text2,
							Room = "exterior",
							Mlo = "exterior",
							Position = V(item.GetProperty("p")),
							Orientation = global::System.Numerics.Quaternion.Normalize(quaternion),
							Scale = scale,
							Tint = (item.TryGetProperty("tint", out var value5) ? value5.GetUInt32() : 0u),
							Flags = (item.TryGetProperty("flags", out var value6) ? value6.GetUInt32() : 0u)
						};
						_outside.Add(arenaEntity);
						if (text != null)
						{
							_entityYmap[arenaEntity] = text;
						}
					}
				}
			}
			if (!rootElement.TryGetProperty("mlos", out var value7))
			{
				return;
			}
			foreach (JsonElement item2 in value7.EnumerateArray())
			{
				string text3 = item2.GetProperty("a").GetString().ToLowerInvariant();
				uint key = JenkHash.GenHash(text3);
				_names[key] = text3;
				placed[key] = (V(item2.GetProperty("p")), Q(item2.GetProperty("q")));
			}
		}
		static global::System.Numerics.Quaternion Q(JsonElement a)
		{
			return new global::System.Numerics.Quaternion(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle(), a[3].GetSingle());
		}
		static global::System.Numerics.Vector3 V(JsonElement a)
		{
			return new global::System.Numerics.Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
		}
	}

	public ArenaEntity Outdoor(CEntityDef d)
	{
		global::System.Numerics.Quaternion quaternion = new global::System.Numerics.Quaternion(d.rotation.X, d.rotation.Y, d.rotation.Z, d.rotation.W);
		if (quaternion != global::System.Numerics.Quaternion.Identity)
		{
			quaternion = global::System.Numerics.Quaternion.Inverse(quaternion);
		}
		return new ArenaEntity
		{
			ArchetypeHash = d.archetypeName.Hash,
			Archetype = NameOf(d.archetypeName.Hash),
			Room = "exterior",
			Mlo = "exterior",
			Position = new global::System.Numerics.Vector3(d.position.X, d.position.Y, d.position.Z),
			Orientation = global::System.Numerics.Quaternion.Normalize(quaternion),
			Scale = new global::System.Numerics.Vector3(d.scaleXY, d.scaleXY, d.scaleZ),
			Tint = d.tintValue,
			Flags = d.flags
		};
	}

	private ArenaEntity MakeEntity(ArenaMlo mlo, CEntityDef d, string room, string? entitySet)
	{
		global::System.Numerics.Quaternion quaternion = new global::System.Numerics.Quaternion(d.rotation.X, d.rotation.Y, d.rotation.Z, d.rotation.W);
		if (quaternion != global::System.Numerics.Quaternion.Identity)
		{
			quaternion = global::System.Numerics.Quaternion.Inverse(quaternion);
		}
		global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(d.position.X, d.position.Y, d.position.Z);
		return new ArenaEntity
		{
			ArchetypeHash = d.archetypeName.Hash,
			Archetype = NameOf(d.archetypeName.Hash),
			Room = room,
			Mlo = mlo.Name,
			EntitySet = entitySet,
			Position = mlo.Position + global::System.Numerics.Vector3.Transform(value, mlo.Orientation),
			Orientation = global::System.Numerics.Quaternion.Normalize(mlo.Orientation * quaternion),
			Scale = new global::System.Numerics.Vector3(d.scaleXY, d.scaleXY, d.scaleZ),
			Tint = d.tintValue,
			Flags = d.flags
		};
	}

	private static IEnumerable<RpfFile> All(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(All));
	}
}
