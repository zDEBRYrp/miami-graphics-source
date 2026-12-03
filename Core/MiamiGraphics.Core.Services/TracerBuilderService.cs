using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;
using RageLib.GTA5.ResourceWrappers.PC.Particles;
using RageLib.Helpers;
using RageLib.ResourceWrappers;

namespace MiamiGraphics.Core.Services;

public class TracerBuilderService
{
	private sealed class TextureSnapshot
	{
		public string Name = "";

		public int Width;

		public int Height;

		public int MipMapLevels;

		public int Stride;

		public uint Format;

		public byte[] Data = Array.Empty<byte>();
	}

	private sealed class DonorTexture
	{
		public string Name { get; init; } = "";

		public string? DdsPath { get; init; }

		public int Width { get; init; }

		public int Height { get; init; }

		public int MipMapLevels { get; init; }

		public int Stride { get; init; }

		public RageLib.ResourceWrappers.TextureFormat Format { get; init; }

		public byte[] RawData { get; init; } = Array.Empty<byte>();
	}

	private sealed class DonorTextures
	{
		public DonorTexture? Main { get; init; }

		public DonorTexture? Heat { get; init; }

		public DonorTexture? Rg { get; init; }

		public DonorTexture? Blood { get; init; }

		public string? CoreYptPath { get; set; }
	}

	private const string ComponentKey = "tracers";

	private const string ComponentMapFn = "component_map.json";

	private const string PatchFilesDir = "patch_files";

	private const string MainTextureName = "ptfx_bullet_tracer";

	private const string HeatTextureName = "ptfx_bullet_tacer_heat";

	private const string RgTextureName = "ptfx_bullet_tracer_rg";

	private const string BloodTextureName = "ptfx_blood_spray";

	private static readonly string[] CanonicalTextureNames = new string[4] { "ptfx_bullet_tracer", "ptfx_bullet_tacer_heat", "ptfx_bullet_tracer_rg", "ptfx_blood_spray" };

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	public static readonly string[] SmokeTextureNames = new string[2] { "ptfx_smoke_new_plumes", "ptfx_smoke_wispy_anim" };

	public static readonly string[] NoTracerTextureNames = new string[3] { "ptfx_bullet_tracer", "ptfx_bullet_tacer_heat", "ptfx_bullet_tracer_rg" };

	private static readonly string[] QualityVariantTargets = new string[2] { "x64/patch/data/effects/ptfx_hi.rpf/core.ypt", "x64/patch/data/effects/ptfx_lo.rpf/core.ypt" };

