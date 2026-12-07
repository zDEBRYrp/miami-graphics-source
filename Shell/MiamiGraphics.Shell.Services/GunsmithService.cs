using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Admin;

namespace MiamiGraphics.Shell.Services;

public sealed class GunsmithService
{
	public readonly record struct ApiResponse(int Status, string ContentType, byte[] Body)
	{
		public static ApiResponse Ok(byte[] body, string ct)
		{
			return new ApiResponse(200, ct, body);
		}

		public static ApiResponse JsonOk(string json)
		{
			return new ApiResponse(200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
		}

		public static ApiResponse Png(byte[] body)
		{
			return new ApiResponse(200, "image/png", body);
		}

		public static ApiResponse Glb(byte[] body)
		{
			return new ApiResponse(200, "model/gltf-binary", body);
		}

		public static ApiResponse Error(int status, string message)
		{
			return new ApiResponse(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
			{
				ok = false,
				error = message
			}, Json)));
		}
	}

	private sealed class AttachMeshDto
	{
		public string Pos { get; set; } = "";

		public string Nrm { get; set; } = "";

		public string Uv { get; set; } = "";

		public string Idx { get; set; } = "";

		public string Png { get; set; } = "";
	}

	private sealed class PublishMeta
	{
		public string? DisplayName { get; set; }

		public string? Description { get; set; }

		public string? Category { get; set; }
	}

	private sealed class AnimReqDto
	{
		public string? SourceKind { get; set; }

		public string? Png { get; set; }

		public string? Pos { get; set; }

		public string? Nrm { get; set; }

		public string? Uv { get; set; }

		public string? Idx { get; set; }

		public float? Size { get; set; }

		public float? DepthFrac { get; set; }

		public string? AnimMode { get; set; }

		public float? ScrollU { get; set; }

		public float? ScrollV { get; set; }

		public float? AxisX { get; set; }

		public float? AxisY { get; set; }

		public float? AxisZ { get; set; }

		public float? AmplitudeDeg { get; set; }

		public float? PeriodSec { get; set; }

		public string? AttachBone { get; set; }

		public float? RotX { get; set; }

		public float? RotY { get; set; }

		public float? RotZ { get; set; }

		public float? OffX { get; set; }

		public float? OffY { get; set; }

		public float? OffZ { get; set; }

		public bool? Mirror { get; set; }

		public string? Name { get; set; }
	}

	private sealed class GlassReqDto
	{
		public string[]? Textures { get; set; }

		public bool On { get; set; }

		public float? Opacity { get; set; }

		public string? Color { get; set; }
	}

	private sealed class CatGunRow
	{
		[JsonPropertyName("gunpack_id")]
		public string? GunpackId { get; set; }

		[JsonPropertyName("base_name")]
		public string? BaseName { get; set; }

		[JsonPropertyName("weapon_prefix")]
		public string? WeaponPrefix { get; set; }

		[JsonPropertyName("category")]
		public string? Category { get; set; }

		[JsonPropertyName("display_name")]
		public string? DisplayName { get; set; }

		[JsonPropertyName("preview_url")]
		public string? PreviewUrl { get; set; }

		[JsonPropertyName("is_hidden")]
		public bool IsHidden { get; set; }

		[JsonPropertyName("sort_order")]
		public int SortOrder { get; set; }
	}

	private sealed class VanillaAssetRow
	{
		[JsonPropertyName("internal_name")]
		public string? InternalName { get; set; }

		[JsonPropertyName("files_url")]
		public string? FilesUrl { get; set; }

		[JsonPropertyName("sha256")]
		public string? Sha256 { get; set; }

		[JsonPropertyName("size_bytes")]
		public long SizeBytes { get; set; }
	}

	private sealed class ResolveRow
	{
		[JsonPropertyName("gunpack_id")]
		public string? GunpackId { get; set; }

		[JsonPropertyName("base_name")]
		public string? BaseName { get; set; }

		[JsonPropertyName("weapon_prefix")]
		public string? WeaponPrefix { get; set; }

		[JsonPropertyName("files")]
		public List<string>? Files { get; set; }
	}

	private sealed class GlowReqDto
	{
		public string[]? Textures { get; set; }

		public string? Mode { get; set; }

		public float? Intensity { get; set; }
	}

	public const string CustomPack = "_custom";

	public const string VanillaPack = "_vanilla";

	private readonly IGunpackRepository _packs;

	private readonly SupabaseClient _supabase;

	private readonly SupabaseCustomGunRepository _customRepo;

	private readonly IRemoteStorage _remoteStorage;

	private readonly ISelectedGunsInstaller _selectedGuns;

	private readonly PackZipCache _packZip;

	private readonly TextureStudio _studio;

	private readonly Func<Task<string>> _resolveGtaPath;

	private readonly HashSet<string> _consumedFlowSessions = new HashSet<string>(StringComparer.Ordinal);

	private readonly object _flowLock = new object();

	private const int FreeSlots = 5;

	private static readonly ISelectedGunsInstaller.EmitProgress NoopEmit = (string _, int _, string? _, string? _) =>
	{
	};

	private readonly ConcurrentDictionary<string, (string phase, int pct)> _progress = new ConcurrentDictionary<string, (string, int)>();

	private readonly ConcurrentDictionary<string, (byte[] bytes, DateTime at)> _covers = new ConcurrentDictionary<string, (byte[], DateTime)>();

	private const int MaxCoverBytes = 4194304;

	private const int MaxLayersBytes = 134217728;

	private static readonly TimeSpan CoverTtl = TimeSpan.FromMinutes(30.0);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	private static readonly JsonSerializerOptions AnimReqJson = new JsonSerializerOptions
	{
		IncludeFields = true
	};

	private const string AnimInstallMarker = "_installed.flag";

	private List<VanillaAssetRow>? _vanillaAssets;

	private readonly SemaphoreSlim _vanillaAssetsGate = new SemaphoreSlim(1, 1);

	private static string CacheRoot => AppDataRoot.Dir("gunsmith");

	private string ExtractRoot => Path.Combine(CacheRoot, "extract");

	private string WorkRoot => Path.Combine(CacheRoot, "work");

	private string GlbRoot => Path.Combine(CacheRoot, "glb");

	public static bool AutoUvSplit { get; set; } = true;

	private static string PKey(string pack, string gun)
	{
		return pack + "|" + gun;
	}

	private void SetProgress(string pack, string gun, string phase, int pct)
	{
		_progress[PKey(pack, gun)] = (phase, pct);
	}

	private void DumpAttachCrash(string pack, string gun, byte[] png, IReadOnlyDictionary<string, string> query, Exception ex)
	{
		try
		{
			string text = Path.Combine(CacheRoot, "_crash");
			Directory.CreateDirectory(text);
			foreach (string item in Directory.GetDirectories(text).OrderByDescending((string x) => x, StringComparer.Ordinal).Skip(2))
			{
				try
				{
					Directory.Delete(item, recursive: true);
				}
				catch
				{
				}
			}
			string text2 = Path.Combine(text, DateTime.Now.ToString("MMdd_HHmmss"));
			Directory.CreateDirectory(text2);
			File.WriteAllBytes(Path.Combine(text2, "attach.png"), png);
			File.WriteAllText(Path.Combine(text2, "params.txt"), string.Join(Environment.NewLine, query.Select((KeyValuePair<string, string> kv) => kv.Key + "=" + kv.Value)) + Environment.NewLine + Environment.NewLine + ex);
			foreach (string item2 in ResourceFiles(ActiveDir(pack, gun)))
			{
				File.Copy(item2, Path.Combine(text2, Path.GetFileName(item2)), overwrite: true);
			}
		}
		catch
		{
		}
	}

	private static void LogErr(string where, Exception ex)
	{
		try
		{
			string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "gunsmith-api.log");
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} ERR {where}: {ex}{Environment.NewLine}");
		}
		catch
		{
		}
	}

	public GunsmithService(IGunpackRepository packs, SupabaseClient supabase, SupabaseCustomGunRepository customRepo, IRemoteStorage remoteStorage, ISelectedGunsInstaller selectedGuns, PackZipCache packZip, Func<Task<string>> resolveGtaPath)
	{
		_packs = packs;
		_supabase = supabase;
		_customRepo = customRepo;
		_remoteStorage = remoteStorage;
		_selectedGuns = selectedGuns;
		_packZip = packZip;
		_resolveGtaPath = resolveGtaPath;
		Directory.CreateDirectory(ExtractRoot);
		Directory.CreateDirectory(WorkRoot);
		Directory.CreateDirectory(GlbRoot);
		_studio = new TextureStudio(ExtractRoot, GlbRoot, WorkRoot);
	}

	public async Task<ApiResponse> HandleAsync(string method, string path, IReadOnlyDictionary<string, string> query, byte[] body, CancellationToken ct)
	{
		try
		{
			string key = path;
			switch (key)
			{
			case "/api/progress":
			{
				(string, int) tuple5 = (_progress.TryGetValue(PKey(P("pack"), P("gun")), out (string, int) value) ? value : ("idle", 0));
				return ApiResponse.JsonOk(JsonSerializer.Serialize(new
				{
					phase = tuple5.Item1,
					pct = tuple5.Item2
				}, Json));
			}
			case "/api/packs":
				return ApiResponse.JsonOk(await CatalogJsonAsync(ct));
			case "/api/cover":
				if (method != "POST" || body.Length == 0)
				{
					_covers.TryRemove(PKey(P("pack"), P("gun")), out (byte[], DateTime) _);
					return ApiResponse.JsonOk("{\"ok\":true}");
				}
				if (body.Length > 4194304)
				{
					return ApiResponse.Error(400, "cover too large");
				}
				_covers[PKey(P("pack"), P("gun"))] = (body, DateTime.UtcNow);
				return ApiResponse.JsonOk("{\"ok\":true}");
			case "/api/gun":
			{
				(string, string) tuple15 = await EnsureAsync(P("pack"), P("gun"), ct);
				string pack10 = tuple15.Item1;
				string gun10 = tuple15.Item2;
				bool splitNow = await SplitUvAsync(pack10, gun10, ct);
				try
				{
					return ApiResponse.JsonOk(JsonSerializer.Serialize(WithSplitFlag(_studio.GetGunDetail(pack10, gun10), splitNow), Json));
				}
				catch (Exception ex2) when (IsCorruptResource(ex2))
				{
					LogErr("gun/" + pack10 + "/" + gun10, new Exception("битые файлы в кеше, беру заново: " + ex2.Message));
					DropExtracted(pack10, gun10);
					tuple15 = await EnsureAsync(pack10, gun10, ct);
					pack10 = tuple15.Item1;
					gun10 = tuple15.Item2;
					splitNow = await SplitUvAsync(pack10, gun10, ct);
					return ApiResponse.JsonOk(JsonSerializer.Serialize(WithSplitFlag(_studio.GetGunDetail(pack10, gun10), splitNow), Json));
				}
			}
			case "/api/uvsplit":
			{
				(string, string) tuple15 = await EnsureAsync(P("pack"), P("gun"), ct);
				string pack12 = tuple15.Item1;
				string gun12 = tuple15.Item2;
				UvSplitService.Result value5 = ((!(method == "POST")) ? (await Task.Run(() => _studio.AnalyzeUvSplit(pack12, gun12), ct)) : (await Task.Run(() => _studio.EnsureUvSplit(pack12, gun12), ct)));
				return ApiResponse.JsonOk(JsonSerializer.Serialize(value5, Json));
			}
			case "/api/glb":
				var (pack11, gun11) = await EnsureAsync(P("pack"), P("gun"), ct);
				return ApiResponse.Glb(await File.ReadAllBytesAsync(_studio.GetGlbPath(pack11, gun11), ct));
			case "/api/texture":
			{
				var (pack9, gun9) = await EnsureAsync(P("pack"), P("gun"), ct);
				if (method == "POST")
				{
					return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.ReplaceTexture(pack9, gun9, P("name"), body), Json));
				}
				int? size = (int.TryParse(P("size"), out var result) ? new int?(result) : ((int?)null));
				return ApiResponse.Png(_studio.GetTexturePng(pack9, gun9, P("name"), size));
			}
			case "/api/layers":
			{
				var (pack3, gun3) = await EnsureAsync(P("pack"), P("gun"), ct);
				if (method == "POST")
				{
					if (body.Length > 134217728)
					{
						return ApiResponse.Error(400, "layers too large");
					}
					_studio.SaveLayers(pack3, gun3, P("name"), body);
					return ApiResponse.JsonOk("{\"ok\":true}");
				}
				byte[] layers = _studio.GetLayers(pack3, gun3, P("name"));
				return (layers == null) ? ApiResponse.JsonOk("{\"ok\":false}") : ApiResponse.Ok(layers, "application/json; charset=utf-8");
			}
			case "/api/attach":
			{
				(string, string) tuple19 = await EnsureAsync(P("pack"), P("gun"), ct);
				string item9 = tuple19.Item1;
				string item10 = tuple19.Item2;
				float depthFrac = (query.ContainsKey("depth") ? F("depth") : 0.15f);
				try
				{
					return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.Attach(item9, item10, body, string.IsNullOrEmpty(P("kind")) ? "plate" : P("kind"), F("px"), F("py"), F("pz"), F("nx"), F("ny"), F("nz"), F("size"), depthFrac, P("name"), glbSpace: true, P("stand") == "1", F("rot")), Json));
				}
				catch (Exception ex3) when (!(ex3 is OperationCanceledException))
				{
					DumpAttachCrash(item9, item10, body, query, ex3);
					throw;
				}
			}
			case "/api/attach-mesh":
			{
				(string, string) tuple13 = await EnsureAsync(P("pack"), P("gun"), ct);
				string item5 = tuple13.Item1;
				string item6 = tuple13.Item2;
				AttachMeshDto attachMeshDto = JsonSerializer.Deserialize<AttachMeshDto>(body, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException(Loc.T("error.gunsmith.emptyQuery"));
				return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.AttachRawMesh(item5, item6, Convert.FromBase64String(attachMeshDto.Png), Floats(attachMeshDto.Pos), Floats(attachMeshDto.Nrm), Floats(attachMeshDto.Uv), Ints(attachMeshDto.Idx), P("name")), Json));
			}
			case "/api/accessories":
				var (pack8, gun8) = await EnsureAsync(P("pack"), P("gun"), ct);
				return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.ListAccessories(pack8, gun8), Json));
			case "/api/accessory/remove":
				var (pack4, gun4) = await EnsureAsync(P("pack"), P("gun"), ct);
				return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.RemoveAccessory(pack4, gun4, P("name")), Json));
			case "/api/parts/remove":
			{
				(string, string) tuple15 = await EnsureAsync(P("pack"), P("gun"), ct);
				string pack13 = tuple15.Item1;
				string gun13 = tuple15.Item2;
				List<int> idx = (from x in (P("mesh") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
					select (!int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2)) ? (-1) : result2).ToList();
				return ApiResponse.JsonOk(JsonSerializer.Serialize(await Task.Run(() => _studio.RemoveParts(pack13, gun13, idx), ct), Json));
			}
			case "/api/reset":
				var (pack5, gun5) = await EnsureAsync(P("pack"), P("gun"), ct);
				ClearAnimInstalled(pack5, gun5);
				return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.Reset(pack5, gun5), Json));
			case "/api/export":
				var (pack2, gun2) = await EnsureAsync(P("pack"), P("gun"), ct);
				return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.ExportInfo(pack2, gun2), Json));
			case "/api/saves":
				return ApiResponse.JsonOk(JsonSerializer.Serialize(await ListSavesAsync(), Json));
			case "/api/save":
			{
				(string, string) tuple20 = await EnsureAsync(P("pack"), P("gun"), ct);
				string item11 = tuple20.Item1;
				string item12 = tuple20.Item2;
				object res = await SaveToSlotAsync(item11, item12, P("slot"), P("name"), P("owner"), ct);
				await ConsumeFlowAttemptIfOkAsync(res, P("flow"), P("flowGun"), P("session"));
				return ApiResponse.JsonOk(JsonSerializer.Serialize(res, Json));
			}
			case "/api/save-load":
				return ApiResponse.JsonOk(JsonSerializer.Serialize(await LoadSlotAsync(P("slot")), Json));
			case "/api/save-delete":
				return ApiResponse.JsonOk(JsonSerializer.Serialize(await DeleteSlotAsync(P("slot")), Json));
			case "/api/anim":
			{
				(string, string) tuple21 = await EnsureAsync(P("pack"), P("gun"), ct);
				string item13 = tuple21.Item1;
				string item14 = tuple21.Item2;
				AnimReqDto animReqDto2 = JsonSerializer.Deserialize<AnimReqDto>(body, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException(Loc.T("error.gunsmith.emptyQuery"));
				AnimatedDetailService.GenRequest req2 = new AnimatedDetailService.GenRequest
				{
					SourceKind = (string.IsNullOrWhiteSpace(animReqDto2.SourceKind) ? "pendant" : animReqDto2.SourceKind),
					Png = Convert.FromBase64String(animReqDto2.Png ?? ""),
					Pos = NFloats(animReqDto2.Pos),
					Nrm = NFloats(animReqDto2.Nrm),
					Uv = NFloats(animReqDto2.Uv),
					Idx = NInts(animReqDto2.Idx),
					Size = (animReqDto2.Size ?? 0.12f),
					DepthFrac = (animReqDto2.DepthFrac ?? 0.15f),
					AnimMode = (string.IsNullOrWhiteSpace(animReqDto2.AnimMode) ? "uv" : animReqDto2.AnimMode),
					ScrollU = (animReqDto2.ScrollU ?? 1f),
					ScrollV = animReqDto2.ScrollV.GetValueOrDefault(),
					AxisX = (animReqDto2.AxisX ?? 1f),
					AxisY = animReqDto2.AxisY.GetValueOrDefault(),
					AxisZ = animReqDto2.AxisZ.GetValueOrDefault(),
					AmplitudeDeg = (animReqDto2.AmplitudeDeg ?? 20f),
					PeriodSec = (animReqDto2.PeriodSec ?? 2f),
					AttachBone = (string.IsNullOrWhiteSpace(animReqDto2.AttachBone) ? "gun_root" : animReqDto2.AttachBone),
					RotX = animReqDto2.RotX.GetValueOrDefault(),
					RotY = animReqDto2.RotY.GetValueOrDefault(),
					RotZ = animReqDto2.RotZ.GetValueOrDefault(),
					OffX = animReqDto2.OffX.GetValueOrDefault(),
					OffY = animReqDto2.OffY.GetValueOrDefault(),
					OffZ = animReqDto2.OffZ.GetValueOrDefault(),
					Mirror = (animReqDto2.Mirror == true),
					Name = (string.IsNullOrWhiteSpace(animReqDto2.Name) ? "anim" : animReqDto2.Name)
				};
				return ApiResponse.JsonOk(JsonSerializer.Serialize(_studio.GenerateAnimatedDetail(item13, item14, req2), Json));
			}
			case "/api/anim-file":
			{
				(string, string) tuple18 = await EnsureAsync(P("pack"), P("gun"), ct);
				string item7 = tuple18.Item1;
				string item8 = tuple18.Item2;
				string gun10 = _studio.GetAnimFilePath(item7, item8, P("file"));
				byte[] body2 = await File.ReadAllBytesAsync(gun10, ct);
				return gun10.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) ? ApiResponse.Glb(body2) : ApiResponse.Ok(body2, "application/octet-stream");
			}
			case "/api/anim-install":
			{
				(string, string) tuple15 = await EnsureAsync(P("pack"), P("gun"), ct);
				string gun10 = tuple15.Item1;
				string pack10 = tuple15.Item2;
				AnimReqDto animReqDto = JsonSerializer.Deserialize<AnimReqDto>(body, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException(Loc.T("error.gunsmith.emptyQuery"));
				AnimatedDetailService.GenRequest req = new AnimatedDetailService.GenRequest
				{
					SourceKind = (string.IsNullOrWhiteSpace(animReqDto.SourceKind) ? "pendant" : animReqDto.SourceKind),
					Png = Convert.FromBase64String(animReqDto.Png ?? ""),
					Pos = NFloats(animReqDto.Pos),
					Nrm = NFloats(animReqDto.Nrm),
					Uv = NFloats(animReqDto.Uv),
					Idx = NInts(animReqDto.Idx),
					Size = (animReqDto.Size ?? 0.12f),
					DepthFrac = (animReqDto.DepthFrac ?? 0.15f),
					AnimMode = (string.IsNullOrWhiteSpace(animReqDto.AnimMode) ? "uv" : animReqDto.AnimMode),
					ScrollU = (animReqDto.ScrollU ?? 1f),
					ScrollV = animReqDto.ScrollV.GetValueOrDefault(),
					AxisX = (animReqDto.AxisX ?? 1f),
					AxisY = animReqDto.AxisY.GetValueOrDefault(),
					AxisZ = animReqDto.AxisZ.GetValueOrDefault(),
					AmplitudeDeg = (animReqDto.AmplitudeDeg ?? 20f),
					PeriodSec = (animReqDto.PeriodSec ?? 2f),
					AttachBone = (string.IsNullOrWhiteSpace(animReqDto.AttachBone) ? "gun_root" : animReqDto.AttachBone),
					RotX = animReqDto.RotX.GetValueOrDefault(),
					RotY = animReqDto.RotY.GetValueOrDefault(),
					RotZ = animReqDto.RotZ.GetValueOrDefault(),
					OffX = animReqDto.OffX.GetValueOrDefault(),
					OffY = animReqDto.OffY.GetValueOrDefault(),
					OffZ = animReqDto.OffZ.GetValueOrDefault(),
					Mirror = (animReqDto.Mirror == true),
					Name = (string.IsNullOrWhiteSpace(animReqDto.Name) ? "anim" : animReqDto.Name)
				};
				var (text2, displayName) = await ResolveAppliedLabelAsync(gun10, pack10);
				AnimatedDetailService.GameInstallSet set;
				try
				{
					set = AnimatedDetailService.BuildGameInstall(req, text2);
				}
				catch (ArgumentException ex)
				{
					return ApiResponse.Error(400, ex.Message);
				}
				Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(_studio.BuildInstallFiles(gun10, pack10), StringComparer.OrdinalIgnoreCase);
				foreach (KeyValuePair<string, byte[]> streamedFile in set.StreamedFiles)
				{
					streamedFile.Deconstruct(out key, out var value3);
					string key2 = key;
					byte[] value4 = value3;
					dictionary[key2] = value4;
				}
				List<TargetDlcEditor.AnimLooseFile> looseFiles = set.LooseFiles.Select((AnimatedDetailService.GameLooseEntry e) => new TargetDlcEditor.AnimLooseFile(e.RelPath, e.Bytes, e.FileType, e.Contents)).ToList();
				(string, string, byte[])? updateRpfPatch = ((set.UpdateRpfMeta != null) ? new (string, string, byte[])?((set.UpdateRpfMeta.DlcName, set.UpdateRpfMeta.RelPath, set.UpdateRpfMeta.Bytes)) : (((string, string, byte[])?)null));
				InjectResultDto injectResultDto = await _selectedGuns.ApplyStandaloneAnimAsync(text2, displayName, gun10, dictionary, looseFiles, updateRpfPatch, NoopEmit, ct);
				if (injectResultDto.Success)
				{
					MarkAnimInstalled(gun10, pack10);
				}
				return ApiResponse.JsonOk(JsonSerializer.Serialize(new
				{
					ok = injectResultDto.Success,
					message = injectResultDto.ErrorMessage,
					component = set.ComponentName,
					model = set.ModelName,
					weapon = set.WeaponKey
				}, Json));
			}
			case "/api/glass":
			{
				(string, string) tuple11 = await EnsureAsync(P("pack"), P("gun"), ct);
				string item3 = tuple11.Item1;
				string item4 = tuple11.Item2;
				GlassReqDto glassReqDto = JsonSerializer.Deserialize<GlassReqDto>(body, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? new GlassReqDto();
				GlassState glassState = _studio.SetGlass(item3, item4, glassReqDto.Textures ?? Array.Empty<string>(), glassReqDto.On, glassReqDto.Opacity ?? 0.4f, glassReqDto.Color);
				return ApiResponse.JsonOk(JsonSerializer.Serialize(new
				{
					ok = true,
					count = glassState.Textures.Count
				}, Json));
			}
			case "/api/glow":
				var (pack7, gun7) = await EnsureAsync(P("pack"), P("gun"), ct);
				return HandleGlow(pack7, gun7, body);
			case "/api/apply":
				var (pack6, gun6) = await EnsureAsync(P("pack"), P("gun"), ct);
				var (anim, animError) = await ApplyAsync(pack6, gun6, ct);
				return ApiResponse.JsonOk(JsonSerializer.Serialize(new
				{
					ok = true,
					anim = anim,
					animError = animError
				}, Json));
			case "/api/anim-support":
			{
				string text = P("gun") ?? "";
				if (string.Equals(P("pack"), "_custom", StringComparison.OrdinalIgnoreCase))
				{
					text = (await ResolveAppliedLabelAsync(P("pack"), text)).Item1;
				}
				return ApiResponse.JsonOk(JsonSerializer.Serialize(new
				{
					ok = true,
					supported = AnimatedDetailService.IsInstallSupported(text),
					supportedList = AnimatedDetailService.SupportedListText
				}, Json));
			}
			case "/api/publish":
			{
				(string, string) tuple2 = await EnsureAsync(P("pack"), P("gun"), ct);
				string item = tuple2.Item1;
				string item2 = tuple2.Item2;
				PublishMeta meta = JsonSerializer.Deserialize<PublishMeta>(body, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? new PublishMeta();
				CustomGunItem row = await PublishAsync(item, item2, meta, P("owner"), P("ownerName"), ct);
				await ConsumeFlowAttemptIfOkAsync(new
				{
					ok = true
				}, P("flow"), P("flowGun"), P("session"));
				return ApiResponse.JsonOk(JsonSerializer.Serialize(new
				{
					ok = true,
					id = row.Id
				}, Json));
			}
			case "/api/limits":
				return ApiResponse.JsonOk(JsonSerializer.Serialize(await FlowLimitsJsonAsync(), Json));
			case "/api/ownpack/state":
				return ApiResponse.JsonOk(JsonSerializer.Serialize(await OwnPackStateAsync(), Json));
			case "/api/ownpack/save":
				var (pack, gun) = await EnsureAsync(P("pack"), P("gun"), ct);
				return ApiResponse.JsonOk(JsonSerializer.Serialize(await SaveOwnPackGunAsync(pack, gun, P("packId"), P("packName"), P("name"), P("owner"), ct), Json));
			default:
				return ApiResponse.Error(404, "неизвестный endpoint: " + path);
			}
		}
		catch (OperationCanceledException)
		{
			return ApiResponse.Error(499, Loc.T("error.cancelled"));
		}
		catch (FileNotFoundException ex5)
		{
			LogErr(path, ex5);
			return ApiResponse.Error(404, ex5.Message);
		}
		catch (DirectoryNotFoundException ex6)
		{
			LogErr(path, ex6);
			return ApiResponse.Error(404, ex6.Message);
		}
		catch (ArgumentException ex7)
		{
			LogErr(path, ex7);
			return ApiResponse.Error(400, ex7.Message);
		}
		catch (Exception ex8)
		{
			LogErr(path, ex8);
			return ApiResponse.Error(500, ex8.Message);
		}
		float F(string k)
		{
			if (!float.TryParse(P(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
			{
				return 0f;
			}
			return result2;
		}
		string P(string k)
		{
			if (!query.TryGetValue(k, out string value6))
			{
				return "";
			}
			return value6;
		}
	}

	private async Task<List<T>> SelectAllPagedAsync<T>(string table, string select, CancellationToken ct)
	{
		List<T> all = new List<T>();
		for (int off = 0; off <= 20000; off += 1000)
		{
			List<T> list = await _supabase.SelectAsync<T>(table, $"{select}&order=id.asc&limit={1000}&offset={off}", ct);
			all.AddRange(list);
			if (list.Count < 1000)
			{
				break;
			}
		}
		return all;
	}

	private async Task<string> CatalogJsonAsync(CancellationToken ct)
	{
		List<GunpackItem> packs = await _packs.ListAsync(new GunpackFilter
		{
			Status = "published"
		});
		Dictionary<string, List<CatGunRow>> dictionary = (from g in await SelectAllPagedAsync<CatGunRow>("gunpack_guns", "select=gunpack_id,base_name,weapon_prefix,category,display_name,preview_url,is_hidden,sort_order", ct)
			where !g.IsHidden && !string.IsNullOrWhiteSpace(g.GunpackId) && !string.IsNullOrWhiteSpace(g.WeaponPrefix + g.BaseName)
			group g by g.GunpackId).ToDictionary((IGrouping<string, CatGunRow> x) => x.Key, (IGrouping<string, CatGunRow> x) => x.ToList(), StringComparer.OrdinalIgnoreCase);
		List<object> list = new List<object>();
		foreach (GunpackItem p in packs)
		{
			if (!string.IsNullOrWhiteSpace(p.PackZipUrl) && dictionary.TryGetValue(p.Id, out var value) && value.Count != 0)
			{
				List<object> guns = ((IEnumerable<object>)(from g in value
					orderby g.SortOrder, g.BaseName
					select new
					{
						id = g.WeaponPrefix + g.BaseName,
						name = (string.IsNullOrWhiteSpace(g.DisplayName) ? (g.BaseName ?? "") : g.DisplayName),
						category = (g.Category ?? "assault"),
						previewUrl = g.PreviewUrl,
						edited = Directory.Exists(Path.Combine(WorkRoot, Safe(p.Id), Safe(g.WeaponPrefix + g.BaseName)))
					})).ToList();
				list.Add(new
				{
					id = p.Id,
					name = p.Name,
					guns = guns
				});
			}
		}
		return JsonSerializer.Serialize(list, Json);
	}

	private async Task<(string pack, string gun)> EnsureAsync(string pack, string gun, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(pack) || string.IsNullOrWhiteSpace(gun))
		{
			throw new ArgumentException(Loc.T("error.gunsmith.packAndGunRequired"));
		}
		string dir = Path.Combine(ExtractRoot, Safe(pack), Safe(gun));
		if (HasYdr(dir))
		{
			return (pack: pack, gun: gun);
		}
		Directory.CreateDirectory(dir);
		if (string.Equals(pack, "_custom", StringComparison.OrdinalIgnoreCase))
		{
			SetProgress(pack, gun, "download", 0);
			CustomGunItem customGunItem = (await _customRepo.GetOwnOrPublishedByIdAsync(gun)) ?? throw new FileNotFoundException(Loc.T("error.skinNotFound"));
			if (!string.IsNullOrWhiteSpace(customGunItem.FilesUrl))
			{
				await DownloadAndExtractAsync(customGunItem.FilesUrl, dir, ct);
			}
			else
			{
				if (string.IsNullOrWhiteSpace(customGunItem.InternalName))
				{
					throw new FileNotFoundException(Loc.T("error.skinHasNoFiles"));
				}
				await MaterializeBaseAsync(customGunItem.InternalName, dir, ct);
			}
			SetProgress(pack, gun, "build", 100);
		}
		else if (!string.Equals(pack, "_vanilla", StringComparison.OrdinalIgnoreCase))
		{
			await MaterializeGunAsync(pack, gun, dir, ct);
		}
		else
		{
			bool fromStorage = false;
			string storageErr = null;
			try
			{
				VanillaAssetRow vanillaAssetRow = await GetVanillaAssetAsync(gun, ct);
				if (vanillaAssetRow == null)
				{
					goto IL_045d;
				}
				string filesUrl = vanillaAssetRow.FilesUrl;
				if (filesUrl == null || filesUrl.Length <= 0)
				{
					goto IL_045d;
				}
				SetProgress(pack, gun, "download", 0);
				await DownloadAndExtractAsync(vanillaAssetRow.FilesUrl, dir, ct, vanillaAssetRow.Sha256);
				fromStorage = HasYdr(dir);
				goto end_IL_0317;
				IL_045d:
				storageErr = Loc.T("error.vanillaBaseNoServerEntry");
				end_IL_0317:;
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				storageErr = ex.Message;
				LogErr("vanilla/" + gun, new Exception("база с хранилища не приехала, иду в файлы игры: " + ex.Message));
			}
			if (!fromStorage)
			{
				ClearDir(dir);
				SetProgress(pack, gun, "extract", 10);
				string gtaPath = await _resolveGtaPath();
				if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
				{
					throw new InvalidOperationException(Loc.T("error.gtaFolderNotFoundSetInLauncher"));
				}
				try
				{
					await Task.Run(() =>
					{
						var (path, bytes, list) = WhitelistRenderTool.ExtractVanilla(gtaPath, gun);
						File.WriteAllBytes(Path.Combine(dir, path), bytes);
						foreach (var (path2, bytes2) in list)
						{
							File.WriteAllBytes(Path.Combine(dir, path2), bytes2);
						}
					}, ct);
				}
				catch (Exception ex2) when (!(ex2 is OperationCanceledException))
				{
					ClearDir(dir);
					throw new InvalidOperationException(Loc.T("error.vanillaBaseUnavailable", ("storage", storageErr ?? "-"), ("game", ex2.Message)), ex2);
				}
			}
			await Task.Run(() =>
			{
				int num = TextureStudio.BakeVanillaPalettes(dir);
				if (num > 0)
				{
					LogErr("vanilla/" + gun, new Exception($"palette baked into {num} diffuse(s) [инфо, не ошибка]"));
				}
			}, ct);
			SetProgress(pack, gun, "build", 100);
		}
		if (!HasYdr(dir))
		{
			throw new FileNotFoundException(Loc.T("error.gunFilesUnavailable"));
		}
		ValidateMaterialized(dir, gun);
		return (pack: pack, gun: gun);
	}

	private async Task<bool> SplitUvAsync(string pack, string gun, CancellationToken ct)
	{
		if (!AutoUvSplit)
		{
			return false;
		}
		SetProgress(pack, gun, "build", 100);
		try
		{
			UvSplitService.Result result = await Task.Run(() => _studio.EnsureUvSplit(pack, gun), ct);
			if (result != null && result.Fresh)
			{
				UvSplitService.UnitResult unitResult = result.Units.FirstOrDefault((UvSplitService.UnitResult u) => u.Skip?.StartsWith("ошибка") ?? false);
				if (unitResult != null)
				{
					LogErr("uvsplit/" + pack + "/" + gun, new Exception(unitResult.Texture + ": " + unitResult.Skip));
				}
			}
			if (result != null && result.Fresh && result.Changed)
			{
				LogErr("uvsplit/" + pack + "/" + gun, new Exception(string.Join("; ", from u in result.Units
					where u.Split
					select $"{u.Texture} {u.From[0]}x{u.From[1]} -> {u.To[0]}x{u.To[1]}, общих {u.Shared:P0}, островов {u.Charts}") + $", {result.Ms} мс [инфо, не ошибка]"));
				return true;
			}
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			LogErr("uvsplit/" + pack + "/" + gun, ex);
		}
		return false;
	}

	private static GunDetail WithSplitFlag(GunDetail d, bool splitNow)
	{
		d.UvSplitNow = splitNow;
		return d;
	}

	private static void ValidateMaterialized(string dir, string gun)
	{
		try
		{
			string path = TextureStudio.PickSourceYdr(dir) ?? throw new FileNotFoundException(Loc.T("error.gunFilesUnavailable"));
			new YdrFile().Load(File.ReadAllBytes(path));
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			try
			{
				Directory.Delete(dir, recursive: true);
			}
			catch
			{
			}
			LogErr("validate/" + gun, ex);
			throw new InvalidOperationException(Loc.T("error.gunFilesCorrupt", ("reason", ex.Message)), ex);
		}
	}

	private static bool IsCorruptResource(Exception ex)
	{
		if (ex is InvalidDataException || ex is EndOfStreamException || ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException)
		{
			return true;
		}
		return false;
	}

	private void DropExtracted(string pack, string gun)
	{
		string path = Path.Combine(ExtractRoot, Safe(pack), Safe(gun));
		try
		{
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static void ClearDir(string dir)
	{
		if (!Directory.Exists(dir))
		{
			return;
		}
		string[] files = Directory.GetFiles(dir);
		foreach (string path in files)
		{
			try
			{
				File.Delete(path);
			}
			catch
			{
			}
		}
	}

	private async Task MaterializeGunAsync(string gunpackId, string internalName, string dir, CancellationToken ct)
	{
		GunpackGun g = (await _packs.ListGunsAsync(gunpackId)).FirstOrDefault((GunpackGun x) =>
		{
			if (string.Equals(x.WeaponPrefix + x.BaseName, internalName, StringComparison.OrdinalIgnoreCase))
			{
				List<string> files = x.Files;
				if (files != null)
				{
					return files.Count > 0;
				}
				return false;
			}
			return false;
		}) ?? throw new FileNotFoundException(Loc.T("error.gunNotInThisPack", ("gun", internalName)));
		GunpackItem pack = (await _packs.GetByIdAsync(gunpackId)) ?? throw new FileNotFoundException(Loc.T("error.packNotFound"));
		if (string.IsNullOrWhiteSpace(pack.PackZipUrl) || string.IsNullOrWhiteSpace(pack.PackZipSha256))
		{
			throw new InvalidOperationException(Loc.T("error.packHasNoPackZip"));
		}
		Progress<(long received, long total)> prog = new Progress<(long, long)>(((long received, long total) t) =>
		{
			SetProgress(gunpackId, internalName, "download", (int)((t.total > 0) ? Math.Min(100L, t.received * 100 / t.total) : 0));
		});
		Dictionary<string, byte[]> dictionary = null;
		string text = PackZipCache.CachedPathOrNull(pack.PackZipSha256);
		if (text != null)
		{
			SetProgress(gunpackId, internalName, "extract", 100);
			try
			{
				dictionary = PackZipCache.ExtractFiles(text, g.Files);
			}
			catch (InvalidDataException ex)
			{
				LogErr("packzip/" + gunpackId, new Exception("кешированный pack.zip не читается, перекачиваю: " + ex.Message));
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
				dictionary = null;
			}
		}
		if (dictionary == null || dictionary.Count == 0)
		{
			SetProgress(gunpackId, internalName, "download", 0);
			dictionary = await RangeZipFetcher.TryFetchAsync(pack.PackZipUrl, g.Files, prog, ct);
		}
		if (dictionary == null || dictionary.Count == 0)
		{
			SetProgress(gunpackId, internalName, "download", 0);
			dictionary = PackZipCache.ExtractFiles(await _packZip.EnsurePackZipAsync(pack.PackZipUrl, pack.PackZipSha256, pack.PackZipSize, prog, ct), g.Files);
		}
		SetProgress(gunpackId, internalName, "build", 100);
		foreach (var (path, bytes) in dictionary)
		{
			await File.WriteAllBytesAsync(Path.Combine(dir, path), bytes, ct);
		}
	}

	private async Task MaterializeBaseAsync(string internalName, string dir, CancellationToken ct)
	{
		ResolveRow resolveRow = (await SelectAllPagedAsync<ResolveRow>("gunpack_guns", "select=gunpack_id,base_name,weapon_prefix,files", ct)).FirstOrDefault((ResolveRow x) =>
		{
			if (string.Equals(x.WeaponPrefix + x.BaseName, internalName, StringComparison.OrdinalIgnoreCase))
			{
				List<string> files = x.Files;
				if (files != null && files.Count > 0)
				{
					return !string.IsNullOrWhiteSpace(x.GunpackId);
				}
			}
			return false;
		}) ?? throw new FileNotFoundException(Loc.T("error.gunNotFound", ("gun", internalName)));
		await MaterializeGunAsync(resolveRow.GunpackId, internalName, dir, ct);
	}

	private static async Task DownloadAndExtractAsync(string url, string dir, CancellationToken ct, string? expectSha256 = null)
	{
		string tmpZip = Path.Combine(dir, "_src.zip");
		int attempt = 0;
		while (true)
		{
			try
			{
				using ZipArchive zipArchive = await DownloadedZip.DownloadAndOpenAsync(url, tmpZip, expectSha256, ct);
				foreach (ZipArchiveEntry entry in zipArchive.Entries)
				{
					if (!string.IsNullOrEmpty(entry.Name))
					{
						if (entry.FullName.Replace('\\', '/').StartsWith("_anim/", StringComparison.OrdinalIgnoreCase))
						{
							string text = Path.Combine(dir, "_anim");
							Directory.CreateDirectory(text);
							entry.ExtractToFile(SafePath.ResolveLeafInside(text, entry.Name, Loc.T("misc.animDetailFileFromArchive")), overwrite: true);
						}
						else if (entry.Name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || entry.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) || entry.Name.Equals("_glass.json", StringComparison.OrdinalIgnoreCase) || entry.Name.Equals("_glow.json", StringComparison.OrdinalIgnoreCase) || entry.Name.Equals("_vanilla_palette.json", StringComparison.OrdinalIgnoreCase))
						{
							entry.ExtractToFile(SafePath.ResolveLeafInside(dir, entry.Name, Loc.T("misc.gunFileFromArchive")), overwrite: true);
						}
					}
				}
			}
			catch (InvalidDataException)
			{
				ClearDir(dir);
				if (attempt == 0)
				{
					goto IL_0202;
				}
				throw new InvalidOperationException(Loc.T("error.downloadedArchiveBroken"));
			}
			break;
			IL_0202:
			attempt++;
		}
		try
		{
			File.Delete(tmpZip);
		}
		catch
		{
		}
	}

	private async Task<(bool anim, string animError)> ApplyAsync(string pack, string gun, CancellationToken ct)
	{
		Dictionary<string, byte[]> files = _studio.BuildInstallFiles(pack, gun);
		if (files.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.noFilesToInstall"));
		}
		bool installedAnim = false;
		string animError = null;
		string animDir = Path.Combine(ActiveDir(pack, gun), "_anim");
		string reqPath = Path.Combine(animDir, "_request.json");
		var (internalName, displayName) = await ResolveAppliedLabelAsync(pack, gun);
		if (AnimInstallMarked(pack, gun) && File.Exists(reqPath) && Directory.GetFiles(animDir, "*.ydr").Length != 0)
		{
			AnimatedDetailService.GameInstallSet set = null;
			try
			{
				AnimatedDetailService.GenRequest genRequest = JsonSerializer.Deserialize<AnimatedDetailService.GenRequest>(await File.ReadAllBytesAsync(reqPath, ct), AnimReqJson);
				if (genRequest != null)
				{
					set = AnimatedDetailService.BuildGameInstall(genRequest, internalName);
				}
			}
			catch (Exception ex) when ((ex is ArgumentException || ex is InvalidOperationException) ? true : false)
			{
				LogErr("apply/anim", ex);
				animError = ex.Message;
				set = null;
			}
			if (set != null)
			{
				Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(files, StringComparer.OrdinalIgnoreCase);
				foreach (var (key, value) in set.StreamedFiles)
				{
					dictionary[key] = value;
				}
				List<TargetDlcEditor.AnimLooseFile> looseFiles = set.LooseFiles.Select((AnimatedDetailService.GameLooseEntry e) => new TargetDlcEditor.AnimLooseFile(e.RelPath, e.Bytes, e.FileType, e.Contents)).ToList();
				(string, string, byte[])? updateRpfPatch = ((set.UpdateRpfMeta != null) ? new (string, string, byte[])?((set.UpdateRpfMeta.DlcName, set.UpdateRpfMeta.RelPath, set.UpdateRpfMeta.Bytes)) : (((string, string, byte[])?)null));
				InjectResultDto injectResultDto = await _selectedGuns.ApplyStandaloneAnimAsync(internalName, displayName, pack, dictionary, looseFiles, updateRpfPatch, NoopEmit, ct);
				if (!injectResultDto.Success)
				{
					throw new InvalidOperationException(injectResultDto.ErrorMessage ?? Loc.T("error.animDetailInstallFailed"));
				}
				installedAnim = true;
			}
		}
		if (!installedAnim)
		{
			InjectResultDto injectResultDto2 = await _selectedGuns.ApplyStandaloneCustomAsync(internalName, displayName, pack, files, NoopEmit, ct);
			if (!injectResultDto2.Success)
			{
				throw new InvalidOperationException(injectResultDto2.ErrorMessage ?? Loc.T("error.skinInstallFailed"));
			}
		}
		return (anim: installedAnim, animError: animError);
	}

	private async Task<(string internalName, string displayName)> ResolveAppliedLabelAsync(string pack, string gun)
	{
		try
		{
			if (string.Equals(pack, "_custom", StringComparison.OrdinalIgnoreCase))
			{
				CustomGunItem customGunItem = await _customRepo.GetOwnOrPublishedByIdAsync(gun);
				if (customGunItem != null)
				{
					return (internalName: customGunItem.InternalName ?? gun, displayName: string.IsNullOrWhiteSpace(customGunItem.DisplayName) ? (customGunItem.InternalName ?? gun) : customGunItem.DisplayName);
				}
				return (internalName: gun, displayName: gun);
			}
			GunpackGun gunpackGun = (await _packs.ListGunsAsync(pack)).FirstOrDefault((GunpackGun x) => string.Equals(x.WeaponPrefix + x.BaseName, gun, StringComparison.OrdinalIgnoreCase));
			return (internalName: gun, displayName: (gunpackGun != null && !string.IsNullOrWhiteSpace(gunpackGun.DisplayName)) ? gunpackGun.DisplayName : gun);
		}
		catch
		{
			return (internalName: gun, displayName: gun);
		}
	}

	private async Task<CustomGunItem> PublishAsync(string pack, string gun, PublishMeta meta, string ownerUserId, string ownerName, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(ownerUserId))
		{
			throw new InvalidOperationException(Loc.T("error.loginRequiredToPublishSkins"));
		}
		string displayName = (string.IsNullOrWhiteSpace(meta.DisplayName) ? Loc.T("misc.mySkin") : meta.DisplayName);
		string description = meta.Description ?? "";
		string editId = (string.Equals(pack, "_custom", StringComparison.OrdinalIgnoreCase) ? gun : null);
		CustomGunItem saved = (await UploadAndSaveDraftAsync(pack, gun, editId, displayName, description, meta.Category, ownerUserId, ct, requireGlb: true)) ?? throw new InvalidOperationException(Loc.T("error.skinSaveFailed"));
		try
		{
			return (await _customRepo.PublishSecureAsync(saved.Id)) ?? throw new InvalidOperationException(Loc.T("error.skinSavedNotSentToModeration"));
		}
		catch when (editId == null)
		{
			try
			{
				await _customRepo.DeleteAsync(saved.Id);
			}
			catch (Exception ex)
			{
				LogErr("publish/rollback", ex);
			}
			throw;
		}
	}

	private async Task<CustomGunItem?> UploadAndSaveDraftAsync(string pack, string gun, string? slotId, string displayName, string description, string? category0, string ownerUserId, CancellationToken ct, bool requireGlb = false)
	{
		(string, string, string, string) tuple = await UploadArtifactsAsync(pack, gun, requireGlb, ct);
		string filesUrl = tuple.Item1;
		string sha = tuple.Item2;
		string glbUrl = tuple.Item3;
		string previewUrl = tuple.Item4;
		(string, string, string, string) tuple2 = await ResolveSaveMetaAsync(pack, gun, category0);
		string baseName = tuple2.Item1;
		string weaponPrefix = tuple2.Item2;
		string internalName = tuple2.Item3;
		string category1 = tuple2.Item4;
		CustomGunItem customGunItem = await _customRepo.SaveDraftAsync(slotId, baseName, weaponPrefix, internalName, displayName, description, category1, glbUrl, filesUrl, sha, previewUrl);
		if (customGunItem == null)
		{
			customGunItem = await _customRepo.SaveDraftAsync(null, baseName, weaponPrefix, internalName, displayName, description, category1, glbUrl, filesUrl, sha, previewUrl);
		}
		return customGunItem;
	}

	private async Task<(string filesUrl, string sha, string? glbUrl, string? previewUrl)> UploadArtifactsAsync(string pack, string gun, bool requireGlb, CancellationToken ct, Action<string, int>? progress = null)
	{
		string text = ActiveDir(pack, gun);
		List<string> list = ResourceFiles(text).ToList();
		if (list.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.noEditedFiles"));
		}
		progress?.Invoke("upload", 10);
		string tmpZip = Path.Combine(CacheRoot, "_save_" + Hex(12) + ".zip");
		string sha;
		string filesUrl;
		try
		{
			try
			{
				if (File.Exists(tmpZip))
				{
					File.Delete(tmpZip);
				}
			}
			catch
			{
			}
			using (ZipArchive destination = ZipFile.Open(tmpZip, ZipArchiveMode.Create))
			{
				foreach (string item in list)
				{
					destination.CreateEntryFromFile(item, Path.GetFileName(item));
				}
				string text2 = Path.Combine(text, "_glass.json");
				if (File.Exists(text2))
				{
					destination.CreateEntryFromFile(text2, "_glass.json");
				}
				string text3 = Path.Combine(text, "_glow.json");
				if (File.Exists(text3))
				{
					destination.CreateEntryFromFile(text3, "_glow.json");
				}
				string text4 = Path.Combine(text, "_vanilla_palette.json");
				if (File.Exists(text4))
				{
					destination.CreateEntryFromFile(text4, "_vanilla_palette.json");
				}
				string path = Path.Combine(text, "_anim");
				if (AnimInstallMarked(pack, gun) && Directory.Exists(path))
				{
					string[] files = Directory.GetFiles(path);
					foreach (string text5 in files)
					{
						if (!text5.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) && !text5.EndsWith("_installed.flag", StringComparison.OrdinalIgnoreCase))
						{
							destination.CreateEntryFromFile(text5, "_anim/" + Path.GetFileName(text5));
						}
					}
				}
			}
			sha = Sha256File(tmpZip);
			byte[] bytes = await File.ReadAllBytesAsync(tmpZip, ct);
			filesUrl = (await _supabase.UploadCustomGunFileAsync(bytes, "files", ct)) ?? throw new InvalidOperationException(Loc.T("error.serverRejectedSkinFiles"));
		}
		finally
		{
			try
			{
				File.Delete(tmpZip);
			}
			catch
			{
			}
		}
		progress?.Invoke("upload", 40);
		string glbUrl = null;
		string previewUrl = null;
		try
		{
			string glbPath = _studio.GetGameLikeGlbPath(pack, gun);
			if (File.Exists(glbPath))
			{
				byte[] bytes2 = await File.ReadAllBytesAsync(glbPath, ct);
				glbUrl = await _supabase.UploadCustomGunFileAsync(bytes2, "glb", ct);
				progress?.Invoke("render", 55);
				if (_covers.TryRemove(PKey(pack, gun), out (byte[], DateTime) value) && DateTime.UtcNow - value.Item2 < CoverTtl)
				{
					try
					{
						previewUrl = await _supabase.UploadCustomGunFileAsync(value.Item1, "preview", ct);
					}
					catch (Exception ex)
					{
						LogErr("save/cover", ex);
					}
				}
				if (previewUrl == null)
				{
					previewUrl = await TryRenderPreviewAsync(glbPath, ct);
				}
			}
		}
		catch (Exception ex2)
		{
			LogErr("save/glb", ex2);
			if (requireGlb)
			{
				throw new InvalidOperationException(Loc.T("error.skinPreviewPrepFailed", ("reason", ex2.Message)), ex2);
			}
		}
		if (requireGlb && string.IsNullOrWhiteSpace(glbUrl))
		{
			throw new InvalidOperationException(Loc.T("error.skinPreviewMissingOpenEditor"));
		}
		progress?.Invoke("render", 88);
		return (filesUrl: filesUrl, sha: sha, glbUrl: glbUrl, previewUrl: previewUrl);
	}

	private async Task<(string baseName, string weaponPrefix, string internalName, string category)> ResolveSaveMetaAsync(string pack, string gun, string? category0)
	{
		string internalName = gun;
		string category1 = category0 ?? "";
		string item;
		string item2;
		if (string.Equals(pack, "_custom", StringComparison.OrdinalIgnoreCase))
		{
			CustomGunItem customGunItem = await _customRepo.GetOwnOrPublishedByIdAsync(gun);
			item = customGunItem?.BaseName ?? "";
			item2 = customGunItem?.WeaponPrefix ?? "";
			internalName = (string.IsNullOrWhiteSpace(customGunItem?.InternalName) ? gun : customGunItem.InternalName);
			if (string.IsNullOrWhiteSpace(category1))
			{
				category1 = customGunItem?.Category ?? "assault";
			}
		}
		else if (string.Equals(pack, "_vanilla", StringComparison.OrdinalIgnoreCase))
		{
			string text;
			(item, item2, text) = VanillaMeta(gun);
			if (string.IsNullOrWhiteSpace(category1))
			{
				category1 = text;
			}
		}
		else
		{
			string text2;
			(item, item2, text2) = await ResolveMetaAsync(pack, gun);
			if (string.IsNullOrWhiteSpace(category1))
			{
				category1 = text2;
			}
		}
		if (string.IsNullOrWhiteSpace(category1))
		{
			category1 = "assault";
		}
		return (baseName: item, weaponPrefix: item2, internalName: internalName, category: category1);
	}

	private static (string baseName, string weaponPrefix, string category) VanillaMeta(string internalName)
	{
		Match match = Regex.Match(internalName, "^(w_[a-z]+_)(.+)$");
		if (!match.Success)
		{
			return (baseName: internalName, weaponPrefix: "", category: "assault");
		}
		string value = match.Groups[1].Value;
		return (baseName: match.Groups[2].Value, weaponPrefix: value, category: value switch
		{
			"w_sg_" => "shotgun", 
			"w_pi_" => "pistol", 
			"w_sb_" => "smg", 
			"w_ar_" => "assault", 
			"w_sr_" => "sniper", 
			"w_mg_" => "mg", 
			_ => "assault", 
		});
	}

	private async Task<string?> TryRenderPreviewAsync(string glbPath, CancellationToken ct)
	{
		string workDir = Path.Combine(Path.GetTempPath(), "cgprev_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		try
		{
			if (!RendererBootstrapper.IsAlreadyInstalled())
			{
				RendererBootstrapper.EnsureResult ensureResult = await new RendererBootstrapper().EnsureInstalledAsync(null, ct);
				if (!ensureResult.Success)
				{
					LogErr("save/preview", new InvalidOperationException("рендерер не установлен, превью не рендерю: " + ensureResult.ErrorMessage));
					return null;
				}
			}
			using IDisposable rendererHold = RendererBootstrapper.HoldTrustedInstall();
			if (rendererHold == null)
			{
				LogErr("save/preview", new InvalidOperationException("папка рендерера не прошла проверку защиты лаунчера, превью не рендерю"));
				return null;
			}
			Directory.CreateDirectory(workDir);
			string outPng = Path.Combine(workDir, "preview.webp");
			if (!(await GlbToPngRenderer.RenderAsync(glbPath, outPng, 1280, 800)) || !File.Exists(outPng))
			{
				return null;
			}
			byte[] bytes = await File.ReadAllBytesAsync(outPng, ct);
			return await _supabase.UploadCustomGunFileAsync(bytes, "preview", ct);
		}
		catch (Exception ex)
		{
			LogErr("save/preview", ex);
			return null;
		}
		finally
		{
			try
			{
				Directory.Delete(workDir, recursive: true);
			}
			catch
			{
			}
		}
	}

	private async Task<(string baseName, string weaponPrefix, string category)> ResolveMetaAsync(string gunpackId, string internalName)
	{
		GunpackGun gunpackGun = (await _packs.ListGunsAsync(gunpackId)).FirstOrDefault((GunpackGun x) => string.Equals(x.WeaponPrefix + x.BaseName, internalName, StringComparison.OrdinalIgnoreCase));
		if (gunpackGun != null)
		{
			return (baseName: gunpackGun.BaseName ?? "", weaponPrefix: gunpackGun.WeaponPrefix ?? "", category: string.IsNullOrWhiteSpace(gunpackGun.Category) ? "assault" : gunpackGun.Category);
		}
		return (baseName: internalName, weaponPrefix: "", category: "assault");
	}

	private async Task<object> ListSavesAsync()
	{
		List<CustomGunItem> source;
		try
		{
			source = await _customRepo.MineAsync();
		}
		catch (Exception ex)
		{
			LogErr("saves/list", ex);
			source = new List<CustomGunItem>();
		}
		source = source.Where((CustomGunItem m) => string.IsNullOrEmpty(m.UserGunpackId)).ToList();
		var list = (from m in source
			where m.Status == "saved"
			orderby m.UpdatedAt descending
			select new
			{
				slotId = m.Id,
				name = m.DisplayName,
				pack = "_custom",
				gun = m.Id,
				gunName = m.DisplayName,
				savedAt = m.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
			}).ToList();
		int num = Enumerable.Count(source, (CustomGunItem m) =>
		{
			string status = m.Status;
			return (status == "pending" || status == "published") ? true : false;
		});
		return new
		{
			ok = true,
			slots = list,
			max = 5,
			localSaves = list.Count,
			publications = num,
			used = list.Count + num
		};
	}

	private async Task<object> SaveToSlotAsync(string pack, string gun, string slotId, string name, string owner, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(owner))
		{
			return new
			{
				ok = false,
				error = Loc.T("error.loginRequiredToSave")
			};
		}
		string displayName = (string.IsNullOrWhiteSpace(name) ? gun : name);
		try
		{
			CustomGunItem customGunItem = await UploadAndSaveDraftAsync(pack, gun, string.IsNullOrWhiteSpace(slotId) ? null : slotId, displayName, "", null, owner, ct);
			if (customGunItem == null)
			{
				return new
				{
					ok = false,
					error = Loc.T("error.slotLimitReached", ("limit", 5))
				};
			}
			return new
			{
				ok = true,
				slotId = customGunItem.Id
			};
		}
		catch (Exception ex)
		{
			LogErr("save/slot", ex);
			return new
			{
				ok = false,
				error = ex.Message
			};
		}
	}

	private async Task<object> LoadSlotAsync(string slotId)
	{
		CustomGunItem customGunItem;
		try
		{
			customGunItem = await _customRepo.GetOwnOrPublishedByIdAsync(slotId);
		}
		catch (Exception ex)
		{
			LogErr("save/load", ex);
			return new
			{
				ok = false,
				error = ex.Message
			};
		}
		if (customGunItem == null)
		{
			return new
			{
				ok = false,
				error = Loc.T("error.slotNotFound")
			};
		}
		return new
		{
			ok = true,
			pack = "_custom",
			gun = slotId,
			gunName = customGunItem.DisplayName
		};
	}

	private async Task<object> FlowLimitsJsonAsync()
	{
		List<SupabaseCustomGunRepository.WorkshopAttemptRow> source;
		try
		{
			source = await _customRepo.WorkshopLimitsAsync();
		}
		catch (Exception ex)
		{
			LogErr("limits", ex);
			source = new List<SupabaseCustomGunRepository.WorkshopAttemptRow>();
		}
		return new
		{
			ok = true,
			standard = new
			{
				maxPerGun = 2,
				perGun = source.Where((SupabaseCustomGunRepository.WorkshopAttemptRow r) => r.Flow == "standard").ToDictionary((SupabaseCustomGunRepository.WorkshopAttemptRow r) => r.GunKey, (SupabaseCustomGunRepository.WorkshopAttemptRow r) => r.Used)
			},
			packbase = new
			{
				used = (source.FirstOrDefault((SupabaseCustomGunRepository.WorkshopAttemptRow r) => r.Flow == "packbase")?.Used ?? 0),
				max = 4
			},
			ownpack = new
			{
				used = (source.FirstOrDefault((SupabaseCustomGunRepository.WorkshopAttemptRow r) => r.Flow == "ownpack")?.Used ?? 0),
				max = 2
			},
			gunCap = 64
		};
	}

	private async Task<object> OwnPackStateAsync()
	{
		_ = 1;
		List<SupabaseCustomGunRepository.UserGunpackMineRow> mine;
		List<SupabaseCustomGunRepository.WorkshopAttemptRow> source;
		try
		{
			mine = await _customRepo.UserGunpackMineAsync();
			source = await _customRepo.WorkshopLimitsAsync();
		}
		catch (Exception ex)
		{
			LogErr("ownpack/state", ex);
			return new
			{
				ok = false,
				error = ex.Message
			};
		}
		int used = source.FirstOrDefault((SupabaseCustomGunRepository.WorkshopAttemptRow r) => r.Flow == "ownpack")?.Used ?? 0;
		return new
		{
			ok = true,
			packs = mine.Select((SupabaseCustomGunRepository.UserGunpackMineRow p) => new
			{
				id = p.Id,
				name = p.Name,
				gunCount = p.GunCount
			}).ToList(),
			used = used,
			max = 2,
			gunCap = 64
		};
	}

	private async Task ConsumeFlowAttemptIfOkAsync(object result, string flow, string flowGun, string session)
	{
		bool flag = ((flow == "standard" || flow == "packbase") ? true : false);
		if (!flag || !JsonSerializer.SerializeToElement(result, Json).TryGetProperty("ok", out var value) || value.ValueKind != JsonValueKind.True)
		{
			return;
		}
		string item = FlowSessionKey(flow, flowGun, session);
		lock (_flowLock)
		{
			if (!_consumedFlowSessions.Add(item))
			{
				return;
			}
		}
		try
		{
			await _customRepo.WorkshopConsumeAsync(flow, (flow == "standard") ? flowGun : "");
		}
		catch (Exception ex)
		{
			LogErr("flow/consume", ex);
		}
	}

	private static string FlowSessionKey(string flow, string flowGun, string session)
	{
		return flow + "|" + flowGun + "|" + (string.IsNullOrWhiteSpace(session) ? "-" : session);
	}

	private async Task<object> SaveOwnPackGunAsync(string pack, string gun, string packId, string packName, string name, string owner, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(owner))
		{
			return new
			{
				ok = false,
				error = Loc.T("error.loginRequiredToBuildOwnGunpack")
			};
		}
		string displayName = (string.IsNullOrWhiteSpace(name) ? gun : name);
		try
		{
			SetProgress(pack, gun, "upload", 5);
			var (filesUrl, sha, glbUrl, previewUrl) = await UploadArtifactsAsync(pack, gun, requireGlb: true, ct, (string phase, int pct) =>
			{
				SetProgress(pack, gun, phase, pct);
			});
			SetProgress(pack, gun, "publish", 92);
			(string, string, string, string) tuple2 = await ResolveSaveMetaAsync(pack, gun, null);
			string item = tuple2.Item1;
			string item2 = tuple2.Item2;
			string item3 = tuple2.Item3;
			string item4 = tuple2.Item4;
			SupabaseCustomGunRepository.UserGunpackSaveResult userGunpackSaveResult = await _customRepo.UserGunpackSaveGunAsync(string.IsNullOrWhiteSpace(packId) ? null : packId, string.IsNullOrWhiteSpace(packName) ? null : packName, item, item2, item3, displayName, item4, glbUrl, previewUrl, filesUrl, sha);
			SetProgress(pack, gun, "done", 100);
			return new
			{
				ok = true,
				packId = userGunpackSaveResult.PackId,
				packName = userGunpackSaveResult.PackName,
				gunId = userGunpackSaveResult.GunId,
				gunCount = userGunpackSaveResult.GunCount,
				gunCap = 64
			};
		}
		catch (Exception ex)
		{
			SetProgress(pack, gun, "error", 0);
			LogErr("ownpack/save", ex);
			return new
			{
				ok = false,
				error = FriendlyOwnPackError(ex)
			};
		}
	}

	private static string FriendlyOwnPackError(Exception ex)
	{
		string text = ex.Message ?? "";
		if (text.Contains("limit_reached", StringComparison.OrdinalIgnoreCase))
		{
			return Loc.T("error.flowLimitOwnPack", ("limit", 2));
		}
		if (text.Contains("gun limit reached", StringComparison.OrdinalIgnoreCase))
		{
			return Loc.T("error.ownPackGunCapReached", ("limit", 64));
		}
		return text;
	}

	private async Task<object> DeleteSlotAsync(string slotId)
	{
		try
		{
			await _customRepo.DeleteAsync(slotId);
			return new
			{
				ok = true
			};
		}
		catch (Exception ex)
		{
			LogErr("save/delete", ex);
			return new
			{
				ok = false,
				error = ex.Message
			};
		}
	}

	private string ActiveDir(string pack, string gun)
	{
		string text = Path.Combine(WorkRoot, Safe(pack), Safe(gun));
		if (!Directory.Exists(text))
		{
			return Path.Combine(ExtractRoot, Safe(pack), Safe(gun));
		}
		return text;
	}

	private static bool HasYdr(string dir)
	{
		if (Directory.Exists(dir))
		{
			return Directory.GetFiles(dir, "*.ydr").Length != 0;
		}
		return false;
	}

	private string AnimMarkerPath(string pack, string gun)
	{
		return Path.Combine(ActiveDir(pack, gun), "_anim", "_installed.flag");
	}

	private bool AnimInstallMarked(string pack, string gun)
	{
		return File.Exists(AnimMarkerPath(pack, gun));
	}

	private void MarkAnimInstalled(string pack, string gun)
	{
		try
		{
			string path = AnimMarkerPath(pack, gun);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(path, "1");
		}
		catch (Exception ex)
		{
			LogErr("anim/mark", ex);
		}
	}

	private void ClearAnimInstalled(string pack, string gun)
	{
		try
		{
			string path = AnimMarkerPath(pack, gun);
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (Exception ex)
		{
			LogErr("anim/unmark", ex);
		}
	}

	private static IEnumerable<string> ResourceFiles(string dir)
	{
		if (!Directory.Exists(dir))
		{
			return Enumerable.Empty<string>();
		}
		return from f in Directory.GetFiles(dir)
			where f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
			select f;
	}

	private static Dictionary<string, byte[]> ReadDirFiles(string dir)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in ResourceFiles(dir))
		{
			dictionary[Path.GetFileName(item)] = File.ReadAllBytes(item);
		}
		return dictionary;
	}

	private static string Safe(string s)
	{
		string text = new string(s.Where((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '_') ? true : false);
				flag = flag2;
			}
			return flag;
		}).ToArray());
		if (text.Length != 0)
		{
			return text;
		}
		return "x";
	}

	private static string Sanitize(string s)
	{
		string text = new string(s.Where((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '_') ? true : false);
				flag = flag2;
			}
			return flag;
		}).ToArray());
		if (text.Length != 0)
		{
			return text;
		}
		return "anon";
	}

	private static string Hex(int n)
	{
		return Guid.NewGuid().ToString("N").Substring(0, Math.Min(n, 32));
	}

	private static string Sha256File(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = File.OpenRead(path);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}

	private static float[] Floats(string b64)
	{
		if (string.IsNullOrEmpty(b64))
		{
			return Array.Empty<float>();
		}
		byte[] array = Convert.FromBase64String(b64);
		float[] array2 = new float[array.Length / 4];
		Buffer.BlockCopy(array, 0, array2, 0, array2.Length * 4);
		return array2;
	}

	private static int[] Ints(string b64)
	{
		if (string.IsNullOrEmpty(b64))
		{
			return Array.Empty<int>();
		}
		byte[] array = Convert.FromBase64String(b64);
		int[] array2 = new int[array.Length / 4];
		Buffer.BlockCopy(array, 0, array2, 0, array2.Length * 4);
		return array2;
	}

	private static float[]? NFloats(string? b64)
	{
		if (!string.IsNullOrEmpty(b64))
		{
			return Floats(b64);
		}
		return null;
	}

	private static int[]? NInts(string? b64)
	{
		if (!string.IsNullOrEmpty(b64))
		{
			return Ints(b64);
		}
		return null;
	}

	private async Task<VanillaAssetRow?> GetVanillaAssetAsync(string internalName, CancellationToken ct)
	{
		if (_vanillaAssets == null)
		{
			await _vanillaAssetsGate.WaitAsync(ct);
			try
			{
				if (_vanillaAssets == null)
				{
					_vanillaAssets = await _supabase.SelectAllPagedAsync<VanillaAssetRow>("vanilla_gun_assets", "select=internal_name,files_url,sha256,size_bytes", "internal_name.asc", 1000, ct);
				}
			}
			finally
			{
				_vanillaAssetsGate.Release();
			}
		}
		return _vanillaAssets.FirstOrDefault((VanillaAssetRow r) => string.Equals(r.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
	}

	private ApiResponse HandleGlow(string pack, string gun, byte[] body)
	{
		GlowReqDto glowReqDto;
		try
		{
			glowReqDto = JsonSerializer.Deserialize<GlowReqDto>(body, new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive = true
			}) ?? new GlowReqDto();
		}
		catch (JsonException)
		{
			return ApiResponse.Error(400, "bad json");
		}
		GlowState glow = _studio.SetGlow(pack, gun, glowReqDto.Textures ?? Array.Empty<string>(), GlowService.ParseMode(glowReqDto.Mode), glowReqDto.Intensity ?? 2f);
		return ApiResponse.JsonOk(JsonSerializer.Serialize(new
		{
			ok = true,
			glow = glow
		}));
	}
}
