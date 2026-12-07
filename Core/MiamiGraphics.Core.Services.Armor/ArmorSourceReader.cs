using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Mapping;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorSourceReader
{
	private sealed class Entry
	{
		public string Path = "";

		public string Folder = "";

		public string Name = "";

		public byte[] Bytes = Array.Empty<byte>();
	}

	private sealed class SourceJson
	{
		public int Version { get; set; }

		public string SourceKey { get; set; } = "";

		public string Kind { get; set; } = "";

		public string Title { get; set; } = "";

		public string Stamp { get; set; } = "";

		public bool Skinned { get; set; }

		public Dictionary<string, ArmorGenderJson> Genders { get; set; } = new Dictionary<string, ArmorGenderJson>();

		public List<string> Notes { get; set; } = new List<string>();
	}

	private sealed class ArmorGenderJson
	{
		public string Folder { get; set; } = "";

		public int Drawable { get; set; }

		public string YddName { get; set; } = "";

		public string Origin { get; set; } = "";

		public string Glb { get; set; } = "";

		public string RawYdd { get; set; } = "";

		public bool HasCloth { get; set; }

		public bool UvOutOfRange { get; set; }

		public List<ArmorLetterJson> Letters { get; set; } = new List<ArmorLetterJson>();
	}

	private sealed class ArmorLetterJson
	{
		public int Index { get; set; }

		public string Letter { get; set; } = "";

		public string YtdName { get; set; } = "";

		public string Origin { get; set; } = "";

		public string Diffuse { get; set; } = "";

		public string Raw { get; set; } = "";

		public string Swatch { get; set; } = "";

		public int Width { get; set; }

		public int Height { get; set; }

		public string Format { get; set; } = "";
	}

	public const int Version = 3;

	private static readonly (char G, string Folder, int Drawable)[] Preferred = new (char, string, int)[2]
	{
		('m', "mp_m_freemode_01_mp_m_january2016", 11),
		('f', "mp_f_freemode_01_mp_f_january2016", 8)
	};

	private static readonly Regex TaskYdd = new Regex("^task_(\\d{3})_u\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex TaskDiff = new Regex("^task_diff_(\\d{3})_._uni\\.ytd$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

	private static readonly Regex AnyComponentYdd = new Regex("^([a-z]+)_(\\d{3})_[ur]\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true
	};

	private const int MaskSize = 128;

	public static ArmorSourcePreview Open(ArmorSourceRef src, string? gtaRoot, string? worksRoot = null, IProgress<ArmorPreviewProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		string text = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		(string Key, string Stamp) tuple = KeyOf(src, gtaRoot);
		string item = tuple.Key;
		string item2 = tuple.Stamp;
		string dir = ArmorWorksPaths.SourceDir(text, item);
		ArmorSourcePreview armorSourcePreview = TryCached(text, dir, item, item2, GameOk(gtaRoot));
		if (armorSourcePreview != null)
		{
			return armorSourcePreview;
		}
		progress?.Report(new ArmorPreviewProgress("source", 2, "Читаю основу брони"));
		return Export(Read(src, gtaRoot, ct), text, progress, ct, gtaRoot);
	}

	private static bool GameOk(string? gtaRoot)
	{
		if (!string.IsNullOrWhiteSpace(gtaRoot))
		{
			return File.Exists(Path.Combine(gtaRoot, "x64v.rpf"));
		}
		return false;
	}

	private static PedSkeleton? SkeletonFor(string? gtaRoot, char gender, List<string> notes)
	{
		if (!GameOk(gtaRoot))
		{
			if (!notes.Contains("Папки игры нет: жилет без скелета, стоит в позе привязки"))
			{
				notes.Add("Папки игры нет: жилет без скелета, стоит в позе привязки");
			}
			return null;
		}
		try
		{
			return PedSkeleton.Cached(gtaRoot, gender);
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) ? true : false)
		{
			notes.Add($"Скелет {PedSkeleton.PedName(gender)} не прочитался ({ex.Message}): жилет без скелета");
			return null;
		}
	}

	public static (string Key, string Stamp) KeyOf(ArmorSourceRef src, string? gtaRoot)
	{
		switch (src.Kind)
		{
		case ArmorSourceKind.Vanilla:
		{
			if (VanillaVestLocator.IsServiceBase(src.Id))
			{
				string item = Sha12(SiblingFiles(RequireFile(src.Path)).SelectMany((string f) => File.ReadAllBytes(f)).ToArray());
				return (Key: "vanilla-service-2008", Stamp: item);
			}
			VanillaVest vanillaVest = VanillaVestLocator.Find(src.Id ?? "") ?? throw new ArgumentException("Нет такого жилета игры: " + src.Id);
			if (string.IsNullOrWhiteSpace(gtaRoot))
			{
				throw new DirectoryNotFoundException("Папка GTA V не выбрана");
			}
			return (Key: "vanilla-" + ArmorWorksPaths.SafeKey(vanillaVest.Id), Stamp: PedGameFiles.Fingerprint(gtaRoot, VanillaVestLocator.Archives(vanillaVest)));
		}
		case ArmorSourceKind.Library:
		{
			string path = RequireFile(src.Path);
			if (string.IsNullOrWhiteSpace(src.Id))
			{
				throw new ArgumentException("У брони каталога нет id");
			}
			string text3 = Sha12(File.ReadAllBytes(path));
			return (Key: "library-" + ArmorWorksPaths.SafeKey(src.Id) + "-" + text3, Stamp: text3);
		}
		case ArmorSourceKind.File:
		{
			string text = RequireFile(src.Path);
			string text2 = (text.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) ? Sha12(SiblingFiles(text).SelectMany((string f) => File.ReadAllBytes(f)).ToArray()) : Sha12(File.ReadAllBytes(text)));
			return (Key: "file-" + text2, Stamp: text2);
		}
		default:
			throw new ArgumentOutOfRangeException("src");
		}
	}

	public static ArmorSourceBundle Read(ArmorSourceRef src, string? gtaRoot, CancellationToken ct = default(CancellationToken))
	{
		var (sourceKey, stamp) = KeyOf(src, gtaRoot);
		ArmorSourceBundle armorSourceBundle;
		switch (src.Kind)
		{
		case ArmorSourceKind.Vanilla:
		{
			if (VanillaVestLocator.IsServiceBase(src.Id))
			{
				armorSourceBundle = new ArmorSourceBundle
				{
					SourceKey = sourceKey,
					Title = (src.Title ?? "Служебный 2008"),
					Kind = src.Kind,
					Stamp = stamp
				};
				ReadLooseYdd(armorSourceBundle, src.Path);
				break;
			}
			VanillaVest vanillaVest = VanillaVestLocator.Find(src.Id);
			armorSourceBundle = new ArmorSourceBundle
			{
				SourceKey = sourceKey,
				Title = (src.Title ?? vanillaVest.Title),
				Kind = src.Kind,
				Stamp = stamp
			};
			List<(char, VanillaVestSide)> list = new (char, VanillaVestSide)[2]
			{
				('m', vanillaVest.Male),
				('f', vanillaVest.Female)
			}.Where(((char, VanillaVestSide) x) => x.Item2 != null).ToList();
			PedGameFiles files = PedGameFiles.Open(gtaRoot, list.Select(((char, VanillaVestSide) x) => x.Item2.Folder), VanillaVestLocator.Archives(vanillaVest), ct);
			foreach (var item3 in list)
			{
				char item = item3.Item1;
				VanillaVestSide item2 = item3.Item2;
				VanillaVestFiles vanillaVestFiles = VanillaVestLocator.Read(files, item2, item);
				armorSourceBundle.Genders[item] = new ArmorSourceGender
				{
					Gender = item,
					Folder = item2.Folder,
					Drawable = item2.Drawable,
					YddName = item2.YddName,
					Ydd = vanillaVestFiles.Ydd,
					Origin = vanillaVestFiles.YddSource,
					Letters = vanillaVestFiles.Letters.Select(((string Letter, string YtdName, byte[] Ytd, string Source) l, int i) =>
					{
						ArmorSourceLetter armorSourceLetter = new ArmorSourceLetter
						{
							Index = i
						};
						armorSourceLetter.Letter = l.Letter;
						armorSourceLetter.YtdName = l.YtdName;
						armorSourceLetter.Ytd = l.Ytd;
						armorSourceLetter.Origin = l.Source;
						return armorSourceLetter;
					}).ToList()
				};
			}
			break;
		}
		case ArmorSourceKind.File:
			if (!src.Path.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
			{
				goto case ArmorSourceKind.Library;
			}
			goto default;
		case ArmorSourceKind.Library:
			armorSourceBundle = new ArmorSourceBundle
			{
				SourceKey = sourceKey,
				Kind = src.Kind,
				Stamp = stamp,
				Title = (src.Title ?? ((src.Kind == ArmorSourceKind.Library) ? src.Id : Path.GetFileNameWithoutExtension(src.Path)))
			};
			ReadRpf(armorSourceBundle, src.Path, ct);
			break;
		default:
			armorSourceBundle = new ArmorSourceBundle
			{
				SourceKey = sourceKey,
				Kind = src.Kind,
				Stamp = stamp,
				Title = (src.Title ?? Path.GetFileNameWithoutExtension(src.Path))
			};
			ReadLooseYdd(armorSourceBundle, src.Path);
			break;
		}
		if (armorSourceBundle.Genders.Count == 0)
		{
			throw new InvalidDataException("В источнике нет жилета (task_NNN_u.ydd с текстурами)");
		}
		foreach (ArmorSourceGender value in armorSourceBundle.Genders.Values)
		{
			Inspect(value);
		}
		return armorSourceBundle;
	}

	private static void ReadRpf(ArmorSourceBundle b, string path, CancellationToken ct)
	{
		RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(path);
		if (!rpfCheck.IsRpf7)
		{
			throw new InvalidDataException(Path.GetFileName(path) + " - не архив RPF7 (" + rpfCheck.Detail + ")");
		}
		VanillaGameIndex.EnsureKeys();
		List<Entry> list = new List<Entry>();
		using (FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(path), leaveOpen: true);
			Collect(rageArchiveWrapper.Root, "", list, ct);
		}
		List<Entry> list2 = list.Where((Entry e) => TaskYdd.IsMatch(e.Name) && ArmorWorksPaths.GenderOfFolder(e.Folder).HasValue).ToList();
		if (list2.Count == 0)
		{
			throw new InvalidDataException("В " + Path.GetFileName(path) + " нет жилета: ищу task_NNN_u.ydd в папках mp_m_freemode_01_* / mp_f_freemode_01_*");
		}
		char[] array = new char[2] { 'm', 'f' };
		foreach (char g in array)
		{
			(Entry E, string Folder, int Num, List<Entry> Letters) best = (from x in Candidates(list, list2, g)
				orderby Preferred.Any(((char G, string Folder, int Drawable) p) => p.G == g && p.Drawable == x.Num && string.Equals(p.Folder, x.Folder, StringComparison.OrdinalIgnoreCase)) descending, IsMajesticFolder(x.Folder) descending, x.Letters.Count descending
				select x).ThenBy(((Entry E, string Folder, int Num, List<Entry> Letters) x) => x.E.Path, StringComparer.OrdinalIgnoreCase).ThenBy(((Entry E, string Folder, int Num, List<Entry> Letters) x) => x.Num).FirstOrDefault();
			if (best.E == null)
			{
				if (list2.Any((Entry e) => ArmorWorksPaths.GenderOfFolder(e.Folder) == g))
				{
					b.Notes.Add(((g == 'm') ? "Мужской" : "Женский") + " жилет есть, но без текстур task_diff_NNN_*_uni.ytd рядом - пропущен");
				}
				continue;
			}
			string yld = Path.ChangeExtension(best.E.Name, ".yld");
			b.Genders[g] = new ArmorSourceGender
			{
				Gender = g,
				Folder = best.Folder,
				Drawable = best.Num,
				YddName = best.E.Name,
				Ydd = best.E.Bytes,
				Origin = best.E.Path,
				HasCloth = list.Any((Entry e) => e.Folder.Equals(best.E.Folder, StringComparison.OrdinalIgnoreCase) && e.Name.Equals(yld, StringComparison.OrdinalIgnoreCase)),
				Letters = best.Letters.Select((Entry e, int i) => new ArmorSourceLetter
				{
					Index = i,
					Letter = LetterOf(e.Name),
					YtdName = e.Name,
					Ytd = e.Bytes,
					Origin = e.Path
				}).ToList()
			};
			if (Enumerable.Count(list2, (Entry e) => ArmorWorksPaths.GenderOfFolder(e.Folder) == g) > 1)
			{
				b.Notes.Add($"{((g == 'm') ? "Мужских" : "Женских")} жилетов несколько, взят {best.Folder}/{best.Num:000} (сетка {best.E.Name})");
			}
		}
	}

	private static IEnumerable<(Entry E, string Folder, int Num, List<Entry> Letters)> Candidates(List<Entry> all, List<Entry> ydds, char g)
	{
		foreach (string folder in (from e in ydds
			where ArmorWorksPaths.GenderOfFolder(e.Folder) == g
			select e.Folder).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			List<Entry> meshes = ydds.Where((Entry e) => e.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)).ToList();
			IEnumerable<string> enumerable = (from e in all
				where e.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase) && TaskDiff.IsMatch(e.Name)
				select TaskDiff.Match(e.Name).Groups[1].Value).Distinct(StringComparer.Ordinal);
			foreach (string num in enumerable)
			{
				Entry entry = meshes.FirstOrDefault((Entry y) => TaskYdd.Match(y.Name).Groups[1].Value == num) ?? ((meshes.Count == 1) ? meshes[0] : null);
				if (entry != null)
				{
					List<Entry> list = LettersOf(all, folder, num);
					if (list.Count > 0)
					{
						yield return (E: entry, Folder: folder, Num: int.Parse(num), Letters: list);
					}
				}
			}
		}
	}

	private static bool IsMajesticFolder(string folder)
	{
		if (!folder.EndsWith("_january2016", StringComparison.OrdinalIgnoreCase))
		{
			return folder.EndsWith("_heist", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static List<Entry> LettersOf(List<Entry> all, string folder, string num)
	{
		Regex rx = new Regex("^task_diff_" + num + "_(.)_uni\\.ytd$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
		return all.Where((Entry e) => e.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase) && rx.IsMatch(e.Name)).OrderBy((Entry e) => LetterOf(e.Name), StringComparer.Ordinal).ToList();
	}

	private static string LetterOf(string ytdName)
	{
		int num = ytdName.LastIndexOf("_uni", StringComparison.OrdinalIgnoreCase);
		if (num <= 0)
		{
			return "";
		}
		return ytdName.Substring(num - 1, 1);
	}

	private static void Collect(IArchiveDirectory dir, string prefix, List<Entry> into, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = ((prefix.Length == 0) ? archiveFile.Name : (prefix + "/" + archiveFile.Name));
			if (archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				Collect(rageArchiveWrapper.Root, text, into, ct);
			}
			else if (archiveFile.Name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) || archiveFile.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) || archiveFile.Name.EndsWith(".yld", StringComparison.OrdinalIgnoreCase))
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveFile.Export(memoryStream);
				into.Add(new Entry
				{
					Path = text,
					Folder = ((prefix.Length == 0) ? "" : prefix.Substring(prefix.LastIndexOf('/') + 1)),
					Name = archiveFile.Name,
					Bytes = memoryStream.ToArray()
				});
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			Collect(archiveDirectory, (prefix.Length == 0) ? archiveDirectory.Name : (prefix + "/" + archiveDirectory.Name), into, ct);
		}
	}

	private static IReadOnlyList<string> SiblingFiles(string yddPath)
	{
		string fileName = Path.GetFileName(yddPath);
		Match match = AnyComponentYdd.Match(fileName);
		if (!match.Success)
		{
			throw new InvalidDataException(fileName + ": ожидаю имя вида task_011_u.ydd");
		}
		Regex rx = new Regex($"^{Regex.Escape(match.Groups[1].Value)}_diff_{match.Groups[2].Value}_(.)_[a-z]+\\.ytd$", RegexOptions.IgnoreCase);
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(yddPath));
		return new string[1] { yddPath }.Concat((from f in Directory.EnumerateFiles(directoryName, "*.ytd")
			where rx.IsMatch(Path.GetFileName(f))
			select f).OrderBy((string f) => Path.GetFileName(f), StringComparer.Ordinal)).ToList();
	}

	private static void ReadLooseYdd(ArmorSourceBundle b, string yddPath)
	{
		IReadOnlyList<string> readOnlyList = SiblingFiles(yddPath);
		string fileName = Path.GetFileName(yddPath);
		Match match = AnyComponentYdd.Match(fileName);
		if (readOnlyList.Count < 2)
		{
			throw new InvalidDataException($"Рядом с {fileName} нет его текстур ({match.Groups[1].Value}_diff_{match.Groups[2].Value}_a_uni.ytd)");
		}
		string text = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(yddPath))) ?? "";
		char? c = ArmorWorksPaths.GenderOfFolder(text);
		if (!c.HasValue)
		{
			c = 'm';
			b.Notes.Add("Пол по папке файла не понять (нет mp_m_freemode_01_* / mp_f_freemode_01_*), показываю на мужской модели");
		}
		b.Genders[c.Value] = new ArmorSourceGender
		{
			Gender = c.Value,
			Folder = (ArmorWorksPaths.GenderOfFolder(text).HasValue ? text : ""),
			Drawable = int.Parse(match.Groups[2].Value),
			YddName = fileName,
			Ydd = File.ReadAllBytes(yddPath),
			Origin = yddPath,
			HasCloth = File.Exists(Path.ChangeExtension(yddPath, ".yld")),
			Letters = readOnlyList.Skip(1).Select((string f, int i) => new ArmorSourceLetter
			{
				Index = i,
				Letter = Regex.Match(Path.GetFileName(f), "_diff_\\d{3}_(.)_", RegexOptions.IgnoreCase).Groups[1].Value,
				YtdName = Path.GetFileName(f),
				Ytd = File.ReadAllBytes(f),
				Origin = f
			}).ToList()
		};
	}

	private static void Inspect(ArmorSourceGender g)
	{
		Drawable drawable = LoadDrawable(g.Ydd, g.YddName);
		if ((drawable.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>()).Any((ShaderFX s) => PedPreviewGlbWriter.HashName(s.Name).Contains("cloth", StringComparison.OrdinalIgnoreCase)))
		{
			g.HasCloth = true;
		}
		DrawableModel[][] array = new DrawableModel[3][]
		{
			drawable.DrawableModels?.High,
			drawable.DrawableModels?.Med,
			drawable.DrawableModels?.Low
		};
		for (int num = 0; num < array.Length; num++)
		{
			foreach (DrawableGeometry item in (array[num] ?? Array.Empty<DrawableModel>()).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
			{
				VertexData vertexData = item.VertexData;
				if (vertexData?.Info == null || ((vertexData.Info.Flags >> 6) & 1) == 0)
				{
					continue;
				}
				for (int num2 = 0; num2 < vertexData.VertexCount; num2++)
				{
					if (g.UvOutOfRange)
					{
						break;
					}
					Vector2 vector = PedPreviewGlbWriter.ReadUv(vertexData, num2);
					if (vector.X < -0.001f || vector.X > 1.001f || vector.Y < -0.001f || vector.Y > 1.001f)
					{
						g.UvOutOfRange = true;
					}
				}
			}
		}
	}

	private static Drawable LoadDrawable(byte[] rsc7, string name)
	{
		YddFile yddFile = new YddFile();
		try
		{
			yddFile.Load(rsc7);
		}
		catch (Exception ex)
		{
			throw new InvalidDataException(name + " не читается: " + ex.Message, ex);
		}
		return PedPreviewGlbWriter.PickDrawable(yddFile);
	}

	private static IReadOnlyList<Texture> LoadTextures(byte[] rsc7, string name)
	{
		YtdFile ytdFile = new YtdFile();
		try
		{
			ytdFile.Load(rsc7);
		}
		catch (Exception ex)
		{
			throw new InvalidDataException(name + " не читается: " + ex.Message, ex);
		}
		return PedPreviewGlbWriter.TexturesOf(ytdFile);
	}

	public static ArmorSourcePreview Export(ArmorSourceBundle b, string? worksRoot = null, IProgress<ArmorPreviewProgress>? progress = null, CancellationToken ct = default(CancellationToken), string? gtaRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string text = ArmorWorksPaths.SourceDir(root, b.SourceKey);
		string path = Path.Combine(text, "source.json");
		if (File.Exists(path))
		{
			File.Delete(path);
		}
		SourceJson sourceJson = new SourceJson
		{
			Version = 3,
			SourceKey = b.SourceKey,
			Kind = b.Kind.ToString().ToLowerInvariant(),
			Title = b.Title,
			Stamp = b.Stamp,
			Notes = b.Notes
		};
		bool flag = true;
		int num = 0;
		foreach (ArmorSourceGender item3 in b.Genders.Values.OrderByDescending((ArmorSourceGender x) => x.Gender))
		{
			ct.ThrowIfCancellationRequested();
			string path2 = Path.Combine(text, item3.Gender.ToString());
			string raw = Path.Combine(path2, "raw");
			string lettersDir = Path.Combine(path2, "letters");
			Directory.CreateDirectory(raw);
			Directory.CreateDirectory(lettersDir);
			int pBase = 5 + num * 45;
			progress?.Report(new ArmorPreviewProgress("source", pBase, ((item3.Gender == 'm') ? "Мужской" : "Женский") + " жилет: модель"));
			Drawable d = LoadDrawable(item3.Ydd, item3.YddName);
			List<(ArmorSourceLetter L, Texture T)> lettersTex = item3.Letters.Select((ArmorSourceLetter l) => (L: l, T: Diffuse(LoadTextures(l.Ytd, l.YtdName), l.YtdName))).ToList();
			PedGlbOptions pedGlbOptions = new PedGlbOptions
			{
				MeshName = Path.GetFileNameWithoutExtension(item3.YddName),
				Skeleton = SkeletonFor(gtaRoot, item3.Gender, sourceJson.Notes)
			};
			pedGlbOptions.Textures.Add(lettersTex[0].T);
			PedGlbResult pedGlbResult = PedPreviewGlbWriter.Write(d, pedGlbOptions);
			if (pedGlbResult.MissingDiffuse > 0)
			{
				throw new InvalidDataException($"{item3.YddName}: текстура буквы {item3.Letters[0].Letter} не прочиталась ({string.Join("; ", pedGlbResult.Notes)})");
			}
			flag &= pedGlbResult.Skinned;
			if (pedGlbResult.UnweightedVertices > 0)
			{
				sourceJson.Notes.Add($"{item3.YddName}: {pedGlbResult.UnweightedVertices} вершин без весов скина - стоят вместе с корнем");
			}
			string text2 = Path.Combine(path2, "vest.glb");
			PedBodyExporter.WriteAtomic(text2, pedGlbResult.Glb);
			string text3 = Path.Combine(raw, "vest.ydd");
			PedBodyExporter.WriteAtomic(text3, item3.Ydd);
			bool[] mask = UvCoverage(d);
			ArmorLetterJson[] letters = new ArmorLetterJson[lettersTex.Count];
			int done = 0;
			Parallel.For(0, lettersTex.Count, new ParallelOptions
			{
				CancellationToken = ct,
				MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount))
			}, (int i) =>
			{
				(ArmorSourceLetter L, Texture T) tuple = lettersTex[i];
				ArmorSourceLetter item = tuple.L;
				Texture item2 = tuple.T;
				PedDiffuse pedDiffuse = PedPreviewGlbWriter.Diffuse(d, item2) ?? throw new InvalidDataException($"{item.YtdName}: формат {item2.Format} не раскодирован");
				string text4 = Path.Combine(lettersDir, $"{item.Index:00}.png");
				PedBodyExporter.WriteAtomic(text4, PedPreviewGlbWriter.EncodePng(pedDiffuse.Rgba, pedDiffuse.Width, pedDiffuse.Height));
				string text5 = Path.Combine(raw, $"{item.Index:00}.ytd");
				PedBodyExporter.WriteAtomic(text5, item.Ytd);
				letters[i] = new ArmorLetterJson
				{
					Index = item.Index,
					Letter = item.Letter,
					YtdName = item.YtdName,
					Origin = item.Origin,
					Diffuse = ArmorWorksPaths.Rel(root, text4),
					Raw = ArmorWorksPaths.Rel(root, text5),
					Swatch = Swatch(pedDiffuse, mask),
					Width = pedDiffuse.Width,
					Height = pedDiffuse.Height,
					Format = item2.Format.ToString()
				};
				int num2 = Interlocked.Increment(ref done);
				progress?.Report(new ArmorPreviewProgress("source", pBase + 5 + num2 * 40 / lettersTex.Count, $"Цвет {num2} из {lettersTex.Count}"));
			});
			sourceJson.Genders[item3.Gender.ToString()] = new ArmorGenderJson
			{
				Folder = item3.Folder,
				Drawable = item3.Drawable,
				YddName = item3.YddName,
				Origin = item3.Origin,
				Glb = ArmorWorksPaths.Rel(root, text2),
				RawYdd = ArmorWorksPaths.Rel(root, text3),
				HasCloth = item3.HasCloth,
				UvOutOfRange = item3.UvOutOfRange,
				Letters = letters.ToList()
			};
			num++;
		}
		sourceJson.Skinned = flag;
		PedBodyExporter.WriteAtomic(path, JsonSerializer.SerializeToUtf8Bytes(sourceJson, Json));
		progress?.Report(new ArmorPreviewProgress("source", 100, "Основа готова"));
		return ToPreview(root, text, sourceJson, cacheHit: false);
	}

	public static ArmorSourceBundle LoadBundle(string sourceKey, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		SourceJson sourceJson = JsonSerializer.Deserialize<SourceJson>(File.ReadAllBytes(Path.Combine(ArmorWorksPaths.SourceDir(root, ArmorWorksPaths.SafeKey(sourceKey)), "source.json")), Json) ?? throw new InvalidDataException("source.json основы " + sourceKey + " пуст");
		ArmorSourceBundle armorSourceBundle = new ArmorSourceBundle
		{
			SourceKey = sourceJson.SourceKey,
			Title = sourceJson.Title,
			Stamp = sourceJson.Stamp,
			Kind = Enum.Parse<ArmorSourceKind>(sourceJson.Kind, ignoreCase: true)
		};
		armorSourceBundle.Notes.AddRange(sourceJson.Notes);
		foreach (var (text2, armorGenderJson2) in sourceJson.Genders)
		{
			armorSourceBundle.Genders[text2[0]] = new ArmorSourceGender
			{
				Gender = text2[0],
				Folder = armorGenderJson2.Folder,
				Drawable = armorGenderJson2.Drawable,
				YddName = armorGenderJson2.YddName,
				Origin = armorGenderJson2.Origin,
				Ydd = File.ReadAllBytes(Path.Combine(root, armorGenderJson2.RawYdd)),
				HasCloth = armorGenderJson2.HasCloth,
				UvOutOfRange = armorGenderJson2.UvOutOfRange,
				Letters = armorGenderJson2.Letters.Select((ArmorLetterJson l) => new ArmorSourceLetter
				{
					Index = l.Index,
					Letter = l.Letter,
					YtdName = l.YtdName,
					Origin = l.Origin,
					Ytd = File.ReadAllBytes(Path.Combine(root, l.Raw))
				}).ToList()
			};
		}
		return armorSourceBundle;
	}

	public static ArmorSourcePreview? LoadPreview(string sourceKey, string? worksRoot = null)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string text = ArmorWorksPaths.SourceDir(root, ArmorWorksPaths.SafeKey(sourceKey));
		string path = Path.Combine(text, "source.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			SourceJson sourceJson = JsonSerializer.Deserialize<SourceJson>(File.ReadAllBytes(path), Json);
			if (sourceJson == null || sourceJson.Genders.Count == 0)
			{
				return null;
			}
			if (sourceJson.Genders.Values.SelectMany((ArmorGenderJson g) => new string[2] { g.Glb, g.RawYdd }.Concat(g.Letters.Select((ArmorLetterJson l) => l.Diffuse))).Any((string p) => !File.Exists(Path.Combine(root, p))))
			{
				return null;
			}
			return ToPreview(root, text, sourceJson, cacheHit: true);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	internal static string SwatchOf(byte[] yddRsc7, string yddName, byte[] bgra, int width, int height)
	{
		Drawable d = LoadDrawable(yddRsc7, yddName);
		byte[] array = new byte[width * height * 4];
		for (int i = 0; i < array.Length; i += 4)
		{
			array[i] = bgra[i + 2];
			array[i + 1] = bgra[i + 1];
			array[i + 2] = bgra[i];
			array[i + 3] = bgra[i + 3];
		}
		return Swatch(new PedDiffuse
		{
			Rgba = array,
			Width = width,
			Height = height
		}, UvCoverage(d));
	}

	private static ArmorSourcePreview? TryCached(string root, string dir, string key, string stamp, bool wantSkin)
	{
		string path = Path.Combine(dir, "source.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			SourceJson sourceJson = JsonSerializer.Deserialize<SourceJson>(File.ReadAllBytes(path), Json);
			if (sourceJson == null || sourceJson.Version != 3 || sourceJson.SourceKey != key || sourceJson.Stamp != stamp || sourceJson.Genders.Count == 0)
			{
				return null;
			}
			if (wantSkin && !sourceJson.Skinned)
			{
				return null;
			}
			if (sourceJson.Genders.Values.SelectMany((ArmorGenderJson g) => new string[2] { g.Glb, g.RawYdd }.Concat(g.Letters.SelectMany((ArmorLetterJson l) => new string[2] { l.Diffuse, l.Raw }))).Any((string p) => !File.Exists(Path.Combine(root, p))))
			{
				return null;
			}
			return ToPreview(root, dir, sourceJson, cacheHit: true);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static ArmorSourcePreview ToPreview(string root, string dir, SourceJson doc, bool cacheHit)
	{
		return new ArmorSourcePreview
		{
			SourceKey = doc.SourceKey,
			Title = doc.Title,
			Kind = Enum.Parse<ArmorSourceKind>(doc.Kind, ignoreCase: true),
			Dir = dir,
			Notes = doc.Notes,
			CacheHit = cacheHit,
			Genders = doc.Genders.ToDictionary((KeyValuePair<string, ArmorGenderJson> kv) => kv.Key[0], (KeyValuePair<string, ArmorGenderJson> kv) => new ArmorGenderPreview
			{
				Gender = kv.Key[0],
				GlbRel = kv.Value.Glb,
				Folder = kv.Value.Folder,
				Drawable = kv.Value.Drawable,
				YddName = kv.Value.YddName,
				HasCloth = kv.Value.HasCloth,
				UvOutOfRange = kv.Value.UvOutOfRange,
				Letters = kv.Value.Letters.Select((ArmorLetterJson l) => new ArmorLetterPreview
				{
					Index = l.Index,
					Letter = l.Letter,
					YtdName = l.YtdName,
					DiffuseRel = l.Diffuse,
					Swatch = l.Swatch,
					Width = l.Width,
					Height = l.Height,
					Format = l.Format
				}).ToList()
			})
		};
	}

	private static Texture Diffuse(IReadOnlyList<Texture> tex, string ytdName)
	{
		return tex.FirstOrDefault((Texture t) => t.Name.Contains("_diff_", StringComparison.OrdinalIgnoreCase)) ?? tex.FirstOrDefault() ?? throw new InvalidDataException(ytdName + ": в ytd нет текстур");
	}

	private static bool[] UvCoverage(Drawable d)
	{
		bool[] array = new bool[16384];
		foreach (DrawableGeometry item in (d.DrawableModels?.High ?? Array.Empty<DrawableModel>()).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
		{
			VertexData vertexData = item.VertexData;
			ushort[] array2 = item.IndexBuffer?.Indices;
			if (vertexData?.Info == null || array2 == null || ((vertexData.Info.Flags >> 6) & 1) == 0)
			{
				continue;
			}
			for (int num = 0; num + 2 < array2.Length; num += 3)
			{
				Vector2 vector = PedPreviewGlbWriter.ReadUv(vertexData, array2[num]);
				Vector2 vector2 = PedPreviewGlbWriter.ReadUv(vertexData, array2[num + 1]);
				Vector2 vector3 = PedPreviewGlbWriter.ReadUv(vertexData, array2[num + 2]);
				float num2 = Frac(vector.X) * 128f;
				float num3 = Frac(vector.Y) * 128f;
				float num4 = Frac(vector2.X) * 128f;
				float num5 = Frac(vector2.Y) * 128f;
				float num6 = Frac(vector3.X) * 128f;
				float num7 = Frac(vector3.Y) * 128f;
				int num8 = Math.Max(0, (int)Math.Floor(Math.Min(num2, Math.Min(num4, num6))));
				int num9 = Math.Min(127, (int)Math.Ceiling(Math.Max(num2, Math.Max(num4, num6))));
				int num10 = Math.Max(0, (int)Math.Floor(Math.Min(num3, Math.Min(num5, num7))));
				int num11 = Math.Min(127, (int)Math.Ceiling(Math.Max(num3, Math.Max(num5, num7))));
				float num12 = (num5 - num7) * (num2 - num6) + (num6 - num4) * (num3 - num7);
				if (Math.Abs(num12) < 1E-09f)
				{
					continue;
				}
				for (int num13 = num10; num13 <= num11; num13++)
				{
					for (int num14 = num8; num14 <= num9; num14++)
					{
						float num15 = (float)num14 + 0.5f;
						float num16 = (float)num13 + 0.5f;
						float num17 = ((num5 - num7) * (num15 - num6) + (num6 - num4) * (num16 - num7)) / num12;
						float num18 = ((num7 - num3) * (num15 - num6) + (num2 - num6) * (num16 - num7)) / num12;
						if (num17 >= -0.02f && num18 >= -0.02f && 1f - num17 - num18 >= -0.02f)
						{
							array[num13 * 128 + num14] = true;
						}
					}
				}
			}
		}
		return array;
	}

	private static float Frac(float v)
	{
		return v - (float)Math.Floor(v);
	}

	internal static string Swatch(PedDiffuse px, bool[] mask)
	{
		int[] array = new int[4096];
		long[] array2 = new long[12288];
		bool flag = mask.Any((bool m) => m);
		for (int num = 0; num < 128; num++)
		{
			for (int num2 = 0; num2 < 128; num2++)
			{
				if (!flag || mask[num * 128 + num2])
				{
					int num3 = (int)(((float)num2 + 0.5f) * (float)px.Width / 128f);
					int num4 = ((int)(((float)num + 0.5f) * (float)px.Height / 128f) * px.Width + num3) * 4;
					int num5 = px.Rgba[num4];
					int num6 = px.Rgba[num4 + 1];
					int num7 = px.Rgba[num4 + 2];
					int num8 = (num5 >> 4 << 8) | (num6 >> 4 << 4) | (num7 >> 4);
					array[num8]++;
					array2[num8 * 3] += num5;
					array2[num8 * 3 + 1] += num6;
					array2[num8 * 3 + 2] += num7;
				}
			}
		}
		int num9 = 0;
		for (int num10 = 1; num10 < array.Length; num10++)
		{
			if (array[num10] > array[num9])
			{
				num9 = num10;
			}
		}
		if (array[num9] == 0)
		{
			return "#000000";
		}
		return $"#{array2[num9 * 3] / array[num9]:x2}{array2[num9 * 3 + 1] / array[num9]:x2}{array2[num9 * 3 + 2] / array[num9]:x2}";
	}

	private static string RequireFile(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			throw new ArgumentException("Не указан файл основы");
		}
		if (!File.Exists(path))
		{
			throw new FileNotFoundException("Файл не найден: " + path, path);
		}
		return path;
	}

	private static string Sha12(byte[] data)
	{
		return Convert.ToHexString(SHA256.HashData(data)).Substring(0, 12).ToLowerInvariant();
	}
}