	public void Customize(TracerCustomizationRequest request)
	{
		if (request == null)
		{
			throw new ArgumentNullException("request");
		}
		ValidateRequest(request);
		string text = Path.Combine(WorkDirDefaults.ResultBaseDir, "_DebugLogs", "Tracers_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		Directory.CreateDirectory(text);
		PruneOldDebugRuns(Path.GetDirectoryName(text), 3);
		Console.WriteLine($"[TracerBuilder] Scenario={request.Scenario} DebugLogs={text}");
		Console.WriteLine("[TracerBuilder] Redux: " + request.PatchRootDirectory);
		ResolvedComponentMap resolvedComponentMap = TryLoadComponentMap(request.PatchRootDirectory);
		if (request.Scenario == TracerScenario.CrossInject && request.TracersOnly)
		{
			ComponentInfo value = null;
			resolvedComponentMap?.Components?.TryGetValue("tracers", out value);
			bool flag = false;
			try
			{
				flag = ProcessCrossInjectGraft(request, (value != null && value.IsFound) ? value.InternalPaths : null, text);
			}
			catch (Exception ex) when (((value != null && value.IsFound) || request.NoWholeCoreFallback) && !(ex is FileNotFoundException))
			{
				Console.WriteLine($"[TracerBuilder][graft] пересадка не удалась ({ex.GetType().Name}: {ex.Message}) - переношу ядро донора целиком.");
			}
			if (!flag && !request.NoWholeCoreFallback && value != null && value.IsFound)
			{
				List<string> internalPaths = value.InternalPaths;
				if (internalPaths != null && internalPaths.Count > 0)
				{
					flag = ProcessCrossInjectWholeFile(request, value, text);
				}
			}
			if (!flag)
			{
				Console.WriteLine("[TracerBuilder] CrossInject: изменений нет.");
				return;
			}
			PatchCustomizationSupport.RecalculateTotalPatchSize(request.Manifest);
			Console.WriteLine("[TracerBuilder] Готово (" + (request.GraftApplied ? "только трейсеры" : "ядро донора целиком") + "). Manifest пересчитан.");
			return;
		}
		if (resolvedComponentMap == null)
		{
			Console.WriteLine("[TracerBuilder] component_map.json не найден или некорректен - выходим.");
			return;
		}
		if (resolvedComponentMap.Components == null || !resolvedComponentMap.Components.TryGetValue("tracers", out ComponentInfo value2) || value2 == null || !value2.IsFound || value2.InternalPaths == null || value2.InternalPaths.Count == 0)
		{
			Console.WriteLine("[TracerBuilder] В редуксе нет tracers-компонента - выходим.");
			return;
		}
		Console.WriteLine($"[TracerBuilder] tracers.InternalPaths ({value2.InternalPaths.Count}):");
		foreach (string internalPath in value2.InternalPaths)
		{
			Console.WriteLine("   - " + internalPath);
		}
		if (request.Scenario == TracerScenario.CrossInject)
		{
			if (!ProcessCrossInjectWholeFile(request, value2, text))
			{
				Console.WriteLine("[TracerBuilder] CrossInject whole-file: изменений нет.");
				return;
			}
			PatchCustomizationSupport.RecalculateTotalPatchSize(request.Manifest);
			Console.WriteLine("[TracerBuilder] Готово (whole-file). Manifest пересчитан.");
			return;
		}
		List<string> list = new List<string>(value2.InternalPaths);
		if (request.IncludeQualityVariants)
		{
			AppendQualityVariantTargets(request, list);
		}
		DonorTextures donorDds = null;
		bool flag2 = false;
		foreach (string item in list)
		{
			string text2 = NormalizePath(item);
			string text3 = PatchFilePath(request.PatchRootDirectory, text2);
			if (text3 == null)
			{
				continue;
			}
			Console.WriteLine("[TracerBuilder] === Target: " + text2 + " ===");
			Console.WriteLine("[TracerBuilder] Physical: " + text3);
			string text4 = Path.Combine(text, SanitizePathSegment(text2));
			Directory.CreateDirectory(text4);
			if (!File.Exists(text3))
			{
				Console.WriteLine("[TracerBuilder] Файл не существует в patch_files - skip (не меняем что нет).");
			}
			else if (request.Scenario == TracerScenario.CwNoOpSaveTest)
			{
				if (ProcessTargetWithCodeWalker(text2, text3, text4))
				{
					flag2 = true;
				}
			}
			else if (request.Scenario == TracerScenario.ColorOnly)
			{
				if (ProcessTargetColorPatch(request, text2, text3))
				{
					flag2 = true;
				}
			}
			else if (ProcessTarget(request, text2, text3, text4, donorDds))
			{
				flag2 = true;
			}
		}
		if (!flag2)
		{
			Console.WriteLine("[TracerBuilder] Ни один core.ypt не обновлён.");
			return;
		}
		PatchCustomizationSupport.RecalculateTotalPatchSize(request.Manifest);
		Console.WriteLine("[TracerBuilder] Готово. Manifest пересчитан.");
	}

	public static bool ReplaceSmokeTextures(string coreYptPath, string smokeDdsDir)
	{
		return ReplaceNamedTextures(coreYptPath, smokeDdsDir, SmokeTextureNames, "Smoke");
	}

	public static int ExtractSmokeDds(string cleanCoreYptPath, string outDir)
	{
		return ExtractNamedDds(cleanCoreYptPath, outDir, SmokeTextureNames);
	}

	public static bool ReplaceNamedTextures(string coreYptPath, string ddsDir, string[] textureNames, string logTag = "CoreTex")
	{
		if (!File.Exists(coreYptPath))
		{
			return false;
		}
		string text = Path.Combine(Path.GetTempPath(), logTag + "Patch_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
			particlesFileWrapper_GTA5_pc.Load(coreYptPath);
			ITextureList textureList = particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures;
			if (textureList == null || textureList.Count == 0)
			{
				Console.WriteLine($"[{logTag}] {coreYptPath}: TextureDictionary пустой - skip.");
				return false;
			}
			List<ITexture> list = new List<ITexture>();
			foreach (ITexture item in textureList)
			{
				list.Add(item);
			}
			bool flag = false;
			foreach (string textureName in textureNames)
			{
				flag |= ReplaceFromFileAsIs(list, ddsDir, textureName, text);
			}
			if (!flag)
			{
				Console.WriteLine("[" + logTag + "] Ни одна текстура не заменена (нет в core.ypt или нет .dds) - skip.");
				return false;
			}
			string text2 = Path.Combine(text, "core_patched.ypt");
			if (!TrySaveVia2015Writer(list, coreYptPath, text2, text))
			{
				Console.WriteLine("[" + logTag + "] WARNING: 2015-writer недоступен - fallback на форк .Save (игра может забраковать).");
				particlesFileWrapper_GTA5_pc.Save(text2);
			}
			VerifyRsc7HeaderOrWarn(text2);
			AssertReparseOrThrow(text2);
			File.Copy(text2, coreYptPath, overwrite: true);
			Console.WriteLine($"[{logTag}] → {coreYptPath} ({new FileInfo(coreYptPath).Length} bytes)");
			return true;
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

	public static int ExtractNamedDds(string coreYptPath, string outDir, string[] textureNames)
	{
		if (!File.Exists(coreYptPath))
		{
			return 0;
		}
		Directory.CreateDirectory(outDir);
		ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
		particlesFileWrapper_GTA5_pc.Load(coreYptPath);
		ITextureList textureList = particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures;
		if (textureList == null || textureList.Count == 0)
		{
			return 0;
		}
		List<ITexture> list = new List<ITexture>();
		foreach (ITexture item in textureList)
		{
			list.Add(item);
		}
		int num = 0;
		foreach (string text in textureNames)
		{
			ITexture texture = FindTexture(list, text);
			if (texture != null)
			{
				try
				{
					DDSIO.SaveTextureData(texture, Path.Combine(outDir, text + ".dds"));
					num++;
				}
				catch (Exception ex)
				{
					Console.WriteLine("[CoreTex] export " + text + " failed: " + ex.Message);
				}
			}
		}
		return num;
	}

	private static void AppendQualityVariantTargets(TracerCustomizationRequest request, List<string> targetPaths)
	{
		if (string.IsNullOrWhiteSpace(request.GtaRootPath))
		{
			Console.WriteLine("[TracerBuilder][quality] GtaRootPath пуст - ptfx_hi/ptfx_lo пропущены (нужен путь к игре для baseline). Перекрашен будет только core редукса.");
			return;
		}
		string[] qualityVariantTargets = QualityVariantTargets;
		foreach (string variant in qualityVariantTargets)
		{
			if (targetPaths.Any((string p) => NormalizePath(p).Equals(variant, StringComparison.OrdinalIgnoreCase)))
			{
				Console.WriteLine("[TracerBuilder][quality] '" + variant + "' уже есть в целях редукса - skip stage.");
				continue;
			}
			string parentRpf = GetParentRpfPath(variant);
			if (request.Manifest.Actions.Any((PatchAction a) => a.Type == ActionType.Delete && NormalizePath(a.TargetPath).Equals(parentRpf, StringComparison.OrdinalIgnoreCase)))
			{
				Console.WriteLine($"[TracerBuilder][quality] база удаляет '{parentRpf}' - stage '{variant}' не нужен (фолбэк на ptfx.rpf покрывает все качества).");
				continue;
			}
			string path = Path.Combine(request.PatchRootDirectory, "patch_files", variant.Replace('/', Path.DirectorySeparatorChar));
			if (!File.Exists(path))
			{
				byte[] cleanBytesForExactPath = PatchCustomizationSupport.GetCleanBytesForExactPath(request.GtaRootPath, variant);
				if (cleanBytesForExactPath == null || cleanBytesForExactPath.Length == 0)
				{
					Console.WriteLine("[TracerBuilder][quality] чистый baseline для '" + variant + "' не найден в update.rpf - skip.");
					continue;
				}
				string directoryName = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(directoryName))
				{
					Directory.CreateDirectory(directoryName);
				}
				File.WriteAllBytes(path, cleanBytesForExactPath);
				Console.WriteLine($"[TracerBuilder][quality] staged baseline '{variant}' из update.rpf ({cleanBytesForExactPath.Length} b).");
			}
			else
			{
				Console.WriteLine("[TracerBuilder][quality] '" + variant + "' уже в patch_files - перекрашиваем существующий.");
			}
			targetPaths.Add(variant);
		}
	}

	private static string GetParentRpfPath(string internalPath)
	{
		string text = NormalizePath(internalPath);
		int num = text.LastIndexOf('/');
		if (num <= 0)
		{
			return text;
		}
		return text.Substring(0, num);
	}

	private static bool IsPtfxCorePath(string tp)
	{
		if (tp.StartsWith("x64/patch/data/effects/ptfx", StringComparison.OrdinalIgnoreCase))
		{
			return tp.EndsWith(".rpf/core.ypt", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool ProcessCrossInjectGraft(TracerCustomizationRequest request, List<string>? componentPaths, string debugLogDir)
	{
		string donorReduxPath = request.DonorReduxPath;
		string text = ResolveDonorCoreYpt(donorReduxPath) ?? TryExtractDonorCoreFromNested(donorReduxPath);
		if (text == null || !File.Exists(text))
		{
			throw new FileNotFoundException(Loc.T("error.donorCoreYptNotFound", ("root", donorReduxPath)));
		}
		byte[] donorBytes = File.ReadAllBytes(text);
		Console.WriteLine($"[TracerBuilder][graft] донор: {text} ({donorBytes.Length} b)");
		Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		if (GraftBaseCores(request.Manifest, request.PatchRootDirectory, request.GtaRootPath, request.UseCleanBaseline, componentPaths, GraftOnce, PostProcess, debugLogDir, "TracerBuilder][graft") == 0)
		{
			return false;
		}
		request.GraftApplied = true;
		return true;
		byte[] GraftOnce(byte[] core, string where)
		{
			string key = Convert.ToHexString(SHA256.HashData(core));
			if (cache.TryGetValue(key, out byte[] value))
			{
				return value;
			}
			byte[] array = TracerGraftService.Graft(core, donorBytes, out TracerGraftService.Report report);
			cache[key] = array;
			request.GraftedTextures.UnionWith(report.Textures);
			Console.WriteLine($"[TracerBuilder][graft] {where}: {report}");
			return array;
		}
		void PostProcess(string physicalPath)
		{
			if (request.OverrideColorWithPicker)
			{
				try
				{
					TracerColorPatcher.PatchTracerColor(physicalPath, request.Red, request.Green, request.Blue);
				}
				catch (Exception ex)
				{
					Console.WriteLine("[TracerBuilder][graft] WARNING: цвет пикера не лёг (" + ex.Message + ") - цвет донора.");
				}
			}
			try
			{
				if (request.ShowOwnTracers && TracerLodGate.Find(physicalPath).Count > 0)
				{
					TracerLodGate.Open(physicalPath);
				}
			}
			catch (Exception ex2)
			{
				Console.WriteLine("[TracerBuilder][graft] WARNING: порог «только у противников» не снят (" + ex2.Message + ").");
			}
		}
	}

	internal static int GraftBaseCores(DiffManifest manifest, string patchRoot, string? gtaRoot, bool useCleanBaseline, IEnumerable<string>? componentPaths, Func<byte[], string, byte[]> graft, Action<string>? postProcess, string? debugLogDir, string logTag)
	{
		int num = 0;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in componentPaths ?? Enumerable.Empty<string>())
		{
			hashSet.Add(NormalizePath(item));
		}
		foreach (PatchAction action in manifest.Actions)
		{
			if (action.Type != ActionType.Delete && IsPtfxCorePath(NormalizePath(action.TargetPath)))
			{
				hashSet.Add(NormalizePath(action.TargetPath));
			}
		}
		foreach (string item2 in hashSet)
		{
			string text = Phys(item2);
			if (text == null)
			{
				continue;
			}
			bool flag = File.Exists(text);
			if (!flag && !useCleanBaseline)
			{
				Console.WriteLine($"[{logTag}] {item2}: в патче базы нет - пропуск.");
				continue;
			}
			byte[] array = (useCleanBaseline ? Clean(item2) : null);
			if ((array == null) & flag)
			{
				array = File.ReadAllBytes(text);
			}
			if (array == null)
			{
				Console.WriteLine($"[{logTag}] {item2}: нет ни файла базы, ни чистого ядра - пропуск.");
				continue;
			}
			byte[] bytes = graft(array, item2);
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.WriteAllBytes(text, bytes);
			postProcess?.Invoke(text);
			if (debugLogDir != null)
			{
				TrySaveDiagSnapshot(debugLogDir, "graft_" + SanitizePathSegment(item2) + ".ypt", text);
			}
			PatchCustomizationSupport.UpsertPatchAction(manifest, patchRoot, new PatchWorkspaceFile
			{
				TargetPath = item2,
				PhysicalPath = text,
				ActionType = (flag ? ActionType.Replace : ActionType.Import)
			});
			num++;
		}
		foreach (PatchAction item3 in manifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).ToList())
		{
			string text2 = NormalizePath(item3.TargetPath);
			if (!text2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text3 = Phys(text2);
			if (text3 == null || !File.Exists(text3))
			{
				continue;
			}
			byte[] array2 = null;
			try
			{
				array2 = PatchCustomizationSupport.GetBytesFromArchiveExactPath(text3, "core.ypt");
			}
			catch
			{
			}
			if (array2 == null || array2.Length == 0)
			{
				continue;
			}
			byte[] array3 = graft(array2, text2 + "/core.ypt");
			if (postProcess != null)
			{
				string text4 = Path.Combine(Path.GetTempPath(), "mg_graft_" + Guid.NewGuid().ToString("N") + ".ypt");
				try
				{
					File.WriteAllBytes(text4, array3);
					postProcess(text4);
					array3 = File.ReadAllBytes(text4);
				}
				finally
				{
					try
					{
						File.Delete(text4);
					}
					catch
					{
					}
				}
			}
			bool flag2 = PatchCustomizationSupport.ReplaceFilesInLiveArchive(text3, new List<KeyValuePair<string, byte[]>>
			{
				new KeyValuePair<string, byte[]>("core.ypt", array3)
			}, out int _, out List<string> _);
			Console.WriteLine($"[{logTag}] {text2}: core.ypt внутри архива {(flag2 ? "заменён" : "НЕ заменён")}.");
			if (flag2)
			{
				num++;
			}
		}
		if (num == 0)
		{
			byte[] array4 = Clean("x64/patch/data/effects/ptfx.rpf/core.ypt");
			string text5 = Phys("x64/patch/data/effects/ptfx.rpf/core.ypt");
			if (array4 == null || text5 == null)
			{
				Console.WriteLine("[" + logTag + "] у базы нет ядра, чистое ядро недоступно - пересадка невозможна.");
				return 0;
			}
			int value = manifest.Actions.RemoveAll((PatchAction a) => a.Type == ActionType.Delete && (NormalizePath(a.TargetPath).Equals("x64/patch/data/effects/ptfx.rpf", StringComparison.OrdinalIgnoreCase) || NormalizePath(a.TargetPath).Equals("x64/patch/data/effects/ptfx.rpf/core.ypt", StringComparison.OrdinalIgnoreCase)));
			Directory.CreateDirectory(Path.GetDirectoryName(text5));
			File.WriteAllBytes(text5, graft(array4, "x64/patch/data/effects/ptfx.rpf/core.ypt (ванильное ядро)"));
			postProcess?.Invoke(text5);
			PatchCustomizationSupport.UpsertPatchAction(manifest, patchRoot, new PatchWorkspaceFile
			{
				TargetPath = "x64/patch/data/effects/ptfx.rpf/core.ypt",
				PhysicalPath = text5,
				ActionType = ActionType.Replace
			});
			Console.WriteLine($"[{logTag}] своего ядра у базы нет: ванильное + пересадка донора (снято удалений ptfx.rpf: {value}).");
			num++;
		}
		string[] qualityVariantTargets = QualityVariantTargets;
		foreach (string internalPath in qualityVariantTargets)
		{
			string parentRpf = GetParentRpfPath(internalPath);
			if (!manifest.Actions.Any((PatchAction a) =>
			{
				string text6 = NormalizePath(a.TargetPath);
				return text6.Equals(parentRpf, StringComparison.OrdinalIgnoreCase) || text6.StartsWith(parentRpf + "/", StringComparison.OrdinalIgnoreCase);
			}))
			{
				manifest.Actions.Add(new PatchAction
				{
					Type = ActionType.Delete,
					TargetPath = parentRpf
				});
				Console.WriteLine($"[{logTag}] база не трогает '{parentRpf}' - добавлен Delete (иначе на этом качестве частиц ванильное ядро).");
			}
		}
		return num;
		byte[]? Clean(string tp)
		{
			return PatchCustomizationSupport.GetVanillaBytesForExactPath(gtaRoot, tp);
		}
		string? Phys(string tp)
		{
			return PatchFilePath(patchRoot, tp);
		}
	}

	private static bool ProcessCrossInjectWholeFile(TracerCustomizationRequest request, ComponentInfo tracersInfo, string debugLogDir)
	{
		string donorReduxPath = request.DonorReduxPath;
		Console.WriteLine("[TracerBuilder][CrossInject] Donor: " + donorReduxPath);
		string text = ResolveDonorCoreYpt(donorReduxPath);
		if (text == null)
		{
			text = TryExtractDonorCoreFromNested(donorReduxPath);
		}
		if (text == null || !File.Exists(text))
		{
			throw new FileNotFoundException(Loc.T("error.donorCoreYptNotFound", ("root", donorReduxPath)));
		}
		long length = new FileInfo(text).Length;
		Console.WriteLine($"[TracerBuilder][CrossInject] донорский core.ypt целиком: {text} ({length} b)");
		if (request.UseCleanBaseline)
		{
			Console.WriteLine("[TracerBuilder][CrossInject] UseCleanBaseline: при целиковом переносе эффекты = эффекты донора (для трейсер-паков это ваниль+трейсер).");
		}
		bool flag = false;
		foreach (string item in tracersInfo.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string text2 = NormalizePath(item);
			string text3 = PatchFilePath(request.PatchRootDirectory, text2);
			if (text3 == null)
			{
				continue;
			}
			Console.WriteLine("[TracerBuilder] === Target (whole-file): " + text2 + " ===");
			bool flag2 = File.Exists(text3);
			TextureSnapshot textureSnapshot = null;
			if (!request.InjectDonorBlood)
			{
				Console.WriteLine("[TracerBuilder][CrossInject] возврат крови базы отключён (пересборка ломает донорский файл) - кровь донора остаётся.");
			}
			string directoryName = Path.GetDirectoryName(text3);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.Copy(text, text3, overwrite: true);
			Console.WriteLine($"[TracerBuilder][CrossInject] донор → {text2} (целиком, {length} b)");
			if (textureSnapshot != null)
			{
				Console.WriteLine(TryApplyTextureSnapshotVia2015(text3, textureSnapshot) ? "[TracerBuilder][CrossInject] кровь базы возвращена поверх донора (ptfx_blood_spray)." : "[TracerBuilder][CrossInject] WARNING: вернуть кровь базы не удалось - остаётся донорская.");
			}
			if (request.OverrideColorWithPicker)
			{
				try
				{
					int value = TracerColorPatcher.PatchTracerColor(text3, request.Red, request.Green, request.Blue);
					Console.WriteLine($"[TracerBuilder][CrossInject] пикер: цвет → RGB({request.Red},{request.Green},{request.Blue}), keyframes={value}");
				}
				catch (Exception ex)
				{
					Console.WriteLine("[TracerBuilder][CrossInject] WARNING: перекраска пикером не удалась (" + ex.Message + ") - цвет донора сохранён.");
				}
			}
			try
			{
				List<TracerLodGate.GatedEffect> list = TracerLodGate.Find(text3);
				if (list.Count > 0)
				{
					string text4 = string.Join(", ", list.Select((TracerLodGate.GatedEffect g) => $"{g.Name} {g.LodMin:0.##}..{g.LodMax:0.##} м"));
					if (request.ShowOwnTracers)
					{
						TracerLodGate.Open(text3);
					}
					else
					{
						Console.WriteLine("[TracerBuilder][CrossInject] донор: трейсер только у противников (" + text4 + ") - оставлено как у автора.");
					}
				}
			}
			catch (Exception ex2)
			{
				Console.WriteLine("[TracerBuilder][CrossInject] WARNING: проверка порога «только у противников» не удалась (" + ex2.Message + ") - файл донора как есть.");
			}
			TrySaveDiagSnapshot(debugLogDir, "04_final_wholefile.ypt", text3);
			PatchCustomizationSupport.UpsertPatchAction(request.Manifest, request.PatchRootDirectory, new PatchWorkspaceFile
			{
				TargetPath = text2,
				PhysicalPath = text3,
				ActionType = (flag2 ? ActionType.Replace : ActionType.Import)
			});
			flag = true;
		}
		if (flag)
		{
			EnsureQualityVariantDeletes(request);
		}
		return flag;
	}

	internal static string? TryExtractDonorCoreFromNested(string donorRoot)
	{
		try
		{
			ResolvedComponentMap resolvedComponentMap = TryLoadComponentMap(donorRoot);
			if (resolvedComponentMap?.Components == null || !resolvedComponentMap.Components.TryGetValue("tracers", out ComponentInfo value) || value?.InternalPaths == null || value.InternalPaths.Count == 0)
			{
				return null;
			}
			string fileName = Path.GetFileName(NormalizePath(value.InternalPaths[0]).Replace('/', Path.DirectorySeparatorChar));
			byte[] array = PatchCustomizationSupport.TryFindFileBytesInDir(Path.Combine(donorRoot, "components", "tracers"), fileName);
			if (array == null)
			{
				return null;
			}
			string text = Path.Combine(Path.GetTempPath(), "TracerDonorExtract_" + Guid.NewGuid().ToString("N"));
			string text2 = SafePath.ResolveLeafInside(text, fileName, "core.ypt");
			Directory.CreateDirectory(text);
			File.WriteAllBytes(text2, array);
			Console.WriteLine($"[TracerBuilder][CrossInject] донорский {fileName} извлечён из nested rpf ({array.Length} b)");
			return text2;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[TracerBuilder][CrossInject] nested-извлечение донора не удалось: " + ex.GetType().Name + ": " + ex.Message);
			return null;
		}
	}

	private static void EnsureQualityVariantDeletes(TracerCustomizationRequest request)
	{
		string[] qualityVariantTargets = QualityVariantTargets;
		foreach (string text in qualityVariantTargets)
		{
			string parentRpf = GetParentRpfPath(text);
			string parentPrefix = parentRpf + "/";
			foreach (PatchAction item in request.Manifest.Actions.Where((PatchAction a) => NormalizePath(a.TargetPath).StartsWith(parentPrefix, StringComparison.OrdinalIgnoreCase)).ToList())
			{
				request.Manifest.Actions.Remove(item);
				Console.WriteLine($"[TracerBuilder][CrossInject] удалён конфликтующий экшен {item.Type} '{item.TargetPath}' (родитель {parentRpf} удаляется).");
			}
			string path = Path.Combine(request.PatchRootDirectory, "patch_files", NormalizePath(text).Replace('/', Path.DirectorySeparatorChar));
			if (File.Exists(path))
			{
				try
				{
					File.Delete(path);
				}
				catch
				{
				}
			}
			bool flag = request.Manifest.Actions.Any((PatchAction a) => a.Type == ActionType.Delete && NormalizePath(a.TargetPath).Equals(parentRpf, StringComparison.OrdinalIgnoreCase));
			if (request.Manifest.Actions.Any((PatchAction a) => a.Type != ActionType.Delete && NormalizePath(a.TargetPath).Equals(parentRpf, StringComparison.OrdinalIgnoreCase)))
			{
				foreach (PatchAction item2 in request.Manifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete && NormalizePath(a.TargetPath).Equals(parentRpf, StringComparison.OrdinalIgnoreCase)).ToList())
				{
					request.Manifest.Actions.Remove(item2);
					Console.WriteLine($"[TracerBuilder][CrossInject] снят {item2.Type} целого '{item2.TargetPath}' базы (иначе на этом качестве частиц грузится её core.ypt).");
				}
			}
			if (!flag)
			{
				request.Manifest.Actions.Add(new PatchAction
				{
					Type = ActionType.Delete,
					TargetPath = parentRpf
				});
				Console.WriteLine("[TracerBuilder][CrossInject] добавлен Delete '" + parentRpf + "' (фолбэк игры на ptfx.rpf при любом Particle Quality).");
			}
		}
	}

	private static TextureSnapshot? TrySnapshotTexture(string yptPath, string textureName)
	{
		try
		{
			ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
			particlesFileWrapper_GTA5_pc.Load(yptPath);
			ITextureList textureList = particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures;
			if (textureList == null)
			{
				return null;
			}
			List<ITexture> list = new List<ITexture>();
			foreach (ITexture item in textureList)
			{
				list.Add(item);
			}
			ITexture texture = FindTexture(list, textureName);
			if (texture == null)
			{
				return null;
			}
			byte[] textureData = texture.GetTextureData();
			if (textureData == null || textureData.Length == 0)
			{
				return null;
			}
			return new TextureSnapshot
			{
				Name = textureName,
				Width = texture.Width,
				Height = texture.Height,
				MipMapLevels = texture.MipMapLevels,
				Stride = texture.Stride,
				Format = (uint)texture.Format,
				Data = textureData
			};
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder][CrossInject] снапшот '{textureName}' из {yptPath} не удался: {ex.Message}");
			return null;
		}
	}

	private static TextureSnapshot? TrySnapshotCleanTexture(string? gtaRootPath, string internalPath, string textureName)
	{
		if (string.IsNullOrWhiteSpace(gtaRootPath))
		{
			return null;
		}
		try
		{
			byte[] cleanBytesForExactPath = PatchCustomizationSupport.GetCleanBytesForExactPath(gtaRootPath, internalPath);
			if (cleanBytesForExactPath == null || cleanBytesForExactPath.Length == 0)
			{
				return null;
			}
			string text = Path.Combine(Path.GetTempPath(), "TracerCleanSnap_" + Guid.NewGuid().ToString("N") + ".ypt");
			File.WriteAllBytes(text, cleanBytesForExactPath);
			try
			{
				return TrySnapshotTexture(text, textureName);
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
		catch
		{
			return null;
		}
	}

	private static bool TryApplyTextureSnapshotVia2015(string yptPath, TextureSnapshot snap)
	{
		string text = Path.Combine(Path.GetTempPath(), "TracerBloodRestore_" + Guid.NewGuid().ToString("N"));
		try
		{
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "spec2015");
			Directory.CreateDirectory(text2);
			File.WriteAllText(Path.Combine(text2, snap.Name + ".meta"), string.Join("\n", new int[5]
			{
				snap.Width,
				snap.Height,
				snap.MipMapLevels,
				snap.Stride,
				(int)snap.Format
			}));
			File.WriteAllBytes(Path.Combine(text2, snap.Name + ".bin"), snap.Data);
			string text3 = Path.Combine(text, "out.ypt");
			if (!RunWriter2015(yptPath, text3, text2))
			{
				return false;
			}
			AssertReparseOrThrow(text3);
			File.Copy(text3, yptPath, overwrite: true);
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder][CrossInject] возврат '{snap.Name}' не удался: {ex.GetType().Name}: {ex.Message}");
			return false;
		}
		finally
		{
			TryDeleteDirectory(text);
		}
	}

	private static void ValidateRequest(TracerCustomizationRequest r)
	{
		if (string.IsNullOrWhiteSpace(r.PatchRootDirectory))
		{
			throw new ArgumentException("PatchRootDirectory is required.");
		}
		if (!Directory.Exists(r.PatchRootDirectory))
		{
			throw new DirectoryNotFoundException("PatchRootDirectory not found: " + r.PatchRootDirectory);
		}
		if (r.Manifest == null)
		{
			throw new ArgumentException("Manifest is required.");
		}
		switch (r.Scenario)
		{
		case TracerScenario.MasterTexture:
		{
			if (string.IsNullOrWhiteSpace(r.ModelDirectory) || !Directory.Exists(r.ModelDirectory))
			{
				throw new DirectoryNotFoundException("MasterTexture: ModelDirectory not found: " + r.ModelDirectory);
			}
			string text = Path.Combine(r.ModelDirectory, "ptfx_bullet_tracer.dds");
			if (!File.Exists(text))
			{
				throw new FileNotFoundException("MasterTexture: main DDS not found: " + text);
			}
			break;
		}
		case TracerScenario.CrossInject:
			if (string.IsNullOrWhiteSpace(r.DonorReduxPath) || !Directory.Exists(r.DonorReduxPath))
			{
				throw new DirectoryNotFoundException("CrossInject: DonorReduxPath not found: " + r.DonorReduxPath);
			}
			break;
		default:
			throw new ArgumentOutOfRangeException("Scenario");
		case TracerScenario.NoOpSaveTest:
		case TracerScenario.CwNoOpSaveTest:
		case TracerScenario.ColorOnly:
			break;
		}
	}

	private static ResolvedComponentMap? TryLoadComponentMap(string reduxRoot)
	{
		string text = Path.Combine(reduxRoot, "component_map.json");
		if (!File.Exists(text))
		{
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(text), JsonOpts);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[TracerBuilder] Ошибка чтения " + text + ": " + ex.Message);
			return null;
		}
	}

	internal static string? ResolveDonorCoreYpt(string donorRoot)
	{
		try
		{
			string path = Path.Combine(donorRoot, "components", "tracers");
			string text = (Directory.Exists(path) ? Directory.EnumerateFiles(path, "*.ypt", SearchOption.AllDirectories).FirstOrDefault() : null);
			if (text == null)
			{
				ResolvedComponentMap resolvedComponentMap = TryLoadComponentMap(donorRoot);
				if (resolvedComponentMap?.Components != null && resolvedComponentMap.Components.TryGetValue("tracers", out ComponentInfo value) && value?.InternalPaths != null)
				{
					foreach (string internalPath in value.InternalPaths)
					{
						string text2 = PatchFilePath(donorRoot, NormalizePath(internalPath));
						if (text2 != null && File.Exists(text2))
						{
							text = text2;
							break;
						}
					}
				}
			}
			if (text != null && File.Exists(text))
			{
				Console.WriteLine("[TracerBuilder][CrossInject] донорский core.ypt для переноса: " + text);
				return text;
			}
			return null;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[TracerBuilder][CrossInject] резолв донорского core.ypt не удался: " + ex.GetType().Name + ": " + ex.Message);
			return null;
		}
	}

	private static DonorTextures PrepareDonorTextures(TracerCustomizationRequest request, string debugLogDir)
	{
		string donorReduxPath = request.DonorReduxPath;
		Console.WriteLine("[TracerBuilder][CrossInject] Donor: " + donorReduxPath);
		string coreYptPath = ResolveDonorCoreYpt(donorReduxPath);
		List<TracerComponentTextures.DumpedTexture> list = TracerComponentTextures.TryReadDumped(Path.Combine(donorReduxPath, "components", "tracers"));
		if (list != null)
		{
			Console.WriteLine($"[TracerBuilder][CrossInject] донор имеет пред-извлечённые DDS ({list.Count}) - читаю из tracers.zip");
			DonorTextures donorTextures = BuildDonorTexturesFromDump(list);
			if (donorTextures.Main == null)
			{
				throw new InvalidOperationException(Loc.T("error.donorDumpNoTexture", ("texture", "ptfx_bullet_tracer")));
			}
			donorTextures.CoreYptPath = coreYptPath;
			return donorTextures;
		}
		Console.WriteLine("[TracerBuilder][CrossInject] пред-извлечённых DDS нет - fallback на live-извлечение из core.ypt (старый редукс)");
		ResolvedComponentMap resolvedComponentMap = TryLoadComponentMap(donorReduxPath);
		if (resolvedComponentMap?.Components == null || !resolvedComponentMap.Components.TryGetValue("tracers", out ComponentInfo value) || value == null || !value.IsFound || value.InternalPaths == null || value.InternalPaths.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.donorNoTracersComponent", ("root", donorReduxPath)));
		}
		string text = NormalizePath(value.InternalPaths[0]);
		string text2 = SafePath.ResolveInside(Path.Combine(donorReduxPath, "patch_files"), text, "core.ypt");
		Console.WriteLine("[TracerBuilder][CrossInject] Donor core.ypt: " + text2);
		string text3 = (File.Exists(text2) ? text2 : null);
		if (text3 == null)
		{
			Console.WriteLine("[TracerBuilder][CrossInject] flat donor core.ypt не найден, ищу в nested rpf " + donorReduxPath + "/components/tracers");
			string text4 = Path.Combine(donorReduxPath, "components", "tracers");
			string fileName = Path.GetFileName(text.Replace('/', Path.DirectorySeparatorChar));
			byte[] array = PatchCustomizationSupport.TryFindFileBytesInDir(text4, fileName);
			if (array == null)
			{
				throw new FileNotFoundException(Loc.T("error.donorFileNotFoundAnywhere", ("file", fileName), ("flat", text2), ("nested", text4)));
			}
			string text5 = Path.Combine(Path.GetTempPath(), "TracerDonorExtract_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text5);
			text3 = SafePath.ResolveLeafInside(text5, fileName, "core.ypt");
			File.WriteAllBytes(text3, array);
			Console.WriteLine($"[TracerBuilder][CrossInject] extracted donor {fileName} from nested rpf to {text3} ({array.Length} b)");
		}
		ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
		particlesFileWrapper_GTA5_pc.Load(text3);
		ITextureList textureList = particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures;
		if (textureList == null || textureList.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.donorCoreYptEmptyTextures", ("path", text2)));
		}
		string text6 = Path.Combine(Path.GetTempPath(), "TracerDonor_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text6);
		List<ITexture> list2 = new List<ITexture>();
		foreach (ITexture item in textureList)
		{
			list2.Add(item);
		}
		DonorTexture donorTexture = ExtractDonorTexture(list2, "ptfx_bullet_tracer", text6, debugLogDir, required: true);
		DonorTexture heat = ExtractDonorTexture(list2, "ptfx_bullet_tacer_heat", text6, debugLogDir, required: false);
		DonorTexture rg = ExtractDonorTexture(list2, "ptfx_bullet_tracer_rg", text6, debugLogDir, required: false);
		DonorTexture blood = ExtractDonorTexture(list2, "ptfx_blood_spray", text6, debugLogDir, required: false);
		if (donorTexture == null)
		{
			throw new InvalidOperationException(Loc.T("error.donorNoTexture", ("texture", "ptfx_bullet_tracer")));
		}
		return new DonorTextures
		{
			Main = donorTexture,
			Heat = heat,
			Rg = rg,
			Blood = blood,
			CoreYptPath = coreYptPath
		};
	}

	private static DonorTextures BuildDonorTexturesFromDump(List<TracerComponentTextures.DumpedTexture> dumped)
	{
		return new DonorTextures
		{
			Main = Map("ptfx_bullet_tracer"),
			Heat = Map("ptfx_bullet_tacer_heat"),
			Rg = Map("ptfx_bullet_tracer_rg"),
			Blood = Map("ptfx_blood_spray")
		};
		DonorTexture? Map(string name)
		{
			TracerComponentTextures.DumpedTexture dumpedTexture = dumped.FirstOrDefault((TracerComponentTextures.DumpedTexture x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (dumpedTexture == null)
			{
				return null;
			}
			return new DonorTexture
			{
				Name = dumpedTexture.Name,
				DdsPath = dumpedTexture.DdsPath,
				Width = dumpedTexture.Width,
				Height = dumpedTexture.Height,
				MipMapLevels = dumpedTexture.MipMapLevels,
				Stride = dumpedTexture.Stride,
				Format = dumpedTexture.Format,
				RawData = dumpedTexture.RawData
			};
		}
	}

	private static DonorTexture? ExtractDonorTexture(List<ITexture> donorTextures, string name, string donorTempDir, string debugLogDir, bool required)
	{
		ITexture texture = FindTexture(donorTextures, name);
		if (texture == null)
		{
			string value = (required ? "WARNING" : "info");
			Console.WriteLine($"[TracerBuilder][CrossInject] {value}: donor не имеет '{name}' - skip");
			return null;
		}
		byte[] textureData;
		try
		{
			textureData = texture.GetTextureData();
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder][CrossInject] WARNING: '{name}' GetTextureData упал ({ex.GetType().Name}) - skip");
			return null;
		}
		string ddsPath = null;
		if (IsTextureDataSane(texture))
		{
			try
			{
				string text = Path.Combine(donorTempDir, name + ".dds");
				DDSIO.SaveTextureData(texture, text);
				ddsPath = text;
				CopyDebugArtifact(text, debugLogDir, "donor_" + name + ".dds");
				Console.WriteLine($"[TracerBuilder][CrossInject] extracted donor '{name}' → DDS (W={texture.Width} H={texture.Height} {texture.Format} mips={texture.MipMapLevels})");
			}
			catch (Exception ex2)
			{
				Console.WriteLine($"[TracerBuilder][CrossInject] WARNING: '{name}' SaveTextureData упал ({ex2.GetType().Name}) - оставляем только сырые байты для fallback");
			}
		}
		else
		{
			Console.WriteLine($"[TracerBuilder][CrossInject] WARNING: '{name}' мип-чейн битый (данных {textureData.LongLength} б) - DDS не пишем, только сырые байты для fallback");
		}
		return new DonorTexture
		{
			Name = name,
			DdsPath = ddsPath,
			Width = texture.Width,
			Height = texture.Height,
			MipMapLevels = texture.MipMapLevels,
			Stride = texture.Stride,
			Format = texture.Format,
			RawData = textureData
		};
	}

	private static bool ProcessTarget(TracerCustomizationRequest request, string internalPath, string physicalPath, string debugLogDir, DonorTextures? donorDds)
	{
		string text = Path.Combine(Path.GetTempPath(), "TracerPatch_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			if (request.UseCleanBaseline && request.Scenario == TracerScenario.CrossInject)
			{
				TryStageCleanBaseline(request, internalPath, physicalPath);
			}
			ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
			particlesFileWrapper_GTA5_pc.Load(physicalPath);
			ITextureList textureList = particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures;
			if (textureList == null || textureList.Count == 0)
			{
				Console.WriteLine("[TracerBuilder] " + internalPath + ": TextureDictionary пустой - skip. Возможно файл битый (известный баг RpfDiffEngine на RSC7 - отдельная задача).");
				return false;
			}
			List<ITexture> list = new List<ITexture>();
			foreach (ITexture item in textureList)
			{
				list.Add(item);
			}
			WriteSimpleTextureDump(debugLogDir, internalPath, list);
			TrySaveDiagSnapshot(debugLogDir, "01_source.ypt", physicalPath);
			try
			{
				string fileName = Path.Combine(debugLogDir, "02_ragelib_noop.ypt");
				particlesFileWrapper_GTA5_pc.Save(fileName);
				Console.WriteLine($"[TracerBuilder][DIAG] saved 02_ragelib_noop.ypt ({new FileInfo(fileName).Length} bytes)");
			}
			catch (Exception ex)
			{
				Console.WriteLine("[TracerBuilder][DIAG] 02_ragelib_noop save failed: " + ex.Message);
			}
			bool flag = ApplyScenario(request, list, text, debugLogDir, donorDds);
			if (!flag)
			{
				Console.WriteLine("[TracerBuilder] Сценарий не внёс изменений - skip save.");
				return false;
			}
			Console.WriteLine($"[TracerBuilder][DIAG] ApplyScenario returned anyChange={flag}. Next: Save → 04_final.ypt");
			string text2 = Path.Combine(text, "core_modded.ypt");
			if (!TrySaveVia2015Writer(list, physicalPath, text2, text))
			{
				Console.WriteLine("[TracerBuilder] WARNING: 2015-writer недоступен/упал - fallback на форк .Save. ИГРА МОЖЕТ ЗАБРАКОВАТЬ core.ypt (ERR_GEN_INVALID)! Проверь staging YptWriter2015.");
				particlesFileWrapper_GTA5_pc.Save(text2);
			}
			VerifyRsc7HeaderOrWarn(text2);
			AssertReparseOrThrow(text2);
			File.Copy(text2, physicalPath, overwrite: true);
			long length = new FileInfo(physicalPath).Length;
			Console.WriteLine($"[TracerBuilder] → {physicalPath} ({length} bytes)");
			ApplyImportTracerColorIfNeeded(request, physicalPath, donorDds);
			TrySaveDiagSnapshot(debugLogDir, "04_final.ypt", physicalPath);
			Console.WriteLine("[TracerBuilder][DIAG] snapshots saved to " + debugLogDir);
			PatchCustomizationSupport.UpsertPatchAction(request.Manifest, request.PatchRootDirectory, new PatchWorkspaceFile
			{
				TargetPath = internalPath,
				PhysicalPath = physicalPath,
				ActionType = ActionType.Replace
			});
			return true;
		}
		catch (Exception ex2)
		{
			Console.WriteLine($"[TracerBuilder] Ошибка обработки {internalPath}: {ex2.GetType().Name}: {ex2.Message}");
			Console.WriteLine(ex2.StackTrace);
			return false;
		}
		finally
		{
			TryDeleteDirectory(text);
		}
	}

	private static bool ProcessTargetColorPatch(TracerCustomizationRequest request, string internalPath, string physicalPath)
	{
		try
		{
			if (TracerColorPatcher.PatchTracerColor(physicalPath, request.Red, request.Green, request.Blue) == 0)
			{
				Console.WriteLine("[TracerBuilder] ColorOnly: " + internalPath + " - нечего красить, skip.");
				return false;
			}
			PatchCustomizationSupport.UpsertPatchAction(request.Manifest, request.PatchRootDirectory, new PatchWorkspaceFile
			{
				TargetPath = internalPath,
				PhysicalPath = physicalPath,
				ActionType = ActionType.Replace
			});
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder] ColorOnly: ошибка перекраски {internalPath}: {ex.GetType().Name}: {ex.Message}");
			return false;
		}
	}

	private static void ApplyImportTracerColorIfNeeded(TracerCustomizationRequest request, string physicalPath, DonorTextures? donorDds)
	{
		if (request.Scenario != TracerScenario.CrossInject)
		{
			return;
		}
		string text = donorDds?.CoreYptPath;
		if (!string.IsNullOrEmpty(text) && File.Exists(text))
		{
			try
			{
				TracerColorPatcher.TransferDonorTracerRules(physicalPath, text);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[TracerBuilder] CrossInject: перенос плотности донора не удался ({ex.GetType().Name}: {ex.Message}) - текстуры/цвет применятся, плотность базовая.");
			}
		}
		(byte, byte, byte)? tuple;
		if (request.OverrideColorWithPicker)
		{
			tuple = (request.Red, request.Green, request.Blue);
		}
		else
		{
			tuple = ((!string.IsNullOrEmpty(text) && File.Exists(text)) ? TracerColorPatcher.TryReadDominantTracerColor(text) : (((byte, byte, byte)?)null));
		}
		if (tuple.HasValue)
		{
			try
			{
				int value = TracerColorPatcher.PatchTracerColor(physicalPath, tuple.Value.Item1, tuple.Value.Item2, tuple.Value.Item3);
				Console.WriteLine($"[TracerBuilder] CrossInject: цвет всех трейсеров → RGB({tuple.Value.Item1},{tuple.Value.Item2},{tuple.Value.Item3}) ({(request.OverrideColorWithPicker ? "пикер" : "донор")}), keyframes={value}");
				return;
			}
			catch (Exception ex2)
			{
				Console.WriteLine($"[TracerBuilder] CrossInject: гарантированная перекраска не удалась ({ex2.GetType().Name}: {ex2.Message}).");
				return;
			}
		}
		Console.WriteLine("[TracerBuilder] CrossInject: цвет не определён (нет донорского ypt, override off) - цвет базовый.");
	}

	private static bool ProcessTargetWithCodeWalker(string internalPath, string physicalPath, string debugLogDir)
	{
		try
		{
			Console.WriteLine("[TracerBuilder][CW] Load (CodeWalker): " + physicalPath);
			byte[] array = File.ReadAllBytes(physicalPath);
			long value = array.LongLength;
			YptFile yptFile = new YptFile();
			yptFile.Load(array);
			ParticleEffectsList ptfxList = yptFile.PtfxList;
			int value2 = (ptfxList?.TextureDictionary)?.Textures?.data_items?.Length ?? (-1);
			Console.WriteLine($"[TracerBuilder][CW] PtfxList != null: {ptfxList != null}, TextureDictionary.Textures.Count: {value2}");
			Console.WriteLine("[TracerBuilder][CW] Save без изменений...");
			byte[] array2 = yptFile.Save();
			long value3 = array2.LongLength;
			File.WriteAllBytes(physicalPath, array2);
			Console.WriteLine($"[TracerBuilder][CW] Written: {physicalPath} (in={value} bytes, out={value3} bytes)");
			VerifyRsc7HeaderOrWarn(physicalPath);
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder][CW] Ошибка при CodeWalker round-trip {internalPath}: {ex.GetType().Name}: {ex.Message}");
			Console.WriteLine(ex.StackTrace);
			return false;
		}
	}

	private static bool ApplyScenario(TracerCustomizationRequest request, List<ITexture> textures, string tempDir, string debugLogDir, DonorTextures? donorDds)
	{
		return request.Scenario switch
		{
			TracerScenario.NoOpSaveTest => ApplyNoOp(textures), 
			TracerScenario.ColorOnly => ApplyColorOnly(request, textures, tempDir, debugLogDir), 
			TracerScenario.MasterTexture => ApplyMasterTexture(request, textures, tempDir, debugLogDir), 
			TracerScenario.CrossInject => ApplyCrossInject(request, textures, tempDir, debugLogDir, donorDds), 
			_ => throw new ArgumentOutOfRangeException(), 
		};
	}

	private static bool ApplyNoOp(List<ITexture> textures)
	{
		Console.WriteLine($"[TracerBuilder][NoOpSaveTest] Textures in ypt: {textures.Count}. " + "Save будет вызван БЕЗ модификации текстур.");
		return true;
	}

	private static bool ApplyColorOnly(TracerCustomizationRequest request, List<ITexture> textures, string tempDir, string debugLogDir)
	{
		ITexture texture = FindTexture(textures, "ptfx_bullet_tracer");
		if (texture == null)
		{
			Console.WriteLine("[TracerBuilder] ColorOnly: ptfx_bullet_tracer не найдена - skip");
			return false;
		}
		string text = Path.Combine(tempDir, "ptfx_bullet_tracer_src.dds");
		DDSIO.SaveTextureData(texture, text);
		CopyDebugArtifact(text, debugLogDir, "ptfx_bullet_tracer_0_source.dds");
		string fileName = RecolorDds(text, texture.Format.ToString(), tempDir, debugLogDir, "ptfx_bullet_tracer", request.Red, request.Green, request.Blue);
		DDSIO.LoadTextureData(texture, fileName);
		Console.WriteLine($"[TracerBuilder] ColorOnly: {"ptfx_bullet_tracer"} recolored → RGB({request.Red},{request.Green},{request.Blue})");
		return true;
	}

	private static bool ApplyMasterTexture(TracerCustomizationRequest request, List<ITexture> textures, string tempDir, string debugLogDir)
	{
		bool flag = false;
		string text = ResolveModelTexturePath(request.ModelDirectory, "ptfx_bullet_tracer");
		if (text != null)
		{
			ITexture texture = FindTexture(textures, "ptfx_bullet_tracer");
			if (texture == null)
			{
				Console.WriteLine("[TracerBuilder] MasterTexture: ptfx_bullet_tracer нет в core.ypt - skip");
			}
			else
			{
				string fileName = RecolorDds(text, texture.Format.ToString(), tempDir, debugLogDir, "ptfx_bullet_tracer", request.Red, request.Green, request.Blue);
				DDSIO.LoadTextureData(texture, fileName);
				Console.WriteLine($"[TracerBuilder] MasterTexture: {"ptfx_bullet_tracer"} ← {text} + recolor");
				flag = true;
			}
		}
		flag |= ReplaceFromFileAsIs(textures, request.ModelDirectory, "ptfx_bullet_tacer_heat", debugLogDir);
		return flag | ReplaceFromFileAsIs(textures, request.ModelDirectory, "ptfx_bullet_tracer_rg", debugLogDir);
	}

	private static bool ApplyCrossInject(TracerCustomizationRequest request, List<ITexture> textures, string tempDir, string debugLogDir, DonorTextures donorDds)
	{
		bool flag = false;
		if (donorDds.Main != null)
		{
			ITexture texture = FindTexture(textures, "ptfx_bullet_tracer");
			if (texture == null)
			{
				Console.WriteLine("[TracerBuilder] CrossInject: ptfx_bullet_tracer нет в target core.ypt - skip");
			}
			else if (donorDds.Main.DdsPath != null)
			{
				string ddsPath = RecolorDds(donorDds.Main.DdsPath, texture.Format.ToString(), tempDir, debugLogDir, "ptfx_bullet_tracer", request.Red, request.Green, request.Blue);
				if (InjectFromDds(texture, ddsPath, donorDds.Main, "ptfx_bullet_tracer + recolor"))
				{
					flag = true;
				}
			}
			else
			{
				Console.WriteLine("[TracerBuilder] CrossInject: ptfx_bullet_tracer донорский DDS недоступен - прямое копирование без перекраски (fallback)");
				if (InjectDirect(texture, donorDds.Main, "ptfx_bullet_tracer"))
				{
					flag = true;
				}
			}
		}
		flag |= InjectAsIs(textures, "ptfx_bullet_tacer_heat", donorDds.Heat);
		flag |= InjectAsIs(textures, "ptfx_bullet_tracer_rg", donorDds.Rg);
		if (request.InjectDonorBlood)
		{
			flag |= InjectAsIs(textures, "ptfx_blood_spray", donorDds.Blood);
		}
		else if (donorDds.Blood != null)
		{
			Console.WriteLine("[TracerBuilder] CrossInject: ptfx_blood_spray у донора есть, но InjectDonorBlood=false - не трогаем кровь базы");
		}
		return flag;
	}

	private static bool InjectAsIs(List<ITexture> textures, string name, DonorTexture? donor)
	{
		if (donor == null)
		{
			return false;
		}
		ITexture texture = FindTexture(textures, name);
		if (texture == null)
		{
			Console.WriteLine("[TracerBuilder] CrossInject: " + name + " нет в target core.ypt - skip");
			return false;
		}
		if (donor.DdsPath != null)
		{
			return InjectFromDds(texture, donor.DdsPath, donor, name);
		}
		Console.WriteLine("[TracerBuilder] CrossInject: " + name + " донорский DDS недоступен - прямое копирование (fallback)");
		return InjectDirect(texture, donor, name);
	}

	private static bool InjectFromDds(ITexture targetTex, string ddsPath, DonorTexture donor, string label)
	{
		try
		{
			DDSIO.LoadTextureData(targetTex, ddsPath);
			Console.WriteLine("[TracerBuilder] CrossInject: " + label + " ← donor (DDS)");
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder] CrossInject: {label} DDS load FAILED ({ex.GetType().Name}: {ex.Message}) - прямое копирование в память");
			return InjectDirect(targetTex, donor, label);
		}
	}

	private static bool InjectDirect(ITexture targetTex, DonorTexture donor, string label)
	{
		try
		{
			targetTex.Reset(donor.Width, donor.Height, donor.MipMapLevels, donor.Stride, donor.Format);
			targetTex.SetTextureData(donor.RawData);
			Console.WriteLine($"[TracerBuilder] CrossInject: {label} ← donor (direct memory copy, {donor.RawData.Length} b)");
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder] CrossInject: {label} direct copy FAILED ({ex.GetType().Name}: {ex.Message}) - skip");
			return false;
		}
	}

