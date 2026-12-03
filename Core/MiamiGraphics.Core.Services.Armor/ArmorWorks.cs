using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Gunsmith;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorWorks
{
	public const int Version = 1;

	public const string ModeEach = "each";

	public const string ModeOne = "one";

	public const int DefaultGloss = 100;

	public const int MinGloss = 0;

	public const int MaxGloss = 200;

	public const int MaxLetters = 26;

	public const int MaxPngSide = 4096;

	private static readonly Regex IdRx = new Regex("^[0-9a-f]{12}$", RegexOptions.Compiled);

	public static readonly Regex EditFileRx = new Regex("^([a-z](\\.json|_base\\.png|_paint\\.gz)|img_[0-9a-f]{16,64}\\.(png|jpg|jpeg|webp))$", RegexOptions.Compiled);

	public static readonly Regex ShareFileRx = new Regex("^(work\\.json|[mf]/vest\\.ydd|[mf]/vest\\.glb|[mf]/letters/\\d{2}\\.png|charms/[0-9a-f]{16}\\.png)$", RegexOptions.Compiled);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public const int UvSplitVersion = 1;

	public static int MaxSlotLetters { get; } = ArmorSlots.All.Max((ArmorSlot s) => s.LetterCount);

	internal static JsonElement ToJson(ArmorWork w)
	{
		return JsonSerializer.SerializeToElement(w, Json);
	}

	internal static ArmorWork? FromJson(JsonElement e)
	{
		if (e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		return e.Deserialize<ArmorWork>(Json);
	}

	internal static void CopyInto(ArmorWork from, ArmorWork to)
	{
		to.Version = from.Version;
		to.Id = from.Id;
		to.Name = from.Name;
		to.CreatedAt = from.CreatedAt;
		to.UpdatedAt = from.UpdatedAt;
		to.Origin = from.Origin;
		to.SourceKey = from.SourceKey;
		to.Gloss = from.Gloss;
		to.Genders = from.Genders;
		to.PublishedId = from.PublishedId;
		to.InstalledHash = from.InstalledHash;
	}

	public static bool IsId(string? id)
	{
		if (id != null)
		{
			return IdRx.IsMatch(id);
		}
		return false;
	}

	public static string NewId()
	{
		return Guid.NewGuid().ToString("N").Substring(0, 12);
	}

	public static string WorksDir(string root)
	{
		return Path.Combine(root, "works");
	}

	public static string WorkDir(string root, string id)
	{
		if (!IsId(id))
		{
			throw new ArgumentException("id работы - 12 знаков 0-9a-f, а не «" + id + "»");
		}
		return Path.Combine(WorksDir(root), id);
	}

	public static string GenderDir(string root, string id, char g)
	{
		return Path.Combine(WorkDir(root, id), ArmorWorksPaths.CheckGender(g).ToString());
	}

	public static string YddPath(string root, string id, char g)
	{
		return Path.Combine(GenderDir(root, id, g), "vest.ydd");
	}

	public static string GlbPath(string root, string id, char g)
	{
		return Path.Combine(GenderDir(root, id, g), "vest.glb");
	}

	public static string LetterPath(string root, string id, char g, int index)
	{
		return Path.Combine(GenderDir(root, id, g), "letters", $"{index:00}.png");
	}

	public static string EditDir(string root, string id, char g)
	{
		return Path.Combine(GenderDir(root, id, g), "edit");
	}

	public static string BaseLetterPath(string root, string id, char g, int index)
	{
		return Path.Combine(GenderDir(root, id, g), "base", $"{index:00}.png");
	}

	public static string CoverPath(string root, string id)
	{
		return Path.Combine(WorkDir(root, id), "cover.webp");
	}

	public static string BuildDir(string root, string id)
	{
		return Path.Combine(WorkDir(root, id), "build");
	}

	private static string JsonPath(string root, string id)
	{
		return Path.Combine(WorkDir(root, id), "work.json");
	}

	public static string BuildPath(string root, string id, string server, string recipeHash)
	{
		return Path.Combine(BuildDir(root, id), server + "_" + recipeHash + ".rpf");
	}

	public static string BuildPath(string root, string id, string server, string recipeHash, ArmorType type)
	{
		if (type != ArmorType.Light)
		{
			return Path.Combine(BuildDir(root, id), $"{server}-{ArmorTypes.Key(type)}_{recipeHash}.rpf");
		}
		return BuildPath(root, id, server, recipeHash);
	}

	public static ArmorWork Create(string sourceKey, string? name, string? worksRoot = null)
	{
		string text = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string text2 = ArmorWorksPaths.SafeKey(sourceKey);
		if (text2 != sourceKey)
		{
			throw new ArgumentException("Ключ основы «" + sourceKey + "» не из armorEdOpen");
		}
		ArmorSourcePreview armorSourcePreview = ArmorSourceReader.LoadPreview(text2, text) ?? throw new FileNotFoundException($"Основа {text2} не открыта на этом ПК (нет sources\\{text2}\\source.json)");
		ArmorSourceBundle armorSourceBundle = ArmorSourceReader.LoadBundle(text2, text);
		string id = NewId();
		string text3 = WorkDir(text, id);
		Directory.CreateDirectory(text3);
		try
		{
			DateTime utcNow = DateTime.UtcNow;
			ArmorWork armorWork = new ArmorWork
			{
				Id = id,
				Name = (CleanName(name) ?? CleanName(armorSourcePreview.Title) ?? text2),
				CreatedAt = utcNow,
				UpdatedAt = utcNow,
				Origin = OriginOf(armorSourcePreview),
				SourceKey = text2
			};
			foreach (var (c2, armorGenderPreview2) in armorSourcePreview.Genders.OrderByDescending((KeyValuePair<char, ArmorGenderPreview> kv) => kv.Key))
			{
				if (!armorSourceBundle.Genders.TryGetValue(c2, out ArmorSourceGender value))
				{
					continue;
				}
				Directory.CreateDirectory(Path.Combine(GenderDir(text, id, c2), "letters"));
				PedBodyExporter.WriteAtomic(YddPath(text, id, c2), value.Ydd);
				File.Copy(Path.Combine(text, armorGenderPreview2.GlbRel), GlbPath(text, id, c2), overwrite: true);
				List<ArmorWorkLetter> list = new List<ArmorWorkLetter>();
				foreach (ArmorLetterPreview item in armorGenderPreview2.Letters.OrderBy((ArmorLetterPreview l) => l.Index).Take(26))
				{
					int count = list.Count;
					File.Copy(Path.Combine(text, item.DiffuseRel), LetterPath(text, id, c2, count), overwrite: true);
					list.Add(new ArmorWorkLetter
					{
						Index = count,
						Letter = PedTextureEncoder.LetterName(count),
						Swatch = item.Swatch
					});
				}
				if (list.Count != 0)
				{
					armorWork.Genders[c2.ToString()] = new ArmorWorkGender
					{
						Mode = (SameLetters(text, id, c2, list) ? "one" : "each"),
						One = 0,
						Folder = armorGenderPreview2.Folder,
						Drawable = armorGenderPreview2.Drawable,
						Letters = list
					};
				}
			}
			if (armorWork.Genders.Count == 0)
			{
				throw new InvalidDataException("В основе " + text2 + " нет жилета с цветами");
			}
			Save(armorWork, text, touch: false);
			return armorWork;
		}
		catch
		{
			TryDeleteDir(text3);
			throw;
		}
	}

	private static bool SameLetters(string root, string id, char g, IReadOnlyList<ArmorWorkLetter> letters)
	{
		if (letters.Count < 2)
		{
			return false;
		}
		byte[] array = File.ReadAllBytes(LetterPath(root, id, g, letters[0].Index));
		for (int i = 1; i < letters.Count; i++)
		{
			string text = LetterPath(root, id, g, letters[i].Index);
			if (new FileInfo(text).Length != array.Length || !File.ReadAllBytes(text).AsSpan().SequenceEqual(array))
			{
				return false;
			}
		}
		return true;
	}

	private static ArmorWorkOrigin OriginOf(ArmorSourcePreview pv)
	{
		string kind = pv.Kind.ToString().ToLowerInvariant();
		ArmorSourceKind kind2 = pv.Kind;
		string text;
		if (kind2 != ArmorSourceKind.Vanilla)
		{
			if (kind2 != ArmorSourceKind.Library || !pv.SourceKey.StartsWith("library-", StringComparison.Ordinal) || pv.SourceKey.LastIndexOf('-') <= "library-".Length)
			{
				goto IL_00c5;
			}
			string sourceKey = pv.SourceKey;
			int length = "library-".Length;
			text = sourceKey.Substring(length, pv.SourceKey.LastIndexOf('-') - length);
		}
		else
		{
			if (!pv.SourceKey.StartsWith("vanilla-", StringComparison.Ordinal))
			{
				goto IL_00c5;
			}
			string sourceKey2 = pv.SourceKey;
			int length = "vanilla-".Length;
			text = sourceKey2.Substring(length, sourceKey2.Length - length);
		}
		goto IL_00c7;
		IL_00c5:
		text = null;
		goto IL_00c7;
		IL_00c7:
		string id = text;
		return new ArmorWorkOrigin
		{
			Kind = kind,
			Id = id,
			Title = pv.Title
		};
	}

	public static ArmorWork? Load(string? id, string? worksRoot = null)
	{
		if (!IsId(id))
		{
			return null;
		}
		string path = JsonPath(worksRoot ?? ArmorWorksPaths.DefaultRoot, id);
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			ArmorWork armorWork = JsonSerializer.Deserialize<ArmorWork>(File.ReadAllBytes(path), Json);
			if (armorWork == null)
			{
				return null;
			}
			armorWork.Id = id;
			Normalize(armorWork);
			return armorWork;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public static void Save(ArmorWork w, string? worksRoot = null, bool touch = true)
	{
		string? root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		if (touch)
		{
			w.UpdatedAt = DateTime.UtcNow;
		}
		Normalize(w);
		Directory.CreateDirectory(WorkDir(root, w.Id));
		PedBodyExporter.WriteAtomic(JsonPath(root, w.Id), JsonSerializer.SerializeToUtf8Bytes(w, Json));
	}

	public static IReadOnlyList<ArmorWork> List(string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string path = WorksDir(root);
		if (!Directory.Exists(path))
		{
			return Array.Empty<ArmorWork>();
		}
		return (from d in Directory.EnumerateDirectories(path)
			select Load(Path.GetFileName(d), root) into w
			where w != null
			select (w) into w
			orderby w.UpdatedAt descending
			select w).ToList();
	}

	public static ArmorWork Duplicate(string id, string newName, string? worksRoot = null)
	{
		string text = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		ArmorWork armorWork = Load(id, text) ?? throw new FileNotFoundException("Нет работы " + id);
		string id2 = NewId();
		string text2 = WorkDir(text, id);
		string text3 = WorkDir(text, id2);
		try
		{
			foreach (string item in Directory.EnumerateFiles(text2, "*", SearchOption.AllDirectories))
			{
				string relativePath = Path.GetRelativePath(text2, item);
				if (!relativePath.StartsWith("build" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && !relativePath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
				{
					string text4 = Path.Combine(text3, relativePath);
					Directory.CreateDirectory(Path.GetDirectoryName(text4));
					File.Copy(item, text4, overwrite: true);
				}
			}
			DateTime utcNow = DateTime.UtcNow;
			string name = armorWork.Name;
			armorWork.Id = id2;
			armorWork.Name = CleanName(newName) ?? armorWork.Name;
			armorWork.CreatedAt = utcNow;
			armorWork.UpdatedAt = utcNow;
			armorWork.Origin = new ArmorWorkOrigin
			{
				Kind = "work",
				Id = id,
				Title = name
			};
			armorWork.PublishedId = null;
			armorWork.InstalledHash = null;
			Save(armorWork, text, touch: false);
			return armorWork;
		}
		catch
		{
			TryDeleteDir(text3);
			throw;
		}
	}

	public static void Delete(string id, string? worksRoot = null)
	{
		string path = WorkDir(worksRoot ?? ArmorWorksPaths.DefaultRoot, id);
		if (Directory.Exists(path))
		{
			Directory.Delete(path, recursive: true);
		}
	}

	public static string? CleanName(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return null;
		}
		string text = Regex.Replace(name.Trim(), "\\s+", " ");
		if (text.Length <= 60)
		{
			return text;
		}
		return text.Substring(0, 60).TrimEnd();
	}

	private static void Normalize(ArmorWork w)
	{
		w.Gloss = Math.Clamp(w.Gloss, 0, 200);
		ArmorWork armorWork = w;
		if (armorWork.Origin == null)
		{
			ArmorWorkOrigin armorWorkOrigin = (armorWork.Origin = new ArmorWorkOrigin());
		}
		armorWork = w;
		if (armorWork.Genders == null)
		{
			Dictionary<string, ArmorWorkGender> dictionary = (armorWork.Genders = new Dictionary<string, ArmorWorkGender>());
		}
		foreach (string item in w.Genders.Keys.ToList())
		{
			ArmorWorkGender g = w.Genders[item];
			bool flag = ((item == "m" || item == "f") ? true : false);
			if (!flag || g?.Letters == null || g.Letters.Count == 0)
			{
				w.Genders.Remove(item);
				continue;
			}
			g.Letters = (from l in g.Letters
				where l != null && l.Index >= 0 && l.Index < 100
				group l by l.Index into x
				select x.First() into l
				orderby l.Index
				select l).Take(26).ToList();
			foreach (ArmorWorkLetter letter in g.Letters)
			{
				if (string.IsNullOrEmpty(letter.Letter) || !Regex.IsMatch(letter.Letter, "^[a-z]$"))
				{
					letter.Letter = PedTextureEncoder.LetterName(Math.Min(letter.Index, 25));
				}
			}
			if (g.Mode != "one")
			{
				g.Mode = "each";
			}
			if (!g.Letters.Any((ArmorWorkLetter l) => l.Index == g.One))
			{
				g.One = ((g.Letters.Count > 0) ? g.Letters[0].Index : 0);
			}
			g.Charms = ArmorCharms.Clean(g.Charms);
		}
	}

	public static IReadOnlyList<ArmorWorkLetter> UsedLetters(ArmorWorkGender g)
	{
		if (!(g.Mode == "one"))
		{
			return g.Letters.Take(MaxSlotLetters).ToList();
		}
		return new ArmorWorkLetter[1] { OneLetter(g) };
	}

	public static ArmorWorkLetter OneLetter(ArmorWorkGender g)
	{
		return g.Letters.FirstOrDefault((ArmorWorkLetter l) => l.Index == g.One) ?? g.Letters.First();
	}

	public static ArmorWorkLetter LetterForSlot(ArmorWorkGender g, int slotLetter)
	{
		if (!(g.Mode == "one"))
		{
			return g.Letters[slotLetter % g.Letters.Count];
		}
		return OneLetter(g);
	}

	public static void SetLetterPng(ArmorWork w, char g, int index, byte[] png, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		ArmorWorkLetter armorWorkLetter = (w.Gender(g) ?? throw new ArgumentException($"У работы нет пола {g}")).Letters.FirstOrDefault((ArmorWorkLetter l) => l.Index == index) ?? throw new ArgumentException($"У работы нет цвета {index}");
		if (!PngSize(png).HasValue)
		{
			try
			{
				using MagickImage magickImage = new MagickImage(png);
				png = magickImage.ToByteArray(MagickFormat.Png32);
			}
			catch (MagickException)
			{
				throw new InvalidDataException("Картинка цвета - не картинка");
			}
		}
		(int, int) tuple = PngSize(png) ?? throw new InvalidDataException("Картинка цвета - не PNG");
		if (tuple.Item1 > 4096 || tuple.Item2 > 4096 || tuple.Item1 < 4 || tuple.Item2 < 4)
		{
			throw new InvalidDataException($"Картинка цвета {tuple.Item1}×{tuple.Item2}: нужна сторона от 4 до {4096}");
		}
		var (bgra, width, height) = TextureCodec.PngToBgra(png);
		PedBodyExporter.WriteAtomic(LetterPath(root, w.Id, g, index), png);
		armorWorkLetter.Edited = true;
		try
		{
			armorWorkLetter.Swatch = ArmorSourceReader.SwatchOf(File.ReadAllBytes(YddPath(root, w.Id, g)), "vest.ydd", bgra, width, height);
		}
		catch (Exception)
		{
		}
	}

	public static bool ResetLetters(ArmorWork w, char g, int? index, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		ArmorWorkGender side = w.Gender(g) ?? throw new ArgumentException($"У работы нет пола {g}");
		if (string.IsNullOrEmpty(w.SourceKey))
		{
			return false;
		}
		ArmorSourcePreview armorSourcePreview = ArmorSourceReader.LoadPreview(w.SourceKey, root);
		if (armorSourcePreview == null || !armorSourcePreview.Genders.TryGetValue(g, out ArmorGenderPreview src))
		{
			return false;
		}
		List<ArmorWorkLetter> list;
		if (index.HasValue)
		{
			int i = index.GetValueOrDefault();
			list = side.Letters.Where((ArmorWorkLetter l) => l.Index == i).ToList();
		}
		else
		{
			list = side.Letters.ToList();
		}
		List<ArmorWorkLetter> list2 = list;
		if (index.HasValue && list2.Count == 0)
		{
			throw new ArgumentException($"У работы нет цвета {index}");
		}
		if (list2.Any((ArmorWorkLetter armorWorkLetter) => src.Letters.All((ArmorLetterPreview s) => s.Index != armorWorkLetter.Index)))
		{
			return false;
		}
		if (list2.Any((ArmorWorkLetter t2) => !File.Exists(From(t2))))
		{
			return false;
		}
		foreach (ArmorWorkLetter t in list2)
		{
			ArmorLetterPreview armorLetterPreview = src.Letters.First((ArmorLetterPreview x) => x.Index == t.Index);
			File.Copy(From(t), LetterPath(root, w.Id, g, t.Index), overwrite: true);
			t.Edited = false;
			t.Swatch = armorLetterPreview.Swatch;
			ClearEdit(w, g, t.Letter, root);
		}
		return true;
		string From(ArmorWorkLetter armorWorkLetter)
		{
			if (side.UvSplit <= 0)
			{
				return Path.Combine(root, src.Letters.First((ArmorLetterPreview x) => x.Index == armorWorkLetter.Index).DiffuseRel);
			}
			return BaseLetterPath(root, w.Id, g, armorWorkLetter.Index);
		}
	}

	public static UvSplitReport? SplitUv(ArmorWork w, char g, string? gtaRoot, string? worksRoot = null)
	{
		string text = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		ArmorWorkGender armorWorkGender = w.Gender(g);
		if (armorWorkGender == null || armorWorkGender.UvSplit >= 1 || armorWorkGender.Letters.Count == 0)
		{
			return null;
		}
		string path = YddPath(text, w.Id, g);
		YddFile yddFile = new YddFile();
		yddFile.Load(File.ReadAllBytes(path));
		Drawable d = PedGeometryWriter.SingleDrawable(yddFile);
		(int, int) tuple = PngSize(File.ReadAllBytes(LetterPath(text, w.Id, g, armorWorkGender.Letters[0].Index))) ?? throw new InvalidDataException($"Цвет 1 ({g}): картинка не PNG");
		UvSplitPlan plan = PedUvSplit.Plan(d, tuple.Item1, tuple.Item2);
		if (!plan.Empty)
		{
			foreach (ArmorWorkLetter letter in armorWorkGender.Letters)
			{
				string path2 = LetterPath(text, w.Id, g, letter.Index);
				if (File.Exists(path2))
				{
					PedBodyExporter.WriteAtomic(path2, Moved(File.ReadAllBytes(path2)));
				}
			}
			string text2 = EditDir(text, w.Id, g);
			if (Directory.Exists(text2))
			{
				foreach (ArmorWorkLetter letter2 in armorWorkGender.Letters)
				{
					string path3 = Path.Combine(text2, letter2.Letter + "_base.png");
					if (!File.Exists(path3))
					{
						continue;
					}
					byte[] png = File.ReadAllBytes(path3);
					(int, int)? tuple2 = PngSize(png);
					PedBodyExporter.WriteAtomic(path3, Moved(png));
					string path4 = Path.Combine(text2, letter2.Letter + "_paint.gz");
					if (!tuple2.HasValue)
					{
						continue;
					}
					(int, int) valueOrDefault = tuple2.GetValueOrDefault();
					if (File.Exists(path4))
					{
						byte[] array = Gunzip(File.ReadAllBytes(path4));
						if (array.Length == valueOrDefault.Item1 * valueOrDefault.Item2 * 4)
						{
							PedBodyExporter.WriteAtomic(path4, Gzip(PedUvSplit.ApplyImage(array, valueOrDefault.Item1, valueOrDefault.Item2, plan)));
						}
					}
				}
			}
			if (!string.IsNullOrEmpty(w.SourceKey))
			{
				ArmorSourcePreview armorSourcePreview = ArmorSourceReader.LoadPreview(w.SourceKey, text);
				if (armorSourcePreview != null && armorSourcePreview.Genders.TryGetValue(g, out ArmorGenderPreview value))
				{
					foreach (ArmorWorkLetter l in armorWorkGender.Letters)
					{
						ArmorLetterPreview armorLetterPreview = value.Letters.FirstOrDefault((ArmorLetterPreview x) => x.Index == l.Index);
						string text3 = ((armorLetterPreview == null) ? null : Path.Combine(text, armorLetterPreview.DiffuseRel));
						if (text3 != null && File.Exists(text3))
						{
							string path5 = BaseLetterPath(text, w.Id, g, l.Index);
							Directory.CreateDirectory(Path.GetDirectoryName(path5));
							PedBodyExporter.WriteAtomic(path5, Moved(File.ReadAllBytes(text3)));
						}
					}
				}
			}
			PedUvSplit.ApplyGeometry(d, plan);
			PedUvSplit.ApplyDetailMaps(d, plan);
			byte[] data = yddFile.Save();
			byte[] data2 = WorkGlb(d, g, gtaRoot, File.ReadAllBytes(LetterPath(text, w.Id, g, armorWorkGender.Letters[0].Index)));
			PedBodyExporter.WriteAtomic(path, data);
			PedBodyExporter.WriteAtomic(GlbPath(text, w.Id, g), data2);
		}
		armorWorkGender.UvSplit = 1;
		Save(w, text, !plan.Empty);
		return plan.Report;
		byte[] Moved(byte[] png2)
		{
			var (px, w2, h) = TextureCodec.PngToBgra(png2);
			return TextureCodec.BgraToPng(PedUvSplit.ApplyImage(px, w2, h, plan), w2, h);
		}
	}

	private static byte[] WorkGlb(Drawable d, char g, string? gtaRoot, byte[] letterPng)
	{
		PedSkeleton skeleton = null;
		if (!string.IsNullOrWhiteSpace(gtaRoot) && File.Exists(Path.Combine(gtaRoot, "x64v.rpf")))
		{
			try
			{
				skeleton = PedSkeleton.Cached(gtaRoot, g);
			}
			catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		}
		PedGlbOptions pedGlbOptions = new PedGlbOptions
		{
			MeshName = "vest",
			Skeleton = skeleton
		};
		var (bgra, width, height) = TextureCodec.PngToBgra(letterPng);
		pedGlbOptions.Textures.Add(PedTextureEncoder.Encode(bgra, width, height, "miami_work_diff_00", PedTextureFormat.Bc1));
		PedGlbResult pedGlbResult = PedPreviewGlbWriter.Write(d, pedGlbOptions);
		if (pedGlbResult.MissingDiffuse > 0)
		{
			throw new InvalidDataException($"Превью жилета {g}: цвет не лёг ({string.Join("; ", pedGlbResult.Notes)})");
		}
		return pedGlbResult.Glb;
	}

	private static byte[] Gunzip(byte[] gz)
	{
		using GZipStream gZipStream = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		gZipStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	private static byte[] Gzip(byte[] raw)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (GZipStream gZipStream = new GZipStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			gZipStream.Write(raw, 0, raw.Length);
		}
		return memoryStream.ToArray();
	}

	public static void SaveEdit(ArmorWork w, char g, string letter, string json, byte[] basePng, byte[]? paintGz, IReadOnlyDictionary<string, byte[]>? images, string? worksRoot = null)
	{
		string? root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		if (!Regex.IsMatch(letter ?? "", "^[a-z]$"))
		{
			throw new ArgumentException("letter");
		}
		string text = EditDir(root, w.Id, g);
		Directory.CreateDirectory(text);
		File.WriteAllBytes(Path.Combine(text, letter + "_base.png"), basePng);
		string path = Path.Combine(text, letter + "_paint.gz");
		if (paintGz != null && paintGz.Length > 0)
		{
			File.WriteAllBytes(path, paintGz);
		}
		else
		{
			TryDelete(path);
		}
		foreach (var (text3, array2) in images ?? new Dictionary<string, byte[]>())
		{
			if (EditFileRx.IsMatch(text3) && text3.StartsWith("img_", StringComparison.Ordinal))
			{
				string path2 = Path.Combine(text, text3);
				if (!File.Exists(path2) && array2.Length != 0)
				{
					File.WriteAllBytes(path2, array2);
				}
			}
		}
		File.WriteAllText(Path.Combine(text, letter + ".json"), json);
		DropUnusedImages(text);
	}

	public static void ClearEdit(ArmorWork w, char g, string letter, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		if (!Regex.IsMatch(letter ?? "", "^[a-z]$"))
		{
			return;
		}
		string text = EditDir(root, w.Id, g);
		if (Directory.Exists(text))
		{
			string[] array = new string[3]
			{
				letter + ".json",
				letter + "_base.png",
				letter + "_paint.gz"
			};
			foreach (string path in array)
			{
				TryDelete(Path.Combine(text, path));
			}
			DropUnusedImages(text);
		}
	}

	private static void DropUnusedImages(string ed)
	{
		HashSet<string> hashSet = Directory.GetFiles(ed, "*.json").SelectMany((string f) => from m in Regex.Matches(File.ReadAllText(f), "img_[0-9a-f]{16,64}\\.[a-z]+")
			select m.Value).ToHashSet(StringComparer.Ordinal);
		string[] files = Directory.GetFiles(ed, "img_*");
		foreach (string path in files)
		{
			if (!hashSet.Contains(Path.GetFileName(path)))
			{
				TryDelete(path);
			}
		}
	}

	public static string RecipeHash(ArmorWork w, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		StringBuilder sb = new StringBuilder();
		sb.Append("builder:").Append(1).Append('\n');
		sb.Append("gloss:").Append(w.Gloss).Append('\n');
		foreach (var (text2, armorWorkGender2) in w.Genders.OrderBy((KeyValuePair<string, ArmorWorkGender> kv) => kv.Key, StringComparer.Ordinal))
		{
			char g = text2[0];
			sb.Append(text2).Append(':').Append(armorWorkGender2.Mode)
				.Append(':')
				.Append((armorWorkGender2.Mode == "one") ? armorWorkGender2.One : (-1))
				.Append(':')
				.Append(armorWorkGender2.Letters.Count)
				.Append(':')
				.Append(armorWorkGender2.Folder)
				.Append(':')
				.Append(armorWorkGender2.Drawable)
				.Append('\n');
			Stamp(YddPath(root, w.Id, g));
			foreach (ArmorWorkLetter item in UsedLetters(armorWorkGender2))
			{
				Stamp(LetterPath(root, w.Id, g, item.Index));
			}
			if (armorWorkGender2.Charms.Count <= 0)
			{
				continue;
			}
			sb.Append("charms:").Append(1).Append(':')
				.Append(Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(armorWorkGender2.Charms, Json)))
				.Append('\n');
			foreach (string item2 in armorWorkGender2.Charms.Select((ArmorWorkCharm c) => c.Image).Distinct(StringComparer.Ordinal))
			{
				Stamp(ArmorCharms.ImagePath(root, w.Id, item2));
			}
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 16).ToLowerInvariant();
		void Stamp(string path)
		{
			FileInfo fileInfo = new FileInfo(path);
			sb.Append(Path.GetFileName(path)).Append(':').Append(fileInfo.Exists ? fileInfo.Length : (-1))
				.Append(':')
				.Append(fileInfo.Exists ? fileInfo.LastWriteTimeUtc.Ticks : 0)
				.Append('\n');
		}
	}

	public static byte[] ExportShared(ArmorWork w, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		ArmorWork armorWork = JsonSerializer.Deserialize<ArmorWork>(JsonSerializer.SerializeToUtf8Bytes(w, Json), Json);
		armorWork.PublishedId = null;
		armorWork.InstalledHash = null;
		armorWork.SourceKey = null;
		List<(string, string)> list = new List<(string, string)>();
		foreach (var (text2, armorWorkGender2) in w.Genders.OrderBy((KeyValuePair<string, ArmorWorkGender> kv) => kv.Key, StringComparer.Ordinal))
		{
			char g = text2[0];
			IReadOnlyList<ArmorWorkLetter> readOnlyList = UsedLetters(armorWorkGender2);
			ArmorWorkGender armorWorkGender3 = armorWork.Genders[text2];
			armorWorkGender3.Letters = readOnlyList.Select((ArmorWorkLetter l, int i) => new ArmorWorkLetter
			{
				Index = i,
				Letter = PedTextureEncoder.LetterName(i),
				Swatch = l.Swatch,
				Edited = l.Edited
			}).ToList();
			armorWorkGender3.One = 0;
			list.Add((text2 + "/vest.ydd", YddPath(root, w.Id, g)));
			list.Add((text2 + "/vest.glb", GlbPath(root, w.Id, g)));
			for (int num = 0; num < readOnlyList.Count; num++)
			{
				list.Add(($"{text2}/letters/{num:00}.png", LetterPath(root, w.Id, g, readOnlyList[num].Index)));
			}
			foreach (string img in armorWorkGender2.Charms.Select((ArmorWorkCharm c) => c.Image).Distinct(StringComparer.Ordinal))
			{
				if (list.All(((string Entry, string Path) x) => x.Entry != "charms/" + img))
				{
					list.Add(("charms/" + img, ArmorCharms.ImagePath(root, w.Id, img)));
				}
			}
		}
		using MemoryStream memoryStream = new MemoryStream();
		using (ZipArchive zipArchive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
		{
			using (Stream stream = zipArchive.CreateEntry("work.json", CompressionLevel.Optimal).Open())
			{
				stream.Write(JsonSerializer.SerializeToUtf8Bytes(armorWork, Json));
			}
			foreach (var (text3, text4) in list)
			{
				if (!File.Exists(text4))
				{
					throw new FileNotFoundException("В работе нет файла " + text3, text4);
				}
				zipArchive.CreateEntryFromFile(text4, text3, CompressionLevel.NoCompression);
			}
		}
		return memoryStream.ToArray();
	}

	public static ArmorWork ImportShared(Stream zip, string name, ArmorWorkOrigin origin, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string id = NewId();
		string text = WorkDir(root, id);
		Directory.CreateDirectory(text);
		try
		{
			ArmorWork armorWork = null;
			using (ZipArchive zipArchive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true))
			{
				foreach (ZipArchiveEntry entry in zipArchive.Entries)
				{
					if (!ShareFileRx.IsMatch(entry.FullName))
					{
						continue;
					}
					long num;
					if (entry.FullName == "work.json")
					{
						num = 1048576L;
					}
					else
					{
						num = (entry.FullName.EndsWith(".png") ? 33554432 : 67108864);
					}
					if (entry.Length > num)
					{
						throw new InvalidDataException($"{entry.FullName}: {entry.Length / 1024 / 1024} МБ - слишком большой");
					}
					if (entry.FullName == "work.json")
					{
						using Stream stream = entry.Open();
						using MemoryStream memoryStream = new MemoryStream();
						stream.CopyTo(memoryStream);
						armorWork = JsonSerializer.Deserialize<ArmorWork>(memoryStream.ToArray(), Json);
					}
					else
					{
						string text2 = Path.Combine(text, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
						Directory.CreateDirectory(Path.GetDirectoryName(text2));
						entry.ExtractToFile(text2, overwrite: true);
					}
				}
			}
			if (armorWork == null)
			{
				throw new InvalidDataException("в архиве нет work.json");
			}
			DateTime utcNow = DateTime.UtcNow;
			armorWork.Id = id;
			armorWork.Version = 1;
			armorWork.Name = CleanName(name) ?? CleanName(armorWork.Name) ?? "Бронежилет";
			armorWork.CreatedAt = utcNow;
			armorWork.UpdatedAt = utcNow;
			armorWork.Origin = origin;
			armorWork.SourceKey = null;
			armorWork.PublishedId = null;
			armorWork.InstalledHash = null;
			foreach (string item in (armorWork.Genders ?? new Dictionary<string, ArmorWorkGender>()).Keys.ToList())
			{
				ArmorWorkGender armorWorkGender = armorWork.Genders[item];
				bool flag = ((item == "m" || item == "f") ? true : false);
				if (!flag || armorWorkGender?.Letters == null)
				{
					armorWork.Genders.Remove(item);
					continue;
				}
				char gc = item[0];
				if (!File.Exists(YddPath(root, id, gc)) || !File.Exists(GlbPath(root, id, gc)))
				{
					armorWork.Genders.Remove(item);
					continue;
				}
				CheckYdd(File.ReadAllBytes(YddPath(root, id, gc)), item);
				armorWorkGender.Letters = armorWorkGender.Letters.Where((ArmorWorkLetter l) =>
				{
					if (l != null)
					{
						int index = l.Index;
						if (index >= 0 && index < 100)
						{
							return File.Exists(LetterPath(root, id, gc, l.Index));
						}
					}
					return false;
				}).ToList();
				foreach (ArmorWorkLetter letter in armorWorkGender.Letters)
				{
					(int, int)? tuple = PngSize(File.ReadAllBytes(LetterPath(root, id, gc, letter.Index)));
					if (!tuple.HasValue || tuple.Value.Item1 > 4096 || tuple.Value.Item2 > 4096 || tuple.Value.Item1 < 4 || tuple.Value.Item2 < 4)
					{
						throw new InvalidDataException($"{item}/letters/{letter.Index:00}.png - не картинка цвета");
					}
					if (!Regex.IsMatch(letter.Swatch ?? "", "^#[0-9a-f]{6}$"))
					{
						letter.Swatch = "#000000";
					}
				}
				armorWorkGender.Charms = ArmorCharms.Clean(armorWorkGender.Charms).Where((ArmorWorkCharm c) =>
				{
					string path = ArmorCharms.ImagePath(root, id, c.Image);
					if (!File.Exists(path))
					{
						return false;
					}
					(int, int)? tuple2 = PngSize(File.ReadAllBytes(path));
					if (tuple2.HasValue)
					{
						(int, int) valueOrDefault = tuple2.GetValueOrDefault();
						if (valueOrDefault.Item1 >= 8 && valueOrDefault.Item2 >= 8 && valueOrDefault.Item1 <= 1024)
						{
							return valueOrDefault.Item2 <= 1024;
						}
					}
					return false;
				}).ToList();
				if (armorWorkGender.Letters.Count == 0)
				{
					armorWork.Genders.Remove(item);
				}
			}
			if (armorWork.Genders == null || armorWork.Genders.Count == 0)
			{
				throw new InvalidDataException("в архиве нет ни одного жилета");
			}
			Save(armorWork, root, touch: false);
			return armorWork;
		}
		catch (Exception ex) when (!(ex is InvalidDataException))
		{
			TryDeleteDir(text);
			throw new InvalidDataException("Архив бронежилета повреждён: " + ex.Message, ex);
		}
		catch
		{
			TryDeleteDir(text);
			throw;
		}
	}

	private static void CheckYdd(byte[] bytes, string gk)
	{
		YddFile yddFile = new YddFile();
		try
		{
			yddFile.Load(bytes);
			PedGeometryWriter.SingleDrawable(yddFile);
		}
		catch (Exception ex)
		{
			throw new InvalidDataException(gk + "/vest.ydd не читается: " + ex.Message, ex);
		}
	}

	public unsafe static (int W, int H)? PngSize(byte[] png)
	{
		if (png == null || png.Length < 24)
		{
			return null;
		}
		byte* ptr = stackalloc byte[8];
		// IL cpblk instruction
		Unsafe.CopyBlockUnaligned(ptr, ref _003CPrivateImplementationDetails_003E._4C4B6A3BE1314AB86138BEF4314DDE022E600960D8689A2C8F8631802D20DAB6, 8);
		ReadOnlySpan<byte> other = new Span<byte>(ptr, 8);
		if (!png.AsSpan(0, 8).SequenceEqual(other) || png[12] != 73 || png[13] != 72 || png[14] != 68 || png[15] != 82)
		{
			return null;
		}
		int num = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
		int num2 = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
		if (num <= 0 || num2 <= 0)
		{
			return null;
		}
		return (num, num2);
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	private static void TryDeleteDir(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
