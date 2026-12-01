using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Admin;

namespace MiamiGraphics.Shell.Services;

public sealed class GunSkinEditor
{
	private sealed record Draft(string WorkDir, string BaseName, string WeaponPrefix, string Category, string DisplayName, string? CustomGunId);

	private sealed class GunRow
	{
		[JsonPropertyName("gunpack_id")]
		public string? GunpackId { get; set; }

		[JsonPropertyName("base_name")]
		public string? BaseName { get; set; }

		[JsonPropertyName("weapon_prefix")]
		public string? WeaponPrefix { get; set; }

		[JsonPropertyName("category")]
		public string? Category { get; set; }

		[JsonPropertyName("files")]
		public List<string>? Files { get; set; }
	}

	private readonly IGunpackRepository _packs;

	private readonly SupabaseClient _supabase;

	private readonly SupabaseCustomGunRepository _customRepo;

	private readonly IRemoteStorage _remoteStorage;

	private readonly ISelectedGunsInstaller _selectedGuns;

	private readonly PackZipCache _packZip = new PackZipCache();

	private const int FreeSlots = 5;

	private static readonly ISelectedGunsInstaller.EmitProgress NoopEmit = (string _, int _, string? _, string? _) =>
	{
	};

	private readonly ConcurrentDictionary<string, Draft> _drafts = new ConcurrentDictionary<string, Draft>();

	private static string Root => AppDataRoot.Dir("gunskins");

	public GunSkinEditor(IGunpackRepository packs, SupabaseClient supabase, SupabaseCustomGunRepository customRepo, IRemoteStorage remoteStorage, ISelectedGunsInstaller selectedGuns)
	{
		_packs = packs;
		_supabase = supabase;
		_customRepo = customRepo;
		_remoteStorage = remoteStorage;
		_selectedGuns = selectedGuns;
	}

	private static string Hex(int n)
	{
		return Guid.NewGuid().ToString("N").Substring(0, n);
	}

	public async Task<WorkshopSessionDto> OpenAsync(WorkshopOpenRequestDto req, CancellationToken ct = default(CancellationToken))
	{
		string draftId = "draft_" + Hex(8);
		string workDir = Path.Combine(Root, draftId);
		Directory.CreateDirectory(workDir);
		string customGunId = null;
		string baseName;
		string weaponPrefix;
		string category;
		string displayName;
		if (!string.IsNullOrWhiteSpace(req.CustomGunId))
		{
			CustomGunItem customGunItem = (await _customRepo.GetOwnOrPublishedByIdAsync(req.CustomGunId)) ?? throw new InvalidOperationException(Loc.T("error.skinNotFound"));
			customGunId = customGunItem.Id;
			baseName = customGunItem.BaseName;
			weaponPrefix = customGunItem.WeaponPrefix;
			category = customGunItem.Category;
			displayName = customGunItem.DisplayName;
			if (string.IsNullOrWhiteSpace(customGunItem.FilesUrl))
			{
				(baseName, weaponPrefix, category) = await ResolveBaseIntoAsync(customGunItem.InternalName, workDir, ct);
			}
			else
			{
				await DownloadAndExtractAsync(customGunItem.FilesUrl, workDir, ct);
			}
		}
		else
		{
			string internalName = req.BaseInternalName ?? throw new ArgumentException(Loc.T("error.gunSkin.baseOrCustomRequired"));
			(string, string, string) tuple2 = await ResolveBaseIntoAsync(internalName, workDir, ct);
			baseName = tuple2.Item1;
			weaponPrefix = tuple2.Item2;
			category = tuple2.Item3;
			displayName = Loc.T("misc.newSkin");
		}
		List<WorkshopTextureDto> textures = (from t in GunSkinTextures.List(workDir)
			select new WorkshopTextureDto(t.Name, t.Width, t.Height, t.Role, "data:image/png;base64," + Convert.ToBase64String(t.Png))).ToList();
		_drafts[draftId] = new Draft(workDir, baseName, weaponPrefix, category, displayName, customGunId);
		return new WorkshopSessionDto(draftId, customGunId, displayName, baseName, weaponPrefix, category, null, textures);
	}

