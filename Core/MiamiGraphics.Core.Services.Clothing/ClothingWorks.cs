using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Services.Vegetation.Dlc;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingWorks
{
	public const string MergedRpfName = "miami_clothing.rpf";

	public const string ArmSkinFile = "arm_skin.png";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static readonly Regex BaseLetterRx = new Regex("^(.*_diff_\\d+_)([a-z])((?:_[a-z]+)?\\.ytd)$", RegexOptions.IgnoreCase);

	private static readonly Regex YddNameRx = new Regex("^([a-z]+(?:_[a-z]+)*)_(\\d{3})(_[ur])?\\.ydd$", RegexOptions.IgnoreCase);

	public const string LateRpfName = "miami_clothing_late.rpf";

	public const long HeavyBytes = 41943040L;

	private static readonly Lazy<HashSet<string>> LatePatched = new Lazy<HashSet<string>>(() =>
	{
		Assembly assembly = typeof(ClothingWorks).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith("late_patched.txt", StringComparison.OrdinalIgnoreCase));
		using StreamReader streamReader = new StreamReader(assembly.GetManifestResourceStream(name));
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string text;
		while ((text = streamReader.ReadLine()) != null)
		{
			if (text.Length > 0 && text[0] != '#')
			{
				hashSet.Add(text.Trim());
			}
		}
		return hashSet;
	});

	public static string Root => RootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "clothing_works");

	internal static string RootOverride { get; set; }

	public static string ObjectSwapsDir => Path.Combine(Path.GetDirectoryName(Root), "clothing_objects");

	public static string WorkDir(string id)
	{
		return Path.Combine(Root, Sanitize(id));
	}

	public static DateTime ContentStamp(ClothingWork w)
	{
		string path = WorkDir(w.Id);
		DateTime dateTime = ((w.ColoursAt > w.CreatedAt) ? w.ColoursAt : w.CreatedAt);
		foreach (string item in w.Textures.Select((ClothingWorkTexture t) => t.File).Append("model.ydd"))
		{
			string path2 = Path.Combine(path, item);
			if (File.Exists(path2))
			{
				DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(path2);
				if (lastWriteTimeUtc > dateTime)
				{
					dateTime = lastWriteTimeUtc;
				}
			}
		}
		return dateTime;
	}

	public static IEnumerable<ClothingWorkTexture> ShownTextures(ClothingWork w)
	{
		Dictionary<string, string> m = w.ColourMap;
		if (m == null || m.Count <= 0)
		{
			return w.Textures;
		}
		return w.Textures.Where((ClothingWorkTexture t) => m.ContainsValue(t.TargetLetter));
	}

	internal static JsonElement WorksJsonForCore(IEnumerable<ClothingWork> works)
	{
		return JsonSerializer.SerializeToElement(works.ToList(), new JsonSerializerOptions(Json)
		{
			DefaultIgnoreCondition = JsonIgnoreCondition.Never
		});
	}

	public static List<ClothingWork> List()
	{
		List<ClothingWork> list = new List<ClothingWork>();
		if (!Directory.Exists(Root))
		{
			return list;
		}
		string[] directories = Directory.GetDirectories(Root);
		for (int i = 0; i < directories.Length; i++)
		{
			ClothingWork clothingWork = Load(Path.GetFileName(directories[i]));
			if (clothingWork != null)
			{
				list.Add(clothingWork);
			}
		}
		return list.OrderByDescending((ClothingWork w) => w.UpdatedAt).ToList();
	}

	public static ClothingWork Load(string id)
	{
		string path = Path.Combine(WorkDir(id), "work.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<ClothingWork>(File.ReadAllText(path), Json);
		}
		catch
		{
			return null;
		}
	}

	public static void Save(ClothingWork w)
	{
		w.UpdatedAt = DateTime.UtcNow;
		if (w.CreatedAt == default(DateTime))
		{
			w.CreatedAt = w.UpdatedAt;
		}
		string text = WorkDir(w.Id);
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "work.json.tmp");
		File.WriteAllText(text2, JsonSerializer.Serialize(w, Json));
		File.Move(text2, Path.Combine(text, "work.json"), overwrite: true);
	}

	public static void Delete(string id)
	{
		string path = WorkDir(id);
		if (Directory.Exists(path))
		{
			Directory.Delete(path, recursive: true);
		}
	}

	public static string NewId()
	{
		return DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
	}

	public static ClothingWork CreateFromImport(ClothingTarget target, ImportedClothing src, string name, string sourceLabel)
	{
		ClothingWork clothingWork = new ClothingWork
		{
			Id = NewId(),
			Name = (string.IsNullOrWhiteSpace(name) ? target.Title : name),
			Target = target,
			Source = "import",
			SourceLabel = sourceLabel,
			FillAllLetters = true
		};
		string text = WorkDir(clothingWork.Id);
		Directory.CreateDirectory(text);
		if (src.YddBytes != null)
		{
			File.WriteAllBytes(Path.Combine(text, "model.ydd"), src.YddBytes);
			clothingWork.HasModel = true;
		}
		List<string> list = (from t in TargetTextures(target)
			select t.Letter).ToList();
		int num = 0;
		foreach (KeyValuePair<string, (string, byte[])> texture in src.Textures)
		{
			string text2 = "tex_" + texture.Key + ".ytd";
			File.WriteAllBytes(Path.Combine(text, text2), texture.Value.Item2);
			if (num < list.Count)
			{
				clothingWork.Textures.Add(new ClothingWorkTexture
				{
					TargetLetter = list[num],
					File = text2
				});
			}
			num++;
		}
		Save(clothingWork);
		return clothingWork;
	}

	public static Dictionary<string, Dictionary<string, byte[]>> CollectFiles(IEnumerable<ClothingWork> works)
	{
		Dictionary<string, Dictionary<string, byte[]>> dictionary = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (ClothingWork item in from w in works
			where w.Installed && w.Target != null
			orderby w.UpdatedAt
			select w)
		{
			string dir = WorkDir(item.Id);
			if (!dictionary.TryGetValue(item.Target.Folder, out var value))
			{
				value = (dictionary[item.Target.Folder] = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
			}
			string path = Path.Combine(dir, "model.ydd");
			if (item.HasModel && File.Exists(path))
			{
				byte[] value2 = File.ReadAllBytes(path);
				value[item.Target.Ydd] = value2;
				foreach (string item2 in item.Target.Alts ?? new List<string>())
				{
					value[item2] = value2;
				}
			}
			List<ClothingWorkTexture> textures = item.Textures;
			List<ClothingWorkTexture> list;
			if (textures == null || textures.Count <= 0)
			{
				List<ClothingTargetTexture> textures2 = item.Target.Textures;
				if (textures2 == null || textures2.Count <= 0)
				{
					list = LooseTextures(dir);
					goto IL_017e;
				}
			}
			list = item.Textures;
			goto IL_017e;
			IL_017e:
			List<ClothingWorkTexture> source = list;
			Dictionary<string, byte[]> own = source.Where((ClothingWorkTexture t) => File.Exists(Path.Combine(dir, t.File))).ToDictionary((ClothingWorkTexture t) => t.TargetLetter, (ClothingWorkTexture t) => File.ReadAllBytes(Path.Combine(dir, t.File)), StringComparer.OrdinalIgnoreCase);
			if (own.Count == 0)
			{
				continue;
			}
			List<ClothingTargetTexture> list2 = TargetTextures(item.Target);
			Dictionary<string, string> colourMap = item.ColourMap;
			if (colourMap != null && colourMap.Count > 0)
			{
				byte[] array = (item.HasModel ? (from g in colourMap.Values.Where((string v) => v != null && own.ContainsKey(v)).GroupBy((string v) => v, StringComparer.OrdinalIgnoreCase)
					orderby g.Count() descending
					select own[g.Key]).FirstOrDefault() : null);
				foreach (ClothingTargetTexture item3 in list2)
				{
					if (colourMap.TryGetValue(item3.Letter, out var value3) && value3 != null && own.TryGetValue(value3, out var value4))
					{
						value[item3.File] = value4;
					}
					else if (array != null)
					{
						value[item3.File] = array;
					}
				}
				if (array != null)
				{
					foreach (string item4 in BaseLetterFiles(item.Target))
					{
						value.TryAdd(item4, array);
					}
				}
				AddVariants(dictionary, item, dir);
				continue;
			}
			List<byte[]> list3 = (from t in source
				where own.ContainsKey(t.TargetLetter)
				select own[t.TargetLetter]).ToList();
			int num = 0;
			foreach (ClothingTargetTexture item5 in list2)
			{
				if (own.TryGetValue(item5.Letter, out var value5))
				{
					value[item5.File] = value5;
				}
				else if (item.FillAllLetters)
				{
					value[item5.File] = list3[num++ % list3.Count];
				}
			}
			if (!item.FillAllLetters || !item.HasModel)
			{
				continue;
			}
			foreach (string item6 in BaseLetterFiles(item.Target))
			{
				value.TryAdd(item6, list3[num++ % list3.Count]);
			}
		}
		AddObjectSwaps(dictionary);
		return dictionary;
	}

	internal static IEnumerable<string> BaseLetterFiles(ClothingTarget target)
	{
		if (target == null || target.Id >= 2000)
		{
			yield break;
		}
		List<ClothingTargetTexture> textures = target.Textures;
		if (textures == null || textures.Count <= 0)
		{
			yield break;
		}
		ClothingTargetTexture first = target.Textures.Where((ClothingTargetTexture t) =>
		{
			string letter = t.Letter;
			return letter != null && letter.Length == 1;
		}).OrderBy((ClothingTargetTexture t) => t.Letter, StringComparer.Ordinal).FirstOrDefault();
		if (first == null || first.Letter[0] <= 'a')
		{
			yield break;
		}
		Match m = BaseLetterRx.Match(first.File ?? "");
		if (m.Success && !(m.Groups[2].Value != first.Letter))
		{
			for (char c = 'a'; c < first.Letter[0]; c = (char)(c + 1))
			{
				yield return m.Groups[1].Value + c + m.Groups[3].Value;
			}
		}
	}

	internal static List<ClothingTargetTexture> TargetTextures(ClothingTarget target)
	{
		List<ClothingTargetTexture> list = target?.Textures;
		if (list != null && list.Count > 0)
		{
			return list;
		}
		List<ClothingTargetTexture> list2 = new List<ClothingTargetTexture>();
		if (target == null || target.Id >= 2000)
		{
			return list2;
		}
		Match match = YddNameRx.Match(target.Ydd ?? "");
		if (!match.Success)
		{
			return list2;
		}
		string text = match.Groups[3].Value.ToLowerInvariant();
		string text2;
		if (text == "_u")
		{
			text2 = "_uni";
		}
		else
		{
			text2 = ((!(text == "_r")) ? "" : "_whi");
		}
		string value = text2;
		for (char c = 'a'; c <= 'z'; c = (char)(c + 1))
		{
			list2.Add(new ClothingTargetTexture
			{
				Letter = c.ToString(),
				File = $"{match.Groups[1].Value}_diff_{match.Groups[2].Value}_{c}{value}.ytd"
			});
		}
		return list2;
	}

	public static List<ClothingWorkTexture> LooseTextures(string dir)
	{
		if (Directory.Exists(dir))
		{
			return (from t in Directory.GetFiles(dir, "tex_*.ytd").Select(Path.GetFileName).Select((string f) =>
				{
					ClothingWorkTexture clothingWorkTexture = new ClothingWorkTexture();
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(f);
					clothingWorkTexture.TargetLetter = fileNameWithoutExtension.Substring(4, fileNameWithoutExtension.Length - 4).ToLowerInvariant();
					clothingWorkTexture.File = f;
					return clothingWorkTexture;
				})
				where t.TargetLetter.Length > 0
				select t).OrderBy((ClothingWorkTexture t) => t.TargetLetter, StringComparer.Ordinal).ToList();
		}
		return new List<ClothingWorkTexture>();
	}

	private static void AddVariants(Dictionary<string, Dictionary<string, byte[]>> folders, ClothingWork w, string dir)
	{
		List<ClothingWorkVariant> variants = w.Variants;
		if (variants == null || variants.Count <= 0)
		{
			return;
		}
		Dictionary<string, string> colourMap = w.ColourMap;
		if (colourMap == null || colourMap.Count <= 0)
		{
			return;
		}
		string key = (from g in colourMap.Values.GroupBy((string v) => v, StringComparer.OrdinalIgnoreCase)
			orderby g.Count() descending
			select g).First().Key;
		foreach (ClothingWorkVariant variant in w.Variants)
		{
			if (variant?.Target == null || variant.Target.Id <= 0 || string.IsNullOrEmpty(variant.Dir))
			{
				continue;
			}
			string text = Path.Combine(dir, variant.Dir);
			if (!Directory.Exists(text))
			{
				continue;
			}
			Dictionary<string, byte[]> dictionary = Directory.GetFiles(text, "tex_*.ytd").ToDictionary((string f) =>
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(f);
				return fileNameWithoutExtension.Substring(4, fileNameWithoutExtension.Length - 4);
			}, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);
			if (dictionary.Count == 0)
			{
				continue;
			}
			if (!folders.TryGetValue(variant.Target.Folder, out var value))
			{
				value = (folders[variant.Target.Folder] = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
			}
			string path = Path.Combine(text, "model.ydd");
			if (File.Exists(path))
			{
				byte[] value2 = File.ReadAllBytes(path);
				value[variant.Target.Ydd] = value2;
				foreach (string item in variant.Target.Alts ?? new List<string>())
				{
					value[item] = value2;
				}
			}
			byte[] array = dictionary.Values.First();
			foreach (ClothingTargetTexture texture in variant.Target.Textures)
			{
				string key2;
				if (variant.ByLetter)
				{
					key2 = texture.Letter;
				}
				else
				{
					key2 = ((colourMap.TryGetValue(texture.Letter, out var value3) && value3 != null) ? value3 : key);
				}
				value[texture.File] = (dictionary.TryGetValue(key2, out var value4) ? value4 : array);
			}
		}
	}

	private static void AddObjectSwaps(Dictionary<string, Dictionary<string, byte[]>> folders)
	{
		if (Directory.Exists(ObjectSwapsDir))
		{
			Dictionary<string, byte[]> dictionary = (from f in Directory.GetFiles(ObjectSwapsDir)
				where f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ycd", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
				select f).ToDictionary(Path.GetFileName, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);
			if (dictionary.Count > 0)
			{
				folders["miami_objects"] = dictionary;
			}
		}
	}

	public static bool IsLatePatched(string folder, string file)
	{
		return LatePatched.Value.Contains(folder + "/" + file);
	}

	public static (byte[] Early, byte[] Late) BuildRpfs(IEnumerable<ClothingWork> works, out ClothingSlim.Stats slim)
	{
		Dictionary<string, Dictionary<string, byte[]>> dictionary = CollectFiles(works);
		slim = ClothingSlim.SlimAll(dictionary);
		Dictionary<string, Dictionary<string, byte[]>> dictionary2 = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Dictionary<string, byte[]>> dictionary3 = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, Dictionary<string, byte[]>> item in dictionary)
		{
			item.Deconstruct(out var key, out var value);
			string text = key;
			foreach (KeyValuePair<string, byte[]> item2 in value)
			{
				item2.Deconstruct(out key, out var value2);
				string text2 = key;
				byte[] value3 = value2;
				Dictionary<string, Dictionary<string, byte[]>> dictionary4 = (IsLatePatched(text, text2) ? dictionary3 : dictionary2);
				if (!dictionary4.TryGetValue(text, out var value4))
				{
					value4 = (dictionary4[text] = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
				}
				value4[text2] = value3;
			}
		}
		return (Early: PackFolders(dictionary2), Late: PackFolders(dictionary3));
	}

	public static byte[] BuildRpf(IEnumerable<ClothingWork> works)
	{
		Dictionary<string, Dictionary<string, byte[]>> folders = CollectFiles(works);
		ClothingSlim.SlimAll(folders);
		return PackFolders(folders);
	}

	private static byte[] PackFolders(Dictionary<string, Dictionary<string, byte[]>> folders)
	{
		List<Rpf7Entry> list = folders.Where((KeyValuePair<string, Dictionary<string, byte[]>> kv) => !string.IsNullOrWhiteSpace(kv.Key)).SelectMany((KeyValuePair<string, Dictionary<string, byte[]>> kv) => from f in kv.Value.Where((KeyValuePair<string, byte[]> f) =>
			{
				byte[] value = f.Value;
				return value != null && value.Length > 0;
			})
			select Rpf7Entry.FromBytes(kv.Key + "/" + f.Key, f.Value)).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_clothing_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			Rpf7Writer.Write(text, list, null, default, shareIdentical: true);
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static byte[] TexturePng(byte[] ytdBytes)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		return GunSkinTextures.ToPng(PickDiffuse(ytdFile.TextureDict) ?? throw new InvalidOperationException("в ytd нет текстур"));
	}

	public static byte[] ReplaceTexture(byte[] ytdBytes, byte[] png)
	{
		using (MagickImage magickImage = new MagickImage(png))
		{
			png = magickImage.ToByteArray(MagickFormat.Png32);
		}
		(byte[] Bgra, int Width, int Height) tuple = GunSkinTextures.PngToBgra(png);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture texture = PickDiffuse(ytdFile.TextureDict) ?? throw new InvalidOperationException("в ytd нет текстур");
		texture.Width = (ushort)item2;
		texture.Height = (ushort)item3;
		texture.Depth = 1;
		texture.Stride = (ushort)(item2 * 4);
		texture.Format = TextureFormat.D3DFMT_A8R8G8B8;
		texture.Levels = 1;
		texture.Data = new TextureData
		{
			FullData = item
		};
		return ytdFile.Save();
	}

	public static (int W, int H) DiffuseSize(byte[] ytdBytes)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture texture = PickDiffuse(ytdFile.TextureDict) ?? throw new InvalidOperationException("в ytd нет текстур");
		return (W: texture.Width, H: texture.Height);
	}

	private static Texture PickDiffuse(TextureDictionary td)
	{
		Texture[] array = td?.Textures?.data_items;
		if (array == null || array.Length == 0)
		{
			return null;
		}
		return array.FirstOrDefault((Texture t) => t != null && t.Name?.Contains("diff", StringComparison.OrdinalIgnoreCase) == true) ?? array.OrderByDescending((Texture t) => t.Width * t.Height).First();
	}

	private static string Sanitize(string id)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			id = id.Replace(oldChar, '_');
		}
		return id.Replace("..", "_");
	}
}
