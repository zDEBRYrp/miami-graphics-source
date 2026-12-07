using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Services.Arena;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingLodMerge
{
	public readonly record struct RebakeResult(byte[]? Copy, bool Baked, bool Failed, string Note);

	private sealed class Ctx
	{
		private readonly string _coreDir;

		private MappingLodBaker.LodIndex? _ix;

		private readonly Dictionary<string, YtdFile?> _ytds = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);

		private readonly Dictionary<string, TexData> _merged = new Dictionary<string, TexData>(StringComparer.Ordinal);

		public Ctx(string coreDir)
		{
			_coreDir = coreDir;
		}

		public Texture? VanillaTex(string yddStem, string tn)
		{
			if (_ix == null)
			{
				_ix = MappingLodBaker.ReadIndex(_coreDir) ?? new MappingLodBaker.LodIndex();
			}
			foreach (string item in (from r in _ix.Lods
				where r.Ydd.Equals(yddStem, StringComparison.OrdinalIgnoreCase)
				select r.Txd).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (!_ytds.TryGetValue(item, out YtdFile value))
				{
					string path = Path.Combine(_coreDir, "lod", item + ".ytd");
					value = (_ytds[item] = (File.Exists(path) ? LoadYtd(File.ReadAllBytes(path)) : null));
				}
				if (value != null)
				{
					Texture texture = Textures(value).FirstOrDefault((Texture t) => t.Name.Equals(tn, StringComparison.OrdinalIgnoreCase));
					if (texture != null)
					{
						return texture;
					}
				}
			}
			return null;
		}

		public TexData Merged(Texture mine, Texture other, Texture vanilla)
		{
			string key = mine.Name + ":" + Sha(mine) + ":" + Sha(other);
			if (_merged.TryGetValue(key, out TexData value))
			{
				return value;
			}
			int w = Math.Max(mine.Width, other.Width);
			int h = Math.Max(mine.Height, other.Height);
			byte[] array = Fit(mine, w, h);
			byte[] array2 = Fit(other, w, h);
			byte[] array3 = Fit(vanilla, w, h);
			if (array == null || array2 == null || array3 == null)
			{
				return _merged[key] = TexData.Of(mine);
			}
			Texture texture = new Texture
			{
				Name = mine.Name,
				Format = mine.Format,
				Width = mine.Width,
				Height = mine.Height,
				Levels = mine.Levels
			};
			ArenaBuilder.Encode(texture, MergePixels(array, array2, array3, w, h), w, h);
			return _merged[key] = TexData.Of(texture);
		}

		private static string Sha(Texture t)
		{
			return Convert.ToHexString(SHA1.HashData(t.Data?.FullData ?? Array.Empty<byte>()));
		}
	}

	private sealed class TexData
	{
		private ushort _w;

		private ushort _h;

		private ushort _depth;

		private ushort _stride;

		private TextureFormat _format;

		private byte _levels;

		private TextureData? _data;

		public static TexData Of(Texture t)
		{
			return new TexData
			{
				_w = t.Width,
				_h = t.Height,
				_depth = t.Depth,
				_stride = t.Stride,
				_format = t.Format,
				_levels = t.Levels,
				_data = t.Data
			};
		}

		public bool Same(Texture t)
		{
			if (t.Width == _w && t.Height == _h && t.Format == _format)
			{
				return (t.Data?.FullData ?? Array.Empty<byte>()).AsSpan().SequenceEqual(_data?.FullData ?? Array.Empty<byte>());
			}
			return false;
		}

		public void ApplyTo(Texture t)
		{
			t.Width = _w;
			t.Height = _h;
			t.Depth = _depth;
			t.Stride = _stride;
			t.Format = _format;
			t.Levels = _levels;
			t.Data = new TextureData
			{
				FullData = (byte[])(_data?.FullData ?? Array.Empty<byte>()).Clone()
			};
		}
	}

	internal const float PixelFrom = 10f;

	private static readonly Regex LodNote = new Regex("^lod: (нет \\S+\\.ydd$|в \\S+\\.ydd нет 0x|\\S+ 0x[0-9A-Fa-f]{8} - нет (текстуры|палитры)|\\d+ граней|наклейка|своя модель)", RegexOptions.CultureInvariant);

	public static bool IsLodFileName(string name)
	{
		string extension = Path.GetExtension(name);
		if (!extension.Equals(".ydd", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".ytd", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		if (!fileNameWithoutExtension.Contains("lod", StringComparison.OrdinalIgnoreCase))
		{
			return fileNameWithoutExtension.EndsWith("_children", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static HashSet<string> Names(byte[] open)
	{
		HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("place.rpf", open) }, (string n) =>
		{
			names.Add(n);
			return false;
		});
		return names;
	}

	public static HashSet<string> NamesOf(string rpfPath)
	{
		HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ArenaReduxPack.CollectOverlayFiles(new string[1] { rpfPath }, (string n) =>
		{
			names.Add(n);
			return false;
		});
		return names;
	}

	public static bool HasEditedLods(byte[] open, string coreDir)
	{
		string lodDir = Path.Combine(coreDir, "lod");
		if (!Directory.Exists(lodDir))
		{
			return MappingLodBaker.HasBakedLods(open);
		}
		HashSet<string> hashSet = new HashSet<string>(from n in Names(open)
			where !n.Equals("lods.json", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(lodDir, n))
			select n, StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0)
		{
			return false;
		}
		foreach (var (path, array2) in ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("place.rpf", open) }, hashSet.Contains))
		{
			if (!array2.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(lodDir, path))))
			{
				return true;
			}
		}
		return false;
	}

	public static bool MayShare(IEnumerable<string> a, IEnumerable<string> b)
	{
		HashSet<string> hashSet = new HashSet<string>(a.Where(IsLodFileName), StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count > 0)
		{
			return b.Any(hashSet.Contains);
		}
		return false;
	}

	public static List<string> SharedLods(string coreDir, IEnumerable<string> mine, IEnumerable<string> other)
	{
		string lodDir = Path.Combine(coreDir, "lod");
		if (!Directory.Exists(lodDir))
		{
			return new List<string>();
		}
		HashSet<string> theirs = new HashSet<string>(other, StringComparer.OrdinalIgnoreCase);
		return mine.Where((string n) => IsLodFileName(n) && theirs.Contains(n) && File.Exists(Path.Combine(lodDir, n))).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	public static List<string> PlaceLodFiles(string coreDir)
	{
		MappingLodBaker.LodIndex lodIndex = MappingLodBaker.ReadIndex(coreDir);
		if (lodIndex == null || lodIndex.Lods.Count == 0 || lodIndex.Inst.Count > 0)
		{
			return new List<string>();
		}
		string path = Path.Combine(coreDir, "lod");
		HashSet<string> hashSet = new HashSet<string>(lodIndex.Parents.Values, StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (MappingLodBaker.LodRef lod in lodIndex.Lods)
		{
			(string, string)[] array = new (string, string)[2]
			{
				(lod.Ydd, ".ydd"),
				(lod.Txd, ".ytd")
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text, text2) = array[i];
				if (!string.IsNullOrEmpty(text) && !hashSet.Contains(text))
				{
					string text3 = text + text2;
					if (File.Exists(Path.Combine(path, text3)) && !list.Contains(text3, StringComparer.OrdinalIgnoreCase))
					{
						list.Add(text3);
					}
				}
			}
		}
		return list;
	}

	public static bool BakeFailed(IEnumerable<string> warnings)
	{
		return warnings.Any((string w) => w.StartsWith("lod:", StringComparison.Ordinal) && !LodNote.IsMatch(w));
	}

	public static RebakeResult RebakeCopy(byte[] open, string coreDir, Func<byte[], string, ArenaBuilder.Report, byte[]>? bake = null)
	{
		if (HasEditedLods(open, coreDir))
		{
			return new RebakeResult(null, Baked: true, Failed: false, "дальние модели в копии уже запечены - не перепекаем");
		}
		ArenaBuilder.Report report = new ArenaBuilder.Report();
		byte[] array = (bake ?? ((Func<byte[], string, ArenaBuilder.Report, byte[]>)((byte[] o, string c, ArenaBuilder.Report r) => MappingLodBaker.BakeArchive(o, c, r))))(open, coreDir, report);
		if (BakeFailed(report.Warnings))
		{
			return new RebakeResult(null, Baked: false, Failed: true, string.Join("; ", report.Warnings.Where((string w) => w.StartsWith("lod:", StringComparison.Ordinal)).Take(3)));
		}
		return new RebakeResult((array == open) ? null : array, Baked: true, Failed: false, $"копия перезапечена, дальних текстур {report.LodTextures}");
	}

	public static Dictionary<string, byte[]> MergeSharedLods(string coreDir, IReadOnlyDictionary<string, byte[]> mine, IReadOnlyDictionary<string, byte[]> other, Action<string>? log = null)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string path = Path.Combine(coreDir, "lod");
		Ctx ctx = new Ctx(coreDir);
		foreach (string name in SharedLods(coreDir, mine.Keys, other.Keys))
		{
			byte[] array = mine[name];
			byte[] value = other.First((KeyValuePair<string, byte[]> kv) => kv.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
			if (array.AsSpan().SequenceEqual(value))
			{
				continue;
			}
			byte[] vanilla = File.ReadAllBytes(Path.Combine(path, name));
			try
			{
				byte[] array2 = (name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) ? MergeYtd(array, value, vanilla, ctx) : MergeYdd(name, array, value, vanilla, ctx));
				if (array2 != null && !array2.AsSpan().SequenceEqual(array))
				{
					dictionary[name] = array2;
					log?.Invoke("lod merge: " + name + " - " + ((array2 == value) ? "чужой целиком" : "слит"));
				}
			}
			catch (Exception ex)
			{
				log?.Invoke("lod merge: " + name + " не слит - " + ex.Message);
			}
		}
		return dictionary;
	}

	public static byte[] MergeArchive(byte[] open, string coreDir, IReadOnlyList<(string id, byte[] open)> others, List<string>? merged = null, Action<string>? log = null)
	{
		HashSet<string> mine = Names(open);
		Dictionary<string, byte[]> current = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var other2 in others)
		{
			string item = other2.id;
			byte[] item2 = other2.open;
			List<string> list = SharedLods(coreDir, mine, Names(item2));
			if (list.Count == 0)
			{
				continue;
			}
			HashSet<string> hashSet2 = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
			Dictionary<string, byte[]> other = ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("other.rpf", item2) }, hashSet2.Contains);
			HashSet<string> hashSet3 = list.Where((string n) => !current.ContainsKey(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
			string key;
			byte[] value;
			if (hashSet3.Count > 0)
			{
				foreach (KeyValuePair<string, byte[]> item3 in ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("place.rpf", open) }, hashSet3.Contains))
				{
					item3.Deconstruct(out key, out value);
					string key2 = key;
					byte[] value2 = value;
					current[key2] = value2;
				}
			}
			Dictionary<string, byte[]> mine2 = list.Where(current.ContainsKey).ToDictionary((string n) => n, (string n) => current[n], StringComparer.OrdinalIgnoreCase);
			Dictionary<string, byte[]> dictionary = MergeSharedLods(coreDir, mine2, other, log);
			if (dictionary.Count == 0)
			{
				continue;
			}
			foreach (KeyValuePair<string, byte[]> item4 in dictionary)
			{
				item4.Deconstruct(out key, out value);
				string text = key;
				byte[] value3 = value;
				current[text] = value3;
				hashSet.Add(text);
			}
			merged?.Add(item);
		}
		if (hashSet.Count == 0)
		{
			return open;
		}
		return Replace(open, hashSet.ToDictionary((string n) => n, (string n) => current[n], StringComparer.OrdinalIgnoreCase));
	}

	private static byte[]? MergeYtd(byte[] mine, byte[] other, byte[] vanilla, Ctx ctx)
	{
		YtdFile ytdFile = LoadYtd(mine);
		YtdFile y = LoadYtd(other);
		Dictionary<string, Texture> dictionary = Textures(LoadYtd(vanilla)).GroupBy((Texture t) => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, Texture> g) => g.Key, (IGrouping<string, Texture> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Texture> dictionary2 = Textures(y).GroupBy((Texture t) => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, Texture> g) => g.Key, (IGrouping<string, Texture> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		bool flag = false;
		bool flag2 = false;
		foreach (Texture item in Textures(ytdFile))
		{
			Texture valueOrDefault = dictionary.GetValueOrDefault(item.Name);
			bool flag3 = Touched(item, valueOrDefault);
			flag |= flag3;
			if (dictionary2.TryGetValue(item.Name, out var value) && Touched(value, valueOrDefault))
			{
				TexData texData;
				if (flag3)
				{
					texData = ((valueOrDefault == null || SameData(item, value)) ? null : ctx.Merged(item, value, valueOrDefault));
				}
				else
				{
					texData = TexData.Of(value);
				}
				if (texData != null && !texData.Same(item))
				{
					texData.ApplyTo(item);
					flag2 = true;
				}
			}
		}
		if (!flag)
		{
			return other;
		}
		if (!flag2)
		{
			return null;
		}
		return ytdFile.Save();
	}

	private static byte[]? MergeYdd(string name, byte[] mine, byte[] other, byte[] vanilla, Ctx ctx)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(mine);
		YddFile yddFile2 = new YddFile();
		yddFile2.Load(other);
		YddFile yddFile3 = new YddFile();
		yddFile3.Load(vanilla);
		Dictionary<uint, List<Texture>> dictionary = Embedded(yddFile);
		Dictionary<uint, List<Texture>> dictionary2 = Embedded(yddFile2);
		Dictionary<uint, List<Texture>> vE = Embedded(yddFile3);
		string stem = Path.GetFileNameWithoutExtension(name);
		HashSet<uint> hashSet = Emptied(yddFile, yddFile3);
		HashSet<uint> hashSet2 = Emptied(yddFile2, yddFile3);
		hashSet2.ExceptWith(hashSet);
		HashSet<uint> hashSet3 = Split(yddFile2, yddFile3);
		hashSet3.ExceptWith(Split(yddFile, yddFile3));
		hashSet3.ExceptWith(hashSet2);
		bool flag = hashSet.Count > 0 || dictionary.Any((KeyValuePair<uint, List<Texture>> kv) => kv.Value.Any((Texture texture4) => Touched(texture4, Van(kv.Key, texture4.Name))));
		hashSet3.ExceptWith(hashSet);
		if (PerModelCopies(dictionary))
		{
			return null;
		}
		if (PerModelCopies(dictionary2))
		{
			if (flag)
			{
				if (hashSet2.Count != 0 || hashSet3.Count != 0)
				{
					return Embed(yddFile, new Dictionary<uint, List<Texture>>(), hashSet2, yddFile2, hashSet3);
				}
				return null;
			}
			return other;
		}
		Dictionary<string, TexData> dictionary3 = new Dictionary<string, TexData>(StringComparer.OrdinalIgnoreCase);
		Dictionary<uint, List<Texture>> add = new Dictionary<uint, List<Texture>>();
		uint key;
		List<Texture> value;
		foreach (KeyValuePair<uint, List<Texture>> item in dictionary2)
		{
			item.Deconstruct(out key, out value);
			uint h = key;
			foreach (Texture item2 in value)
			{
				Texture texture = Van(h, item2.Name);
				if (!Touched(item2, texture))
				{
					continue;
				}
				if (!dictionary3.TryGetValue(item2.Name, out var value2))
				{
					Texture texture2 = Any(dictionary, item2.Name);
					value2 = (dictionary3[item2.Name] = ((texture2 == null || !Touched(texture2, texture)) ? TexData.Of(item2) : ((texture == null || SameData(texture2, item2)) ? null : ctx.Merged(texture2, item2, texture))));
				}
				if (value2 == null)
				{
					continue;
				}
				Texture texture3 = In(dictionary, h, item2.Name);
				if (texture3 == null || !value2.Same(texture3))
				{
					Texture t = texture3 ?? item2;
					if (!value2.Same(t))
					{
						value2.ApplyTo(t);
					}
					Put(h, t);
				}
			}
		}
		if (dictionary3.Values.All((TexData f) => f == null) && hashSet2.Count == 0 && hashSet3.Count == 0)
		{
			return null;
		}
		if (!flag)
		{
			return other;
		}
		foreach (KeyValuePair<uint, List<Texture>> item3 in dictionary)
		{
			item3.Deconstruct(out key, out value);
			uint num = key;
			foreach (Texture item4 in value)
			{
				if (dictionary3.TryGetValue(item4.Name, out var value3) && value3 != null && !value3.Same(item4))
				{
					value3.ApplyTo(item4);
					Put(num, item4);
				}
				else if (hashSet3.Contains(num) && Touched(item4, Van(num, item4.Name)))
				{
					Put(num, item4);
				}
			}
		}
		if (add.Count != 0 || hashSet2.Count != 0 || hashSet3.Count != 0)
		{
			return Embed(yddFile, add, hashSet2, yddFile2, hashSet3);
		}
		return null;
		static Texture? Any(Dictionary<uint, List<Texture>> e, string tn)
		{
			return e.Values.SelectMany((List<Texture> x) => x).FirstOrDefault((Texture texture4) => texture4.Name.Equals(tn, StringComparison.OrdinalIgnoreCase));
		}
		static Texture? In(Dictionary<uint, List<Texture>> e, uint key2, string tn)
		{
			if (!e.TryGetValue(key2, out List<Texture> value4))
			{
				return null;
			}
			return value4.FirstOrDefault((Texture texture4) => texture4.Name.Equals(tn, StringComparison.OrdinalIgnoreCase));
		}
		void Put(uint key2, Texture item)
		{
			if (!add.TryGetValue(key2, out List<Texture> value4))
			{
				value4 = (add[key2] = new List<Texture>());
			}
			if (!value4.Contains(item))
			{
				value4.Add(item);
			}
		}
		Texture? Van(uint h2, string tn)
		{
			return In(vE, h2, tn) ?? Any(vE, tn) ?? ctx.VanillaTex(stem, tn);
		}
	}

	internal static HashSet<uint> Emptied(YddFile ydd, YddFile vanilla)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (var (num2, d) in ydd.Dict ?? new Dictionary<uint, Drawable>())
		{
			if (IsEmpty(d) && vanilla.Dict != null && vanilla.Dict.TryGetValue(num2, out var value) && !IsEmpty(value))
			{
				hashSet.Add(num2);
			}
		}
		return hashSet;
	}

	internal static HashSet<uint> Split(YddFile ydd, YddFile vanilla)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (var (num2, drawable2) in ydd.Dict ?? new Dictionary<uint, Drawable>())
		{
			if (vanilla.Dict != null && vanilla.Dict.TryGetValue(num2, out var value) && (drawable2?.ShaderGroup?.Shaders?.data_items?.Length).GetValueOrDefault() > (value?.ShaderGroup?.Shaders?.data_items?.Length).GetValueOrDefault())
			{
				hashSet.Add(num2);
			}
		}
		return hashSet;
	}

	internal static bool IsEmpty(DrawableBase? d)
	{
		List<DrawableGeometry> list = (from g in (d?.AllModels ?? Array.Empty<DrawableModel>()).Where((DrawableModel m) => m != null).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>())
			where g != null
			select g).ToList();
		if (list.Count > 0)
		{
			return list.All((DrawableGeometry g) =>
			{
				ushort[] array = g.IndexBuffer?.Indices;
				return array?.All((ushort i) => i == 0) ?? false;
			});
		}
		return false;
	}

	internal static byte[] EmptyModels(byte[] ydd, IReadOnlySet<uint> hashes)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(ydd);
		return Embed(yddFile, new Dictionary<uint, List<Texture>>(), hashes);
	}

	private static bool PerModelCopies(Dictionary<uint, List<Texture>> e)
	{
		return e.Values.SelectMany((List<Texture> l) => l).GroupBy((Texture t) => t.Name, StringComparer.OrdinalIgnoreCase).Any((IGrouping<string, Texture> g) => g.Skip(1).Any((Texture t) => !SameData(t, g.First())));
	}

	private static Dictionary<uint, List<Texture>> Embedded(YddFile y)
	{
		Dictionary<uint, List<Texture>> dictionary = new Dictionary<uint, List<Texture>>();
		foreach (var (key, drawable2) in y.Dict ?? new Dictionary<uint, Drawable>())
		{
			Texture[] array = drawable2?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
			if (array != null && array.Length > 0)
			{
				dictionary[key] = array.Where((Texture t) => t?.Name != null).ToList();
			}
		}
		return dictionary;
	}

	private static byte[] Embed(YddFile ydd, Dictionary<uint, List<Texture>> byHash, IReadOnlySet<uint>? empty = null, YddFile? from = null, IReadOnlySet<uint>? transplant = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_lod_merge_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YddXml.GetXml(ydd, text));
			int num = 0;
			if (from?.Dict != null && transplant != null && transplant.Count > 0)
			{
				string text2 = Path.Combine(text, "from");
				Directory.CreateDirectory(text2);
				XmlDocument xmlDocument2 = new XmlDocument();
				xmlDocument2.LoadXml(YddXml.GetXml(from, text2));
				Dictionary<uint, XmlElement> dictionary = xmlDocument.DocumentElement.SelectNodes("Item").Cast<XmlElement>().ToDictionary((XmlElement i) => XmlMeta.GetHash(i.SelectSingleNode("Name")?.InnerText ?? "").Hash, (XmlElement i) => i);
				foreach (XmlElement item in xmlDocument2.DocumentElement.SelectNodes("Item").Cast<XmlElement>().ToList())
				{
					uint hash = XmlMeta.GetHash(item.SelectSingleNode("Name")?.InnerText ?? "").Hash;
					if (!transplant.Contains(hash) || !dictionary.TryGetValue(hash, out var value) || !from.Dict.TryGetValue(hash, out var value2))
					{
						continue;
					}
					foreach (XmlElement item2 in item.SelectNodes("ShaderGroup/TextureDictionary/Item").Cast<XmlElement>().ToList())
					{
						string tn = item2.SelectSingleNode("Name")?.InnerText;
						Texture texture = value2.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture x) => string.Equals(x?.Name, tn, StringComparison.OrdinalIgnoreCase));
						if (texture != null && item2.SelectSingleNode("FileName") is XmlElement xmlElement)
						{
							string text3 = $"mgo_{hash:x8}_{texture.Name}.dds";
							File.WriteAllBytes(Path.Combine(text, text3), DDSIO.GetDDSFile(texture));
							xmlElement.InnerText = text3;
						}
					}
					xmlDocument.DocumentElement.ReplaceChild(xmlDocument.ImportNode(item, deep: true), value);
					num++;
				}
			}
			foreach (XmlElement item3 in xmlDocument.DocumentElement.SelectNodes("Item"))
			{
				string text4 = item3.SelectSingleNode("Name")?.InnerText;
				if (string.IsNullOrEmpty(text4))
				{
					continue;
				}
				uint hash2 = XmlMeta.GetHash(text4).Hash;
				if (empty != null && empty.Contains(hash2))
				{
					foreach (XmlElement item4 in item3.SelectNodes(".//Geometries/Item/IndexBuffer/Data").Cast<XmlElement>().ToList())
					{
						item4.InnerText = "0 0 0";
						num++;
					}
				}
				else
				{
					if (!byHash.TryGetValue(hash2, out List<Texture> value3) || !(item3.SelectSingleNode("ShaderGroup") is XmlElement xmlElement3))
					{
						continue;
					}
					XmlElement xmlElement4 = xmlElement3.SelectSingleNode("TextureDictionary") as XmlElement;
					if (xmlElement4 == null)
					{
						xmlElement4 = xmlDocument.CreateElement("TextureDictionary");
						xmlElement3.PrependChild(xmlElement4);
					}
					foreach (Texture item5 in value3)
					{
						foreach (XmlElement item6 in xmlElement4.SelectNodes("Item").Cast<XmlElement>().ToList())
						{
							if (string.Equals(item6.SelectSingleNode("Name")?.InnerText, item5.Name, StringComparison.OrdinalIgnoreCase))
							{
								xmlElement4.RemoveChild(item6);
							}
						}
						StringBuilder stringBuilder = new StringBuilder();
						item5.WriteXml(stringBuilder, 0, text);
						XmlElement xmlElement5 = xmlDocument.CreateElement("Item");
						xmlElement5.InnerXml = stringBuilder.ToString();
						xmlElement4.AppendChild(xmlElement5);
						num++;
					}
				}
			}
			if (num == 0)
			{
				throw new InvalidDataException("модели не нашлись");
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydd, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("ydd не собрался");
			}
			return data;
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	internal static byte[] MergePixels(byte[] mine, byte[] other, byte[] vanilla, int w, int h)
	{
		float[] array = Smooth(Diff(mine, vanilla, w, h), w, h);
		float[] array2 = Smooth(Diff(other, vanilla, w, h), w, h);
		byte[] array3 = (byte[])other.Clone();
		for (int i = 0; i < w * h; i++)
		{
			if (array[i] > 10f && array[i] * 2f >= array2[i])
			{
				Buffer.BlockCopy(mine, i * 4, array3, i * 4, 4);
			}
		}
		return array3;
	}

	private static float[] Diff(byte[] a, byte[] b, int w, int h)
	{
		float[] array = new float[w * h];
		for (int i = 0; i < array.Length; i++)
		{
			int num = i * 4;
			int num2 = 0;
			for (int j = 0; j < 4; j++)
			{
				num2 = Math.Max(num2, Math.Abs(a[num + j] - b[num + j]));
			}
			array[i] = num2;
		}
		return array;
	}

	private static float[] Smooth(float[] d, int w, int h)
	{
		float[] array = new float[d.Length];
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				float num = 0f;
				int num2 = 0;
				for (int k = -1; k <= 1; k++)
				{
					int num3 = i + k;
					if (num3 < 0 || num3 >= h)
					{
						continue;
					}
					for (int l = -1; l <= 1; l++)
					{
						int num4 = j + l;
						if (num4 >= 0 && num4 < w)
						{
							num += d[num3 * w + num4];
							num2++;
						}
					}
				}
				array[i * w + j] = num / (float)num2;
			}
		}
		return array;
	}

	private static byte[]? Fit(Texture t, int w, int h)
	{
		byte[] array = ArenaBuilder.Pixels(t);
		if (t.Width == w && t.Height == h)
		{
			return array;
		}
		if (t.Width == 0 || t.Height == 0 || w % t.Width != 0 || h % t.Height != 0 || w / t.Width != h / t.Height)
		{
			return null;
		}
		return ArenaBuilder.Upscale(array, t.Width, t.Height, w / t.Width);
	}

	private static bool Touched(Texture t, Texture? vanilla)
	{
		if (vanilla != null && t.Width == vanilla.Width && t.Height == vanilla.Height && t.Format == vanilla.Format)
		{
			return !SameData(t, vanilla);
		}
		return true;
	}

	private static bool SameData(Texture a, Texture b)
	{
		if (a.Width == b.Width && a.Height == b.Height && a.Format == b.Format)
		{
			return (a.Data?.FullData ?? Array.Empty<byte>()).AsSpan().SequenceEqual(b.Data?.FullData ?? Array.Empty<byte>());
		}
		return false;
	}

	private static YtdFile LoadYtd(byte[] bytes)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(bytes);
		return ytdFile;
	}

	private static IEnumerable<Texture> Textures(YtdFile y)
	{
		return (y.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()).Where((Texture t) => t?.Name != null);
	}

	private static byte[] Replace(byte[] open, IReadOnlyDictionary<string, byte[]> files)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_lod_merge_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			File.WriteAllBytes(text, open);
			int done = 0;
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text))
			{
				Walk(rageArchiveWrapper.Root);
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			if (done == 0)
			{
				return open;
			}
			return File.ReadAllBytes(text);
			void Walk(IArchiveDirectory dir)
			{
				IArchiveFile[] files2 = dir.GetFiles();
				foreach (IArchiveFile archiveFile in files2)
				{
					if (files.TryGetValue(archiveFile.Name, out byte[] value))
					{
						if (archiveFile is IArchiveResourceFile archiveResourceFile)
						{
							archiveResourceFile.Import(new MemoryStream(value));
						}
						else
						{
							if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile))
							{
								continue;
							}
							archiveBinaryFile.Import(new MemoryStream(value));
							archiveBinaryFile.IsEncrypted = false;
							archiveBinaryFile.UncompressedSize = (uint)value.Length;
						}
						done++;
					}
				}
				IArchiveDirectory[] directories = dir.GetDirectories();
				for (int i = 0; i < directories.Length; i++)
				{
					Walk(directories[i]);
				}
			}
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
