using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedBodyExporter
{
	private sealed record PartSpec(string Kind, string Ydd, string Ytd, PedNormalMode Normals = PedNormalMode.Auto, string? Overlay = null, float OverlayOpacity = 1f, bool FitUnderVests = false);

	private sealed class Manifest
	{
		public int Version { get; set; }

		public string Gender { get; set; } = "";

		public string Game { get; set; } = "";

		public List<ManifestPart> Parts { get; set; } = new List<ManifestPart>();

		public Dictionary<string, string> Sources { get; set; } = new Dictionary<string, string>();

		public Dictionary<string, int> Tucked { get; set; } = new Dictionary<string, int>();

		public Dictionary<string, int> Unweighted { get; set; } = new Dictionary<string, int>();
	}

	private sealed class ManifestPart
	{
		public string Name { get; set; } = "";

		public string File { get; set; } = "";

		public string Kind { get; set; } = "";
	}

	public const int Version = 2;

	private const string BaseArchive = "x64v.rpf";

	private const string OverlayFolder = "ped_mp_overlay_txds.rpf";

	private const float BrowShade = 0.8f;

	private static readonly PartSpec[] Male = new PartSpec[6]
	{
		new PartSpec("head", "head_000_r.ydd", "head_diff_000_a_whi.ytd", PedNormalMode.Keep, "mp_fm_faov_eyebrowm_001.ytd"),
		new PartSpec("hair", "hair_001_u.ydd", "hair_diff_001_a_uni.ytd"),
		new PartSpec("uppr", "uppr_000_r.ydd", "uppr_diff_000_a_whi.ytd"),
		new PartSpec("jbib", "jbib_001_u.ydd", "jbib_diff_001_a_uni.ytd"),
		new PartSpec("lowr", "lowr_001_r.ydd", "lowr_diff_001_a_whi.ytd"),
		new PartSpec("feet", "feet_001_u.ydd", "feet_diff_001_a_uni.ytd")
	};

	private static readonly PartSpec[] Female = new PartSpec[6]
	{
		new PartSpec("head", "head_021_r.ydd", "head_diff_021_a_whi.ytd", PedNormalMode.Keep, "mp_fm_faov_eyebrowf_001.ytd"),
		new PartSpec("hair", "hair_006_u.ydd", "hair_diff_006_a_uni.ytd"),
		new PartSpec("uppr", "uppr_000_r.ydd", "uppr_diff_000_a_whi.ytd"),
		new PartSpec("jbib", "jbib_000_u.ydd", "jbib_diff_000_a_uni.ytd", PedNormalMode.Auto, null, 1f, FitUnderVests: true),
		new PartSpec("lowr", "lowr_000_r.ydd", "lowr_diff_000_a_whi.ytd"),
		new PartSpec("feet", "feet_001_u.ydd", "feet_diff_001_a_uni.ytd")
	};

	private static readonly object[] Locks = new object[2]
	{
		new object(),
		new object()
	};

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true
	};

	private static readonly Dictionary<string, PedVestFit> VestFits = new Dictionary<string, PedVestFit>();

	public static PedBodyResult Export(string gtaRoot, char gender, string? worksRoot = null, IProgress<ArmorPreviewProgress>? progress = null, CancellationToken ct = default(CancellationToken), bool force = false)
	{
		gender = ArmorWorksPaths.CheckGender(gender);
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string text = ArmorWorksPaths.BodyDir(root, gender);
		PartSpec[] array = ((gender == 'm') ? Male : Female);
		string text2 = ArmorWorksPaths.PedName(gender);
		string text3 = Path.Combine(text, "manifest.json");
		lock (Locks[(gender != 'm') ? 1u : 0u])
		{
			List<VanillaVestSide> list = (array.Any((PartSpec s) => s.FitUnderVests) ? (from v in VanillaVestLocator.All
				where v.MajesticSlot
				select v.Side(gender) into s
				where s != null
				select (s)).ToList() : new List<VanillaVestSide>());
			List<string> archives = new string[1] { "x64v.rpf" }.Concat(list.Select((VanillaVestSide v) => v.Archive)).Distinct().ToList();
			string game = PedGameFiles.Fingerprint(gtaRoot, archives);
			if (!force)
			{
				PedBodyResult pedBodyResult = TryCached(root, text, text3, gender, game);
				if (pedBodyResult != null)
				{
					return pedBodyResult;
				}
			}
			progress?.Report(new ArmorPreviewProgress("body", 2, "Читаю персонажа из игры"));
			PedGameFiles pedGameFiles = PedGameFiles.Open(gtaRoot, new string[2] { text2, "ped_mp_overlay_txds.rpf" }.Concat(list.Select((VanillaVestSide v) => v.Folder)), archives, ct);
			PedSkeleton skeleton = PedSkeleton.Cached(gtaRoot, gender);
			PedVestFit pedVestFit = new PedVestFit();
			foreach (VanillaVestSide item in list)
			{
				pedVestFit.Add(PedPreviewGlbWriter.PickDrawable(pedGameFiles.LoadYdd(item.Folder, item.YddName)));
			}
			if (pedVestFit.Count > 0)
			{
				pedVestFit.AddBody(PedPreviewGlbWriter.PickDrawable(pedGameFiles.LoadYdd(text2, array.First((PartSpec s) => s.Kind == "uppr").Ydd)));
			}
			PartSpec partSpec = array.First((PartSpec s) => s.Kind == "hair");
			Texture texture = PedPreviewGlbWriter.TexturesOf(pedGameFiles.LoadYtd(text2, partSpec.Ytd)).FirstOrDefault((Texture t) => t.Name.Contains("_diff_", StringComparison.OrdinalIgnoreCase));
			byte[]? obj = ((texture != null) ? PedPreviewGlbWriter.MeanColour(texture) : null);
			byte[] tint = ((obj != null) ? obj.Select((byte c) => (byte)((float)(int)c * 0.8f)).ToArray() : null);
			Directory.CreateDirectory(text);
			if (File.Exists(text3))
			{
				File.Delete(text3);
			}
			Manifest manifest = new Manifest
			{
				Version = 2,
				Gender = gender.ToString(),
				Game = game
			};
			for (int num = 0; num < array.Length; num++)
			{
				ct.ThrowIfCancellationRequested();
				PartSpec partSpec2 = array[num];
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(partSpec2.Ydd);
				progress?.Report(new ArmorPreviewProgress("body", 5 + num * 90 / array.Length, "Собираю " + fileNameWithoutExtension));
				YddFile ydd = pedGameFiles.LoadYdd(text2, partSpec2.Ydd);
				PedGlbOptions pedGlbOptions = new PedGlbOptions
				{
					Normals = partSpec2.Normals,
					MeshName = fileNameWithoutExtension,
					Skeleton = skeleton
				};
				Drawable drawable = PedPreviewGlbWriter.PickDrawable(ydd);
				int moved = 0;
				if (partSpec2.FitUnderVests && pedVestFit.Count > 0)
				{
					Dictionary<Vector3, Vector3> plan = pedVestFit.Plan(drawable, out moved);
					pedGlbOptions.Warp = (Vector3 p) => (!plan.TryGetValue(p, out var value)) ? p : value;
				}
				pedGlbOptions.Textures.AddRange(PedPreviewGlbWriter.TexturesOf(pedGameFiles.LoadYtd(text2, partSpec2.Ytd)));
				if (partSpec2.Overlay != null)
				{
					Texture texture2 = PedPreviewGlbWriter.TexturesOf(pedGameFiles.LoadYtd("ped_mp_overlay_txds.rpf", partSpec2.Overlay)).FirstOrDefault((Texture t) => !t.Name.EndsWith("_n", StringComparison.OrdinalIgnoreCase) && !t.Name.EndsWith("_s", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("В " + partSpec2.Overlay + " нет текстуры оверлея");
					pedGlbOptions.HeadOverlays.Add(new PedOverlay(texture2, partSpec2.OverlayOpacity, tint));
					manifest.Sources[partSpec2.Overlay] = pedGameFiles.Find("ped_mp_overlay_txds.rpf", partSpec2.Overlay).Source;
				}
				PedGlbResult pedGlbResult = PedPreviewGlbWriter.Write(drawable, pedGlbOptions);
				if (pedGlbResult.MissingDiffuse > 0)
				{
					throw new InvalidDataException(fileNameWithoutExtension + ": текстура не прочиталась (" + string.Join("; ", pedGlbResult.Notes) + ")");
				}
				WriteAtomic(Path.Combine(text, fileNameWithoutExtension + ".glb"), pedGlbResult.Glb);
				manifest.Parts.Add(new ManifestPart
				{
					Name = fileNameWithoutExtension,
					File = fileNameWithoutExtension + ".glb",
					Kind = partSpec2.Kind
				});
				if (partSpec2.FitUnderVests)
				{
					manifest.Tucked[fileNameWithoutExtension] = moved;
				}
				if (pedGlbResult.UnweightedVertices > 0)
				{
					manifest.Unweighted[fileNameWithoutExtension] = pedGlbResult.UnweightedVertices;
				}
				manifest.Sources[partSpec2.Ydd] = pedGameFiles.Find(text2, partSpec2.Ydd).Source;
				manifest.Sources[partSpec2.Ytd] = pedGameFiles.Find(text2, partSpec2.Ytd).Source;
			}
			WriteAtomic(text3, JsonSerializer.SerializeToUtf8Bytes(manifest, Json));
			progress?.Report(new ArmorPreviewProgress("body", 100, "Персонаж готов"));
			return Result(root, text, gender, manifest, cacheHit: false);
		}
	}

	internal static PedVestFit? VestFitFor(string gtaRoot, char gender, CancellationToken ct = default(CancellationToken))
	{
		gender = ArmorWorksPaths.CheckGender(gender);
		PartSpec[] source = ((gender == 'm') ? Male : Female);
		if (!source.Any((PartSpec s) => s.FitUnderVests))
		{
			return null;
		}
		List<VanillaVestSide> list = (from v in VanillaVestLocator.All
			where v.MajesticSlot
			select v.Side(gender) into s
			where s != null
			select (s)).ToList();
		List<string> archives = new string[1] { "x64v.rpf" }.Concat(list.Select((VanillaVestSide v) => v.Archive)).Distinct().ToList();
		string key = string.Concat(new ReadOnlySpan<char>((char)gender), new ReadOnlySpan<char>('|'), PedGameFiles.Fingerprint(gtaRoot, archives));
		lock (VestFits)
		{
			if (VestFits.TryGetValue(key, out PedVestFit value))
			{
				return value;
			}
			string text = ArmorWorksPaths.PedName(gender);
			PedGameFiles pedGameFiles = PedGameFiles.Open(gtaRoot, new string[1] { text }.Concat(list.Select((VanillaVestSide v) => v.Folder)), archives, ct);
			PedVestFit pedVestFit = new PedVestFit();
			foreach (VanillaVestSide item in list)
			{
				pedVestFit.Add(PedPreviewGlbWriter.PickDrawable(pedGameFiles.LoadYdd(item.Folder, item.YddName)));
			}
			if (pedVestFit.Count > 0)
			{
				pedVestFit.AddBody(PedPreviewGlbWriter.PickDrawable(pedGameFiles.LoadYdd(text, source.First((PartSpec s) => s.Kind == "uppr").Ydd)));
			}
			VestFits[key] = pedVestFit;
			return pedVestFit;
		}
	}

	private static PedBodyResult? TryCached(string root, string dir, string manifestPath, char gender, string game)
	{
		if (!File.Exists(manifestPath))
		{
			return null;
		}
		try
		{
			Manifest manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(manifestPath), Json);
			if (manifest == null || manifest.Version != 2 || manifest.Game != game || manifest.Gender != gender.ToString() || manifest.Parts.Count == 0)
			{
				return null;
			}
			if (manifest.Parts.Any((ManifestPart p) => !File.Exists(Path.Combine(dir, p.File))))
			{
				return null;
			}
			return Result(root, dir, gender, manifest, cacheHit: true);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static PedBodyResult Result(string root, string dir, char gender, Manifest m, bool cacheHit)
	{
		return new PedBodyResult
		{
			Gender = gender,
			Dir = dir,
			CacheHit = cacheHit,
			Parts = m.Parts.Select((ManifestPart p) => new PedBodyPart
			{
				Name = p.Name,
				File = p.File,
				Kind = p.Kind,
				RelPath = ArmorWorksPaths.Rel(root, Path.Combine(dir, p.File))
			}).ToList()
		};
	}

	internal static void WriteAtomic(string path, byte[] data)
	{
		string text = path + ".tmp";
		File.WriteAllBytes(text, data);
		File.Move(text, path, overwrite: true);
	}
}