	private async Task<(string baseName, string weaponPrefix, string category)> ResolveBaseIntoAsync(string internalName, string workDir, CancellationToken ct)
	{
		GunRow g = (await _supabase.SelectAsync<GunRow>("gunpack_guns", "select=gunpack_id,base_name,weapon_prefix,category,files&limit=4000", ct)).FirstOrDefault((GunRow x) =>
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
		}) ?? throw new InvalidOperationException(Loc.T("error.gunNotInAnyPack", ("gun", internalName)));
		GunpackItem gunpackItem = (await _packs.GetByIdAsync(g.GunpackId)) ?? throw new InvalidOperationException(Loc.T("error.sourcePackNotFound"));
		if (string.IsNullOrWhiteSpace(gunpackItem.PackZipUrl) || string.IsNullOrWhiteSpace(gunpackItem.PackZipSha256))
		{
			throw new InvalidOperationException(Loc.T("error.sourcePackNoPackZip"));
		}
		Dictionary<string, byte[]> dictionary = PackZipCache.ExtractFiles(await _packZip.EnsurePackZipAsync(gunpackItem.PackZipUrl, gunpackItem.PackZipSha256, gunpackItem.PackZipSize, null, ct), g.Files);
		if (dictionary.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.gunFilesExtractFailed"));
		}
		foreach (var (path, bytes) in dictionary)
		{
			await File.WriteAllBytesAsync(Path.Combine(workDir, path), bytes, ct);
		}
		return (baseName: g.BaseName ?? "", weaponPrefix: g.WeaponPrefix ?? "", category: string.IsNullOrWhiteSpace(g.Category) ? "assault" : g.Category);
	}

	private static async Task DownloadAndExtractAsync(string url, string workDir, CancellationToken ct)
	{
		string tmpZip = Path.Combine(workDir, "_src.zip");
		using (ZipArchive zipArchive = await DownloadedZip.DownloadAndOpenAsync(url, tmpZip, null, ct))
		{
			foreach (ZipArchiveEntry entry in zipArchive.Entries)
			{
				if (!string.IsNullOrEmpty(entry.Name))
				{
					if (entry.FullName.Replace('\\', '/').StartsWith("_anim/", StringComparison.OrdinalIgnoreCase))
					{
						string text = Path.Combine(workDir, "_anim");
						Directory.CreateDirectory(text);
						entry.ExtractToFile(SafePath.ResolveLeafInside(text, entry.Name, Loc.T("misc.animDetailFileFromArchive")), overwrite: true);
					}
					else if (entry.Name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || entry.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) || entry.Name.Equals("_glass.json", StringComparison.OrdinalIgnoreCase) || entry.Name.Equals("_glow.json", StringComparison.OrdinalIgnoreCase))
					{
						entry.ExtractToFile(SafePath.ResolveLeafInside(workDir, entry.Name, Loc.T("misc.gunFileFromArchive")), overwrite: true);
					}
				}
			}
		}
		try
		{
			File.Delete(tmpZip);
		}
		catch
		{
		}
	}

	public Task<WorkshopReplaceResultDto> ReplaceTextureAsync(string draftId, string textureName, string pngBase64)
	{
		Draft draft = Get(draftId);
		GunSkinTextures.Replace(pngBytes: BridgeResources.TakeBytes(pngBase64), gunDir: draft.WorkDir, name: textureName);
		return Task.FromResult(new WorkshopReplaceResultDto(null));
	}

	public Task SaveDraftAsync(string draftId)
	{
		Get(draftId);
		return Task.CompletedTask;
	}

	public async Task ApplyToGameAsync(string draftId, CancellationToken ct = default(CancellationToken))
	{
		Draft draft = Get(draftId);
		Dictionary<string, byte[]> dictionary = ReadDirFiles(draft.WorkDir);
		if (dictionary.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.noEditedFiles"));
		}
		string text = draft.WeaponPrefix + draft.BaseName;
		InjectResultDto injectResultDto = await _selectedGuns.ApplyStandaloneCustomAsync(text, draft.DisplayName ?? text, draft.CustomGunId ?? "", dictionary, NoopEmit, ct);
		if (!injectResultDto.Success)
		{
			throw new InvalidOperationException(injectResultDto.ErrorMessage ?? Loc.T("error.skinInstallFailed"));
		}
	}

	public async Task<CustomGunItem> PublishAsync(string draftId, WorkshopPublishMetaDto meta, string ownerUserId, string ownerName, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(ownerUserId))
		{
			throw new InvalidOperationException(Loc.T("error.loginRequiredToPublishSkins"));
		}
		Draft d = Get(draftId);
		string tmpZip = Path.Combine(Root, draftId + "_pub.zip");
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
			foreach (string item in ResourceFiles(d.WorkDir))
			{
				destination.CreateEntryFromFile(item, Path.GetFileName(item));
			}
		}
		string sha = Sha256File(tmpZip);
		string filesUrl;
		try
		{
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
		string glbPath = Path.Combine(d.WorkDir, "_publish.glb");
		string glbUrl;
		try
		{
			string ydrPath = TextureStudio.PickSourceYdr(d.WorkDir) ?? throw new FileNotFoundException(Loc.T("error.draftHasNoYdr"));
			List<string> externalYtdPaths = (from p in Directory.GetFiles(d.WorkDir, "*.ytd")
				orderby p.Contains("_hi", StringComparison.OrdinalIgnoreCase) ? 1 : 0
				select p).ToList();
			if (!(await YdrToGltfConverter.ConvertAsync(ydrPath, glbPath, externalYtdPaths)) || !File.Exists(glbPath))
			{
				throw new InvalidOperationException(Loc.T("error.glbConversionFailed"));
			}
			byte[] bytes2 = await File.ReadAllBytesAsync(glbPath, ct);
			glbUrl = (await _supabase.UploadCustomGunFileAsync(bytes2, "glb", ct)) ?? throw new InvalidOperationException(Loc.T("error.serverRejectedSkinPreview"));
		}
		catch (Exception ex)
		{
			throw new InvalidOperationException(Loc.T("error.skinPreviewPrepFailed", ("reason", ex.Message)), ex);
		}
		finally
		{
			try
			{
				if (File.Exists(glbPath))
				{
					File.Delete(glbPath);
				}
			}
			catch
			{
			}
		}
		string internalName = d.WeaponPrefix + d.BaseName;
		bool createdNewRow = string.IsNullOrWhiteSpace(d.CustomGunId);
		CustomGunItem customGunItem = await _customRepo.SaveDraftAsync(createdNewRow ? null : d.CustomGunId, d.BaseName, d.WeaponPrefix, internalName, meta.DisplayName, meta.Description, meta.Category, glbUrl, filesUrl, sha);
		if (customGunItem == null)
		{
			customGunItem = (await _customRepo.SaveDraftAsync(null, d.BaseName, d.WeaponPrefix, internalName, meta.DisplayName, meta.Description, meta.Category, glbUrl, filesUrl, sha)) ?? throw new InvalidOperationException(Loc.T("error.skinSaveFailed"));
		}
		CustomGunItem result = customGunItem;
		try
		{
			result = (await _customRepo.PublishSecureAsync(result.Id)) ?? throw new InvalidOperationException(Loc.T("error.skinSavedNotSentToModeration"));
		}
		catch when (createdNewRow)
		{
			try
			{
				await _customRepo.DeleteAsync(result.Id);
			}
			catch
			{
			}
			throw;
		}
		_drafts.TryRemove(draftId, out Draft _);
		try
		{
			if (Directory.Exists(d.WorkDir))
			{
				Directory.Delete(d.WorkDir, recursive: true);
			}
		}
		catch
		{
		}
		return result;
	}

	public async Task InstallAsync(string customGunId, CancellationToken ct = default(CancellationToken))
	{
		CustomGunItem row = (await _customRepo.GetPublishedByIdAsync(customGunId)) ?? throw new InvalidOperationException(Loc.T("error.skinNotFound"));
		if (string.IsNullOrWhiteSpace(row.FilesUrl))
		{
			throw new InvalidOperationException(Loc.T("error.skinHasNoFilesYet"));
		}
		string tmp = Path.Combine(Root, "_install_" + Hex(8));
		Directory.CreateDirectory(tmp);
		try
		{
			await DownloadAndExtractAsync(row.FilesUrl, tmp, ct);
			Dictionary<string, byte[]> files = ReadDirFiles(tmp);
			if (files.Count == 0)
			{
				throw new InvalidOperationException(Loc.T("error.skinNoResourceFiles"));
			}
			await GunpackAttachmentsLookService.AddAttachmentStubsIfUserPackHidesAsync(row.UserGunpackId, files);
			string internalName = ((!string.IsNullOrWhiteSpace(row.InternalName)) ? row.InternalName : (row.WeaponPrefix + row.BaseName));
			string displayName = row.DisplayName ?? internalName;
			GlassState glassState = ReadGlassState(tmp);
			if (glassState != null && glassState.Any)
			{
				foreach (string item in files.Keys.ToList())
				{
					try
					{
						byte[] array = (item.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) ? GlassService.TransformYdr(files[item], glassState) : GlassService.TransformYtd(files[item], glassState));
						if (array != null)
						{
							files[item] = array;
						}
					}
					catch
					{
					}
				}
			}
			GlowState glowState = TextureStudio.ReadGlow(tmp);
			if (glowState.Any)
			{
				foreach (string item2 in files.Keys.ToList())
				{
					files[item2] = TextureStudio.ApplyGlow(item2, files[item2], glowState);
				}
			}
			bool animInstalled = false;
			string path = Path.Combine(tmp, "_anim", "_request.json");
			if (File.Exists(path) && Directory.GetFiles(Path.Combine(tmp, "_anim"), "*.ydr").Length != 0)
			{
				try
				{
					AnimatedDetailService.GenRequest genRequest = JsonSerializer.Deserialize<AnimatedDetailService.GenRequest>(await File.ReadAllBytesAsync(path, ct), new JsonSerializerOptions
					{
						IncludeFields = true
					});
					if (genRequest != null)
					{
						AnimatedDetailService.GameInstallSet gameInstallSet = AnimatedDetailService.BuildGameInstall(genRequest, internalName);
						Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(files, StringComparer.OrdinalIgnoreCase);
						foreach (var (key, value) in gameInstallSet.StreamedFiles)
						{
							dictionary[key] = value;
						}
						List<TargetDlcEditor.AnimLooseFile> looseFiles = gameInstallSet.LooseFiles.Select((AnimatedDetailService.GameLooseEntry e) => new TargetDlcEditor.AnimLooseFile(e.RelPath, e.Bytes, e.FileType, e.Contents)).ToList();
						(string, string, byte[])? updateRpfPatch = ((gameInstallSet.UpdateRpfMeta != null) ? new (string, string, byte[])?((gameInstallSet.UpdateRpfMeta.DlcName, gameInstallSet.UpdateRpfMeta.RelPath, gameInstallSet.UpdateRpfMeta.Bytes)) : (((string, string, byte[])?)null));
						InjectResultDto injectResultDto = await _selectedGuns.ApplyStandaloneAnimAsync(internalName, displayName, customGunId, dictionary, looseFiles, updateRpfPatch, NoopEmit, ct);
						if (!injectResultDto.Success)
						{
							throw new InvalidOperationException(injectResultDto.ErrorMessage ?? Loc.T("error.animDetailInstallFailed"));
						}
						animInstalled = true;
					}
				}
				catch (ArgumentException)
				{
				}
			}
			if (!animInstalled)
			{
				InjectResultDto injectResultDto2 = await _selectedGuns.ApplyStandaloneCustomAsync(internalName, displayName, customGunId, files, NoopEmit, ct);
				if (!injectResultDto2.Success)
				{
					throw new InvalidOperationException(injectResultDto2.ErrorMessage ?? Loc.T("error.skinInstallFailed"));
				}
			}
			_customRepo.IncrementDownloadsAsync(customGunId);
		}
		finally
		{
			try
			{
				Directory.Delete(tmp, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static GlassState? ReadGlassState(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "_glass.json");
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<GlassState>(File.ReadAllText(path));
			}
		}
		catch
		{
		}
		return null;
	}

	private Draft Get(string draftId)
	{
		if (!_drafts.TryGetValue(draftId, out Draft value))
		{
			throw new InvalidOperationException(Loc.T("error.workshopSessionNotFound"));
		}
		return value;
	}

	private static IEnumerable<string> ResourceFiles(string dir)
	{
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

	private static string Sha256File(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = File.OpenRead(path);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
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
}
