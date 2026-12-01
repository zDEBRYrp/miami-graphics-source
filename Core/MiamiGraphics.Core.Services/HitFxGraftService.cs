using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public static class HitFxGraftService
{
	public const string BloodFxPath = "common/data/effects/bloodfx.dat";

	private const string VanillaCorePath = "x64/patch/data/effects/ptfx.rpf/core.ypt";

	private static readonly Regex EnabledRpf = new Regex("<Item>\\s*([^<>\\s]+\\.rpf)\\s*</Item>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex DataFileItem = new Regex("<Item>\\s*<filename>([^<]+)</filename>(.*?)</Item>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex OverlayTrue = new Regex("<overlay\\s+value=\"true\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex CoreLikeName = new Regex("core|effect|ptfx|fx|particle|tracer", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static bool Apply(HitFxGraftRequest request)
	{
		if (request == null)
		{
			throw new ArgumentNullException("request");
		}
		string donorReduxPath = request.DonorReduxPath;
		byte[] bytes = ResolveDonorBloodFx(donorReduxPath, request.GtaRootPath, out string source) ?? throw new FileNotFoundException(Loc.T("error.hitfx.noDonorBloodFx", ("path", donorReduxPath)));
		HashSet<string> names = TracerGraftService.HitEffectNames(Encoding.Latin1.GetString(bytes), null);
		if (names.Count == 0)
		{
			throw new InvalidDataException(Loc.T("error.hitfx.noEffects", ("source", source)));
		}
		Console.WriteLine("[HitFx] таблица крови донора: " + source + "; эффекты: " + string.Join(", ", names.OrderBy((string n) => n)));
		string donorCorePath = request.DonorCorePath;
		string text = ((donorCorePath != null && File.Exists(donorCorePath)) ? donorCorePath : (TracerBuilderService.ResolveDonorCoreYpt(donorReduxPath) ?? TracerBuilderService.TryExtractDonorCoreFromNested(donorReduxPath)));
		byte[] donorCore = ((text != null && File.Exists(text)) ? File.ReadAllBytes(text) : null);
		if (donorCore == null)
		{
			donorCore = Clean(request.GtaRootPath, "x64/patch/data/effects/ptfx.rpf/core.ypt") ?? throw new FileNotFoundException(Loc.T("error.hitfx.noDonorCore", ("path", donorReduxPath)));
			text = "ванильное ядро";
		}
		Console.WriteLine($"[HitFx] ядро донора: {text} ({donorCore.Length} b)");
		Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		int num = TracerBuilderService.GraftBaseCores(request.Manifest, request.PatchRootDirectory, request.GtaRootPath, useCleanBaseline: false, null, GraftOnce, null, null, "HitFx");
		if (num == 0)
		{
			return false;
		}
		string text2 = Path.Combine(request.PatchRootDirectory, "patch_files", "common/data/effects/bloodfx.dat".Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text2));
		File.WriteAllBytes(text2, bytes);
		PatchCustomizationSupport.UpsertPatchAction(request.Manifest, request.PatchRootDirectory, new PatchWorkspaceFile
		{
			TargetPath = "common/data/effects/bloodfx.dat",
			PhysicalPath = text2,
			ActionType = ActionType.Replace
		});
		Console.WriteLine($"[HitFx] готово: ядер {num}, эффектов {request.Effects.Count}, текстур донора {request.GraftedTextures.Count}" + ((request.Warnings.Count > 0) ? $", предупреждений {request.Warnings.Count}" : ""));
		return true;
		byte[] GraftOnce(byte[] core, string where)
		{
			string key = Convert.ToHexString(SHA256.HashData(core));
			if (cache.TryGetValue(key, out byte[] value))
			{
				return value;
			}
			byte[] array = TracerGraftService.Graft(core, donorCore, names.Contains, out TracerGraftService.Report report, isolate: true);
			cache[key] = array;
			request.GraftedTextures.UnionWith(report.Textures);
			foreach (var (key2, value2) in report.Aliases)
			{
				request.Aliases[key2] = value2;
			}
			request.Effects.UnionWith(report.Effects);
			request.Warnings.AddRange(report.Warnings.Select((string w) => where + ": " + w));
			Console.WriteLine($"[HitFx] {where}: {report}");
			return array;
		}
	}

	public static List<string> OverlayCoreCandidates(byte[] contentXml, ICollection<string> shippedPaths)
	{
		string input = ZalazyService.DecodeText(contentXml);
		HashSet<string> hashSet = new HashSet<string>(shippedPaths.Select(Norm), StringComparer.Ordinal);
		HashSet<string> hashSet2 = new HashSet<string>(from m in EnabledRpf.Matches(input)
			select Norm(m.Groups[1].Value), StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (Match item2 in DataFileItem.Matches(input))
		{
			string value = item2.Groups[2].Value;
			if (value.Contains("RPF_FILE", StringComparison.OrdinalIgnoreCase) && OverlayTrue.IsMatch(value))
			{
				string item = Norm(item2.Groups[1].Value);
				if (hashSet2.Contains(item) && hashSet.Contains(item) && !list.Contains(item))
				{
					list.Add(item);
				}
			}
		}
		list.Reverse();
		return list.Where(IsCoreLikeArchive).Concat(list.Where((string p) => !IsCoreLikeArchive(p))).ToList();
		static string Norm(string p)
		{
			return Regex.Replace(p.Trim().Replace('\\', '/'), "^[a-z0-9_]+:/", "", RegexOptions.IgnoreCase).Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase).Trim('/')
				.ToLowerInvariant();
		}
	}

	public static bool IsCoreLikeArchive(string path)
	{
		return CoreLikeName.IsMatch(Path.GetFileName(path));
	}

	private static byte[]? ResolveDonorBloodFx(string donorRoot, string? gtaRoot, out string source)
	{
		string text = Path.Combine(donorRoot, "components", "bloodfx");
		if (Directory.Exists(text))
		{
			string text2 = Directory.EnumerateFiles(text, "bloodfx.dat", SearchOption.AllDirectories).FirstOrDefault();
			if (text2 != null)
			{
				source = text2;
				return File.ReadAllBytes(text2);
			}
			byte[] array = PatchCustomizationSupport.TryFindFileBytesInDir(text, "bloodfx.dat");
			if (array != null)
			{
				source = Loc.T("misc.hitfx.sourceNested", ("path", text));
				return array;
			}
		}
		source = Loc.T("misc.hitfx.sourceCleanGame");
		return Clean(gtaRoot, "common/data/effects/bloodfx.dat");
	}

	private static byte[]? Clean(string? gtaRoot, string internalPath)
	{
		return PatchCustomizationSupport.GetVanillaBytesForExactPath(gtaRoot, internalPath);
	}
}