	private static bool IsTextureDataSane(ITexture tex)
	{
		long num = 0L;
		int num2 = tex.Width;
		int num3 = tex.Height;
		for (int i = 0; i < tex.MipMapLevels; i++)
		{
			long num4;
			switch (tex.Format)
			{
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_DXT1:
				num4 = (long)(Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4)) * 8L;
				break;
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_BC7:
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_ATI2:
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_DXT3:
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_DXT5:
				num4 = (long)(Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4)) * 16L;
				break;
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_ATI1:
				num4 = (long)(Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4)) * 8L;
				break;
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_A8R8G8B8:
				num4 = (long)num2 * (long)num3 * 4;
				break;
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_A8:
			case RageLib.ResourceWrappers.TextureFormat.D3DFMT_L8:
				num4 = (long)num2 * (long)num3;
				break;
			default:
				num4 = -1L;
				break;
			}
			long num5 = num4;
			if (num5 < 0)
			{
				return true;
			}
			num += num5;
			num2 = Math.Max(1, num2 / 2);
			num3 = Math.Max(1, num3 / 2);
		}
		try
		{
			return tex.GetTextureData().LongLength == num;
		}
		catch
		{
			return false;
		}
	}

	private static bool ReplaceFromFileAsIs(List<ITexture> textures, string sourceDir, string textureName, string debugLogDir)
	{
		string text = ResolveModelTexturePath(sourceDir, textureName);
		if (text == null)
		{
			return false;
		}
		ITexture texture = FindTexture(textures, textureName);
		if (texture == null)
		{
			Console.WriteLine("[TracerBuilder] " + textureName + " нет в core.ypt - skip");
			return false;
		}
		DDSIO.LoadTextureData(texture, text);
		CopyDebugArtifact(text, debugLogDir, textureName + "_used.dds");
		Console.WriteLine($"[TracerBuilder] {textureName} ← {text} (as-is)");
		return true;
	}

	private static string RecolorDds(string sourceDdsPath, string originalFormat, string tempDir, string debugLogDir, string textureName, byte red, byte green, byte blue)
	{
		string text = Path.Combine(tempDir, textureName + "_1_original.png");
		string text2 = Path.Combine(tempDir, textureName + "_2_recolored.png");
		string text3 = Path.Combine(tempDir, textureName + "_3_final.dds");
		using (MagickImage magickImage = new MagickImage(sourceDdsPath))
		{
			magickImage.Write(text);
		}
		CopyDebugArtifact(text, debugLogDir, textureName + "_1_original.png");
		Color color = Color.FromArgb(255, red, green, blue);
		using (Bitmap bitmap = new Bitmap(text))
		{
			for (int i = 0; i < bitmap.Height; i++)
			{
				for (int j = 0; j < bitmap.Width; j++)
				{
					Color pixel = bitmap.GetPixel(j, i);
					if (pixel.A != 0)
					{
						float num = (float)(pixel.R + pixel.G + pixel.B) / 765f;
						int red2 = ClampToByte((float)(int)color.R * num);
						int green2 = ClampToByte((float)(int)color.G * num);
						int blue2 = ClampToByte((float)(int)color.B * num);
						bitmap.SetPixel(j, i, Color.FromArgb(pixel.A, red2, green2, blue2));
					}
				}
			}
			bitmap.Save(text2, ImageFormat.Png);
		}
		CopyDebugArtifact(text2, debugLogDir, textureName + "_2_recolored.png");
		using (MagickImage magickImage2 = new MagickImage(text2))
		{
			string value = PickDdsCompression(originalFormat);
			magickImage2.Settings.SetDefine(MagickFormat.Dds, "compression", value);
			magickImage2.Write(text3);
		}
		CopyDebugArtifact(text3, debugLogDir, textureName + "_3_final.dds");
		return text3;
	}

	private static string PickDdsCompression(string originalFormat)
	{
		if (originalFormat.IndexOf("DXT1", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "dxt1";
		}
		if (originalFormat.IndexOf("DXT5", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "dxt5";
		}
		if (originalFormat.IndexOf("A8R8G8B8", StringComparison.OrdinalIgnoreCase) >= 0 || originalFormat.IndexOf("ARGB", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "none";
		}
		return "dxt5";
	}

	private static ITexture? FindTexture(IEnumerable<ITexture> textures, string name)
	{
		return textures.FirstOrDefault((ITexture t) => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	private static string? ResolveModelTexturePath(string modelDir, string textureName)
	{
		string text = Path.Combine(modelDir, textureName + ".dds");
		if (File.Exists(text))
		{
			return text;
		}
		if (textureName.Equals("ptfx_bullet_tacer_heat", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = Path.Combine(modelDir, "ptfx_bullet_tracer_heat.dds");
			if (File.Exists(text2))
			{
				return text2;
			}
		}
		return null;
	}

	private static string NormalizePath(string path)
	{
		return (path ?? "").Replace('\\', '/').TrimStart('/');
	}

	private static string? PatchFilePath(string patchRoot, string internalPath)
	{
		if (SafePath.TryResolveInside(Path.Combine(patchRoot, "patch_files"), internalPath, out string fullPath, out string error))
		{
			return fullPath;
		}
		Console.WriteLine($"[TracerBuilder] WARN: путь '{internalPath}' отклонён ({error}) - пропуск.");
		return null;
	}

	private static int ClampToByte(double v)
	{
		if (!(v < 0.0))
		{
			if (!(v > 255.0))
			{
				return (int)v;
			}
			return 255;
		}
		return 0;
	}

	private static void CopyDebugArtifact(string sourcePath, string debugLogDir, string fileName)
	{
		if (!File.Exists(sourcePath))
		{
			return;
		}
		try
		{
			File.Copy(sourcePath, Path.Combine(debugLogDir, fileName), overwrite: true);
		}
		catch
		{
		}
	}

	private static string SanitizePathSegment(string v)
	{
		char[] invalid = Path.GetInvalidFileNameChars();
		return string.Concat(v.Select((char ch) => (!Enumerable.Contains(invalid, ch)) ? ch : '_'));
	}

	private static void TryDeleteDirectory(string path)
	{
		if (!Directory.Exists(path))
		{
			return;
		}
		try
		{
			Directory.Delete(path, recursive: true);
		}
		catch
		{
		}
	}

	private static void PruneOldDebugRuns(string debugRoot, int keep)
	{
		try
		{
			foreach (string item in Directory.GetDirectories(debugRoot, "Tracers_*").OrderByDescending((string d) => Path.GetFileName(d), StringComparer.Ordinal).Skip(keep))
			{
				TryDeleteDirectory(item);
			}
		}
		catch
		{
		}
	}

	private static void TrySaveDiagSnapshot(string debugLogDir, string snapshotName, string sourcePath)
	{
		try
		{
			if (File.Exists(sourcePath))
			{
				string text = Path.Combine(debugLogDir, snapshotName);
				File.Copy(sourcePath, text, overwrite: true);
				long length = new FileInfo(text).Length;
				Console.WriteLine($"[TracerBuilder][DIAG] {snapshotName}: {length} bytes  ({sourcePath})");
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[TracerBuilder][DIAG] failed to save " + snapshotName + ": " + ex.Message);
		}
	}

	private static void TryStageCleanBaseline(TracerCustomizationRequest request, string internalPath, string physicalPath)
	{
		if (string.IsNullOrWhiteSpace(request.GtaRootPath))
		{
			Console.WriteLine("[TracerBuilder][baseline] GtaRootPath пуст - чистый baseline недоступен, используем текущую цель из patch_files.");
			return;
		}
		try
		{
			byte[] array = PatchCustomizationSupport.GetCleanBytesForExactPath(request.GtaRootPath, internalPath);
			if (array == null || array.Length == 0)
			{
				array = PatchCustomizationSupport.GetCleanOriginalBytes(request.GtaRootPath, new List<string> { internalPath });
			}
			if (array == null || array.Length == 0)
			{
				Console.WriteLine("[TracerBuilder][baseline] чистый core.ypt не найден в update.rpf для '" + internalPath + "' - используем текущую цель из patch_files.");
				return;
			}
			File.WriteAllBytes(physicalPath, array);
			Console.WriteLine($"[TracerBuilder][baseline] цель заменена на чистый baseline из update.rpf ({array.Length} b)");
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder][baseline] не удалось получить чистый baseline ({ex.GetType().Name}: {ex.Message}) - используем текущую цель.");
		}
	}

	private static bool TrySaveVia2015Writer(List<ITexture> textures, string originalYptPath, string outYpt, string tempDir)
	{
		if (ResolveWriter2015Exe() == null)
		{
			Console.WriteLine("[TracerBuilder][2015] YptWriter2015.exe не найден в output - fallback на форк .Save");
			return false;
		}
		string text = Path.Combine(tempDir, "spec2015");
		Directory.CreateDirectory(text);
		int num = 0;
		string[] canonicalTextureNames = CanonicalTextureNames;
		foreach (string text2 in canonicalTextureNames)
		{
			ITexture texture = FindTexture(textures, text2);
			if (texture != null)
			{
				byte[] textureData;
				try
				{
					textureData = texture.GetTextureData();
				}
				catch
				{
					continue;
				}
				if (textureData != null && textureData.Length != 0)
				{
					File.WriteAllText(Path.Combine(text, text2 + ".meta"), string.Join("\n", new int[5]
					{
						texture.Width,
						texture.Height,
						texture.MipMapLevels,
						texture.Stride,
						(int)texture.Format
					}));
					File.WriteAllBytes(Path.Combine(text, text2 + ".bin"), textureData);
					num++;
				}
			}
		}
		if (num == 0)
		{
			Console.WriteLine("[TracerBuilder][2015] нет канонических текстур для spec - fallback");
			return false;
		}
		bool flag = RunWriter2015(originalYptPath, outYpt, text);
		if (flag)
		{
			Console.WriteLine($"[TracerBuilder][2015] OK ({num} текстур)");
		}
		return flag;
	}

	private static bool RunWriter2015(string originalYptPath, string outYpt, string specDir)
	{
		string text = ResolveWriter2015Exe();
		if (text == null)
		{
			Console.WriteLine("[TracerBuilder][2015] YptWriter2015.exe не найден в output - fallback");
			return false;
		}
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(text)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true,
				ArgumentList = { originalYptPath, outYpt, specDir }
			});
			string text2 = process.StandardOutput.ReadToEnd();
			string text3 = process.StandardError.ReadToEnd();
			if (!process.WaitForExit(120000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				Console.WriteLine("[TracerBuilder][2015] хелпер завис (>120с) - fallback");
				return false;
			}
			if (process.ExitCode != 0)
			{
				Console.WriteLine($"[TracerBuilder][2015] хелпер FAILED exit={process.ExitCode}: {text3.Trim()} {text2.Trim()}");
				return false;
			}
			if (!File.Exists(outYpt) || new FileInfo(outYpt).Length == 0L)
			{
				Console.WriteLine("[TracerBuilder][2015] хелпер exit=0 но out.ypt пуст/нет - fallback");
				return false;
			}
			if (!string.IsNullOrWhiteSpace(text2))
			{
				Console.WriteLine("[TracerBuilder][2015] " + text2.Trim());
			}
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[TracerBuilder][2015] запуск хелпера упал: {ex.GetType().Name}: {ex.Message} - fallback");
			return false;
		}
	}

	private static string? ResolveWriter2015Exe()
	{
		string[] array = new string[2]
		{
			Path.Combine(AppContext.BaseDirectory, "YptWriter2015", "YptWriter2015.exe"),
			Path.Combine(AppContext.BaseDirectory, "Tools", "YptWriter2015", "YptWriter2015.exe")
		};
		foreach (string text in array)
		{
			if (File.Exists(text))
			{
				return text;
			}
		}
		return null;
	}

	private static void AssertReparseOrThrow(string yptPath)
	{
		int valueOrDefault;
		try
		{
			ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
			particlesFileWrapper_GTA5_pc.Load(yptPath);
			valueOrDefault = (particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures?.Count).GetValueOrDefault();
		}
		catch (Exception ex)
		{
			throw new InvalidOperationException(Loc.T("error.postSaveReparseFailed", ("reason", ex.GetType().Name + ": " + ex.Message)), ex);
		}
		if (valueOrDefault == 0)
		{
			throw new InvalidOperationException(Loc.T("error.postSaveReparseEmptyTextures"));
		}
		Console.WriteLine($"[TracerBuilder] post-save reparse OK: textures={valueOrDefault}");
	}

	private static void VerifyRsc7HeaderOrWarn(string path)
	{
		try
		{
			byte[] array = new byte[16];
			using (FileStream fileStream = File.OpenRead(path))
			{
				fileStream.Read(array, 0, 16);
			}
			uint num = BitConverter.ToUInt32(array, 0);
			uint value = BitConverter.ToUInt32(array, 4);
			if (num != 927159122)
			{
				Console.WriteLine($"[TracerBuilder] WARNING: {path} magic 0x{num:X8} != RSC7");
			}
			else
			{
				Console.WriteLine($"[TracerBuilder] Header OK: magic=RSC7 version={value}");
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[TracerBuilder] Header check failed: " + ex.Message);
		}
	}

	private static void WriteSimpleTextureDump(string debugLogDir, string logicalPath, IReadOnlyList<ITexture> textures)
	{
		try
		{
			Directory.CreateDirectory(debugLogDir);
			using StreamWriter streamWriter = new StreamWriter(Path.Combine(debugLogDir, "texture_dictionary.txt"), append: false);
			streamWriter.WriteLine("Target: " + logicalPath);
			streamWriter.WriteLine("Source: redux patch_files/ (via component_map.json)");
			streamWriter.WriteLine("Texture count: " + textures.Count);
			int num = 0;
			foreach (ITexture texture in textures)
			{
				streamWriter.WriteLine($"[{num}] Name={texture.Name} Format=0x{(uint)texture.Format:X8} ({texture.Format}) W={texture.Width} H={texture.Height} Levels={texture.MipMapLevels} Stride={texture.Stride}");
				num++;
			}
		}
		catch
		{
		}
	}
}
