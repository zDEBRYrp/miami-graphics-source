using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.InstallEngine;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Admin;
using MiamiGraphics.Shell.Bridge;

namespace MiamiGraphics.Shell.Services;

public sealed class GunpackInstaller
{
	public delegate void EmitProgress(string phase, int percent, string? errorMessage, string? detailMessage);

	public sealed record ReleaseGate(DateTime? ReleaseAt, DateTime ServerNowUtc, long SecondsLeft, bool Locked);

	private sealed class TemplateRow
	{
		public string? GunsRpfUrl { get; set; }

		public string? GunsRpfSha256 { get; set; }

		public long? GunsRpfSize { get; set; }
	}

	public sealed class AnimLayerCommit
	{
		public Func<Task>? Commit { get; set; }

		public Action? Drop { get; set; }
	}

	public const string PROGRESS_EVENT = "gunpack:installProgress";

	private const string TARGET_DLC_REL_PATH = "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf";

	private const string MIAMI_WEAPON_RPF_NAME = "miami_weapon.rpf";

	private const string ANIM_BUNDLE_NAME = "anim_bundle.zip";

	private const string ANIM_WORK_DIR = "anim";

	private const string ANIM_SNAPSHOT_DIR = "anim_snapshot";

	private const string ANIM_REMOVE_DIR = "anim_remove";

	private readonly IGunpackRepository _packs;

	private readonly IRemoteStorage _storage;

	private readonly IAdminConfigService _adminConfig;

	private readonly SupabaseClient _supabase;

	private readonly ISelectedGunsInstaller _selectedGuns;

	private readonly string _stateFilePath;

	private readonly SemaphoreSlim _stateLock = new SemaphoreSlim(1, 1);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	private static string AdminDir => Path.GetDirectoryName(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "admin", "x"));

	public GunpackInstaller(IGunpackRepository packs, IRemoteStorage storage, IAdminConfigService adminConfig, SupabaseClient supabase, ISelectedGunsInstaller selectedGuns)
	{
		_packs = packs;
		_storage = storage;
		_adminConfig = adminConfig;
		_supabase = supabase;
		_selectedGuns = selectedGuns;
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "admin");
		Directory.CreateDirectory(text);
		_stateFilePath = Path.Combine(text, "installed_gunpack.json");
	}

	private static ISelectedGunsInstaller.EmitProgress BandedRebuildEmit(EmitProgress outer, int from, int to)
	{
		return (string phase, int percent, string? errorMessage, string? detailMessage) =>
		{
			if (!string.Equals(phase, "error", StringComparison.Ordinal))
			{
				if (string.Equals(phase, "done", StringComparison.Ordinal))
				{
					outer("installing", to, null, detailMessage);
				}
				else
				{
					int percent2 = ((percent < 0) ? percent : (from + (int)Math.Round((double)((to - from) * Math.Clamp(percent, 0, 100)) / 100.0)));
					outer(phase, percent2, errorMessage, detailMessage);
				}
			}
		};
	}

	public async Task<InstalledGunpackState> GetInstalledStateAsync()
	{
		await _stateLock.WaitAsync();
		try
		{
			return await ReadStateAsync();
		}
		finally
		{
			_stateLock.Release();
		}
	}

	private static async Task<JsonElement?> ReadSelectedGunsStateRawAsync()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "admin", "selected_guns.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(path));
			return jsonDocument.RootElement.Clone();
		}
		catch (Exception)
		{
			return null;
		}
	}

	public async Task<bool> IsInstalledAsync(string gunpackId)
	{
		if (string.IsNullOrWhiteSpace(gunpackId))
		{
			return false;
		}
		return string.Equals((await GetInstalledStateAsync()).ActiveGunpackId, gunpackId, StringComparison.OrdinalIgnoreCase);
	}

	public async Task<bool> ReconcileStateAsync(string gtaPath)
	{
		InstalledGunpackState state = await GetInstalledStateAsync();
		if (state.IsAnimated)
		{
			string updateRpf = Path.Combine(gtaPath, "update", "update.rpf");
			bool? flag = ((!File.Exists(updateRpf)) ? new bool?(false) : (await Task.Run(() => AnimatedGunpackService.TryIsApplied(updateRpf, state.AnimSnapshotDir))));
			bool? flag2 = flag;
			if (!flag2.HasValue)
			{
				return false;
			}
			if (flag2 == true)
			{
				return false;
			}
			DeleteDirQuiet(state.AnimSnapshotDir);
			await SaveStateAsync(new InstalledGunpackState());
			return true;
		}
		string target = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		string template = Path.Combine(WorkDirDefaults.ResultBaseDir, "backup", "dlc.rpf");
		bool stateClaimsInstalled = !string.IsNullOrEmpty(state.ActiveGunpackId);
		bool dlcExists = File.Exists(target);
		Stopwatch reconcileSw = Stopwatch.StartNew();
		bool? weaponInsideTri = (dlcExists ? TargetDlcEditor.TryRpfExistsInsideTarget(target, "miami_weapon.rpf") : new bool?(false));
		if ((stateClaimsInstalled & dlcExists) && !weaponInsideTri.HasValue)
		{
			GunsmithShadow.Reconcile(target, installed: true, "unknown", null, reconcileSw.ElapsedMilliseconds);
			return false;
		}
		bool weaponInside = weaponInsideTri == true;
		JsonElement? jsonElement = await ReadSelectedGunsStateRawAsync();
		bool flag3 = jsonElement.HasValue && jsonElement.Value.TryGetProperty("guns", out var value) && value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0;
		bool flag4 = false;
		_ = string.Empty;
		if (stateClaimsInstalled && !dlcExists)
		{
			flag4 = true;
		}
		else if (stateClaimsInstalled && !weaponInside)
		{
			flag4 = true;
		}
		else if (stateClaimsInstalled && !flag3 && !string.IsNullOrEmpty(state.WeaponsRpfSha256))
		{
			if (string.Equals(TargetDlcEditor.ComputeEmbeddedRpfSha256(target, "miami_weapon.rpf"), state.WeaponsRpfSha256, StringComparison.OrdinalIgnoreCase))
			{
			}
		}
		else
		{
			_ = stateClaimsInstalled & flag3;
		}
		GunsmithShadow.Reconcile(target, stateClaimsInstalled, flag4 ? "drift" : "match", dlcExists ? weaponInsideTri : ((bool?)null), reconcileSw.ElapsedMilliseconds);
		if (!flag4)
		{
			return false;
		}
		await SaveStateAsync(new InstalledGunpackState());
		if (File.Exists(template))
		{
			try
			{
				TargetDlcEditor.RebuildFromTemplate(template, target, null, null);
			}
			catch (Exception)
			{
			}
		}
		else if (dlcExists)
		{
			try
			{
				TargetDlcEditor.DeleteTargetDlc(target);
			}
			catch (Exception)
			{
			}
		}
		return true;
	}

	public async Task<GunpackVerifyReport> VerifyInstalledAsync(string gtaPath)
	{
		InstalledGunpackState state = await GetInstalledStateAsync();
		string target = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		if (string.IsNullOrEmpty(state.ActiveGunpackId))
		{
			return new GunpackVerifyReport(Ok: true, TargetDlcExists: false, RpfPresentInDlc: false, null, null, Loc.T("verify.nothingInstalled"));
		}
		if (state.IsAnimated)
		{
			string updateRpf = Path.Combine(gtaPath, "update", "update.rpf");
			bool? flag = ((!File.Exists(updateRpf)) ? new bool?(false) : (await Task.Run(() => AnimatedGunpackService.TryIsApplied(updateRpf, state.AnimSnapshotDir))));
			bool? flag2 = flag;
			GunpackVerifyReport result;
			if (flag2.HasValue)
			{
				result = ((flag2 != true) ? new GunpackVerifyReport(Ok: false, File.Exists(target), RpfPresentInDlc: false, state.WeaponsRpfSha256, null, Loc.T("verify.animPackMissing")) : new GunpackVerifyReport(Ok: true, File.Exists(target), RpfPresentInDlc: false, state.WeaponsRpfSha256, null, Loc.T("verify.animPackIntact")));
			}
			else
			{
				result = new GunpackVerifyReport(Ok: false, File.Exists(target), RpfPresentInDlc: false, state.WeaponsRpfSha256, null, Loc.T("verify.animPackUnreadable"));
			}
			return result;
		}
		if (!File.Exists(target))
		{
			return new GunpackVerifyReport(Ok: false, TargetDlcExists: true, RpfPresentInDlc: false, state.WeaponsRpfSha256, null, Loc.T("verify.packInStateButTargetDlcMissing"));
		}
		if (!TargetDlcEditor.RpfExistsInsideTarget(target, "miami_weapon.rpf"))
		{
			return new GunpackVerifyReport(Ok: false, TargetDlcExists: true, RpfPresentInDlc: false, state.WeaponsRpfSha256, null, Loc.T("verify.weaponRpfMissingInDlc"));
		}
		string text = TargetDlcEditor.ComputeEmbeddedRpfSha256(target, "miami_weapon.rpf");
		bool flag3 = string.Equals(text, state.WeaponsRpfSha256, StringComparison.OrdinalIgnoreCase);
		return new GunpackVerifyReport(flag3, TargetDlcExists: true, RpfPresentInDlc: true, state.WeaponsRpfSha256, text, flag3 ? Loc.T("verify.installedPackIntact") : Loc.T("verify.packShaMismatch"));
	}

	public async Task<InjectResultDto> InstallFullAsync(string gunpackId, string gtaPath, string exeVersion, EmitProgress emit, CancellationToken ct, Guid? variantId = null)
	{
		if (string.IsNullOrWhiteSpace(gunpackId))
		{
			return Fail(Loc.T("error.gunpackIdMissing"), emit);
		}
		if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
		{
			return Fail(Loc.T("error.gtaNotFoundAdminSettingsPaths"), emit);
		}
		emit("starting", 0, null, null);
		GunpackItem pack = await _packs.GetByIdAsync(gunpackId);
		if (pack == null)
		{
			return Fail(Loc.T("error.packNotInCatalog", ("id", gunpackId)), emit);
		}
		ReleaseGate releaseGate = await GetReleaseGateAsync(pack);
		if (releaseGate.Locked)
		{
			return Fail(Loc.T("error.gunpackNotReleasedYet", ("pack", string.IsNullOrEmpty(pack.Name) ? gunpackId : pack.Name), ("left", FormatLeft(releaseGate.SecondsLeft))), emit);
		}
		if (pack.IsAnimated)
		{
			return await InstallAnimatedAsync(pack, gtaPath, emit, ct);
		}
		InstalledGunpackState prevState = await ReadStateAsync();
		if (prevState.IsAnimated)
		{
			emit("installing", 1, null, Loc.T("install.animRemovingPrevious", ("pack", prevState.ActiveGunpackName ?? prevState.ActiveGunpackId ?? "?")));
			var (flag, item) = await RemoveAnimatedOverlayAsync(gtaPath, prevState, BandedEmit(emit, "installing", 1, 4), ct);
			if (!flag)
			{
				return Fail(Loc.T("error.animPackPreviousRemoveFailed", ("pack", prevState.ActiveGunpackName ?? prevState.ActiveGunpackId ?? "?"), ("reason", item)), emit);
			}
		}
		string weaponsUrl = pack.WeaponsRpfUrl;
		long weaponsSize = pack.WeaponsRpfSize;
		string weaponsSha256 = pack.WeaponsRpfSha256;
		string variantLabel = string.Empty;
		string packZipUrl = pack.PackZipUrl;
		string packZipSha = pack.PackZipSha256;
		List<GunpackVariant> list = await _packs.ListVariantsAsync(gunpackId);
		if (list.Count > 0)
		{
			GunpackVariant gunpackVariant = null;
			if (variantId.HasValue)
			{
				Guid vid = variantId.GetValueOrDefault();
				if (vid != Guid.Empty)
				{
					gunpackVariant = list.FirstOrDefault((GunpackVariant v) => v.Id == vid);
				}
			}
			if (gunpackVariant == null)
			{
				gunpackVariant = list.FirstOrDefault((GunpackVariant v) => v.IsDefault) ?? list[0];
			}
			weaponsUrl = gunpackVariant.WeaponsRpfUrl;
			weaponsSize = gunpackVariant.WeaponsRpfSize;
			weaponsSha256 = gunpackVariant.WeaponsRpfSha256;
			variantLabel = gunpackVariant.Name;
			if (!string.IsNullOrWhiteSpace(gunpackVariant.PackZipUrl) && !string.IsNullOrWhiteSpace(gunpackVariant.PackZipSha256))
			{
				packZipUrl = gunpackVariant.PackZipUrl;
				packZipSha = gunpackVariant.PackZipSha256;
			}
		}
		if (string.IsNullOrWhiteSpace(weaponsUrl))
		{
			return Fail(Loc.T("error.packVariantNoWeaponRpfUrl"), emit);
		}
		if (string.IsNullOrWhiteSpace(weaponsSha256))
		{
			return Fail(Loc.T("error.packVariantNoWeaponRpfSha"), emit);
		}
		string displayName = (string.IsNullOrEmpty(pack.Name) ? gunpackId : pack.Name);
		if (!string.IsNullOrEmpty(variantLabel))
		{
			displayName = displayName + " (" + variantLabel + ")";
		}
		emit("resolving_version", 5, null, Loc.T("install.gtaVersion", ("version", exeVersion)));
		(string, string, long, bool) tuple2 = await TryGetTemplateMetaAsync();
		var (templateUrlFromDb, templateSha, templateSize, _) = tuple2;
		if (!tuple2.Item4)
		{
			return Fail(Loc.T("error.catalogMetaUnavailableForTemplate"), emit);
		}
		if (string.IsNullOrEmpty(templateSha))
		{
			return Fail(Loc.T("error.templateShaMissingInCatalog"), emit);
		}
		string templatePath = Path.Combine(WorkDirDefaults.ResultBaseDir, "backup", "dlc.rpf");
		string text = ((await _adminConfig.GetAsync()).R2PublicUrl ?? string.Empty).TrimEnd('/');
		string templateUrl;
		if (string.IsNullOrWhiteSpace(templateUrlFromDb))
		{
			templateUrl = ((!string.IsNullOrEmpty(text)) ? (text + "/gta_versions/1.0.3751.0/guns.rpf") : null);
		}
		else
		{
			templateUrl = templateUrlFromDb;
		}
		if (string.IsNullOrEmpty(templateUrl))
		{
			return Fail(Loc.T("error.cleanDlcTemplateNotConfigured"), emit);
		}
		try
		{
			await EnsureCachedAsync(templateUrl, templatePath, templateSha, templateSize, "downloading_template", 8, 28, Loc.T("misc.cleanPatchday18ngDlcRpf"), emit, ct);
		}
		catch (Exception ex)
		{
			return Fail(Loc.T("error.cleanDlcTemplateDownloadFailed", ("url", templateUrl), ("reason", ex.Message)), emit);
		}
		string packDir = Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "install-" + SanitiseId(gunpackId));
		Directory.CreateDirectory(packDir);
		PurgeStaleInstallDirs(packDir, (await ReadStateAsync()).LayerStackOrLegacy().Layers.Select((LayerRecord l) => InstallDirOf(l.ModId)));
		string miamiRpfPath = Path.Combine(packDir, "miami_weapon.rpf");
		try
		{
			await EnsureCachedAsync(weaponsUrl, miamiRpfPath, weaponsSha256, weaponsSize, "downloading_pack", 28, 60, Loc.T("misc.weaponRpfOfPack", ("pack", displayName)), emit, ct);
		}
		catch (Exception ex2)
		{
			return Fail(Loc.T("error.weaponRpfDownloadFailed", ("reason", ex2.Message)), emit);
		}
		emit("installing", 61, null, Loc.T("installEngine.checkingPackage"));
		InstallRefusal installRefusal = await Task.Run(() => ArchivePreflight.CheckGunpackWeaponRpf(miamiRpfPath), ct);
		if ((object)installRefusal != null)
		{
			SessionLog.Warn("gunpack.install", pack.Id + ": " + installRefusal.LogLine);
			return Fail(installRefusal.Message, emit);
		}
		emit("installing", 62, null, Loc.T("install.preparingDlcContents"));
		InstalledGunpackState oldState = await ReadStateAsync();
		LayerRecord newLayer = new LayerRecord
		{
			ModId = pack.Id,
			Name = displayName,
			InstalledAt = DateTime.UtcNow,
			Extra = new Dictionary<string, string>
			{
				["weaponsUrl"] = weaponsUrl,
				["weaponsSha256"] = weaponsSha256,
				["weaponsSize"] = weaponsSize.ToString(CultureInfo.InvariantCulture),
				["packZipUrl"] = packZipUrl ?? "",
				["packZipSha256"] = packZipSha ?? "",
				["variant"] = variantLabel
			}
		};
		(LayerStack, InstallPlan) tuple4 = await PlanLayersAsync(oldState, newLayer);
		LayerStack nextStack = tuple4.Item1;
		InstallPlan plan = tuple4.Item2;
		bool flag2 = !string.Equals(nextStack.Bottom.ModId, pack.Id, StringComparison.OrdinalIgnoreCase);
		if (flag2)
		{
			flag2 = !(await EnsureLayerWeaponCachedAsync(nextStack.Bottom, emit, ct));
		}
		if (flag2)
		{
			SessionLog.Warn("gunpack.install", $"основа {nextStack.Bottom.ModId}: weapon.rpf нет в кеше - ставлю {pack.Id} заменой, без слоёв");
			nextStack = new LayerStack
			{
				Layers = { newLayer }
			};
			plan = null;
		}
		bool layered = (object)plan != null && plan.Layered && nextStack.Layers.Count > 1;
		SessionLog.Info("gunpack.install", $"{pack.Id}: слоёв {nextStack.Layers.Count} [{string.Join(" < ", nextStack.Layers.Select((LayerRecord l) => $"{l.ModId}:{l.Slots.Count}"))}]" + (((object)plan == null) ? ", замена" : $", заменены [{string.Join(", ", plan.ReplacedWhole)}], под ним [{string.Join(", ", plan.StaysUnder)}]"));
		emit("registering", 70, null, null);
		string targetDlc = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		using InstallTransaction tx = BeginGunpackTransaction(pack.Id, targetDlc);
		await SaveStateAsync(StateFor(nextStack, oldState));
		ISelectedGunsInstaller.EmitProgress emit2 = BandedRebuildEmit(emit, 72, 97);
		InjectResultDto injectResultDto;
		try
		{
			injectResultDto = await _selectedGuns.RebuildAsync(emit2, ct);
		}
		catch (Exception ex3)
		{
			return Fail(Loc.T("error.targetDlcRebuildFailed", ("reason", ex3.Message)) + RollbackNote(tx), emit);
		}
		if (!injectResultDto.Success)
		{
			return Fail((injectResultDto.ErrorMessage ?? Loc.T("error.dlcBuildFailed")) + RollbackNote(tx), emit);
		}
		tx.Commit();
		try
		{
			await _packs.IncrementDownloadsAsync(gunpackId);
		}
		catch (Exception)
		{
		}
		if (layered)
		{
			string item2 = string.Join(", ", plan.StaysUnder.Select((string id) => nextStack.Find(id)?.Name ?? id));
			string text2 = Loc.T("install.gunpackLayered", ("pack", displayName), ("under", item2), ("guns", LayerPlanner.VisibleSlots(nextStack, pack.Id).Count));
			emit("done", 100, null, text2);
			return new InjectResultDto(Success: true, text2, targetDlc);
		}
		emit("done", 100, null, Loc.T("install.gunpackInstalled", ("pack", displayName)));
		return new InjectResultDto(Success: true, Loc.T("install.gunpackInstalledDot", ("pack", displayName)), targetDlc);
	}

	public async Task<bool> UninstallAsync(string gtaPath, EmitProgress emit, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
		{
			emit("error", 0, Loc.T("error.gtaNotFoundShort"), null);
			return false;
		}
		emit("starting", 0, null, null);
		InstalledGunpackState installedGunpackState = await ReadStateAsync();
		if (installedGunpackState.IsAnimated)
		{
			emit("restoring", 5, null, Loc.T("install.animRemoving"));
			var (flag, item) = await RemoveAnimatedOverlayAsync(gtaPath, installedGunpackState, BandedEmit(emit, "restoring", 5, 97), ct);
			if (!flag)
			{
				emit("error", 0, Loc.T("error.animPackRemoveFailed", ("reason", item)), null);
				return false;
			}
			emit("done", 100, null, Loc.T("install.animRemoved"));
			return true;
		}
		string text = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		if (!File.Exists(Path.Combine(WorkDirDefaults.ResultBaseDir, "backup", "dlc.rpf")))
		{
			try
			{
				if (File.Exists(text))
				{
					TargetDlcEditor.DeleteTargetDlc(text);
				}
			}
			catch (Exception ex)
			{
				emit("error", 0, Loc.T("error.targetDlcDeleteFailed", ("reason", ex.Message)), null);
				return false;
			}
			await SaveStateAsync(new InstalledGunpackState());
			emit("done", 100, null, Loc.T("install.targetDlcDeletedNoTemplate"));
			return true;
		}
		emit("restoring", 30, null, Loc.T("install.preparingDlcWithoutGunpack"));
		using InstallTransaction tx = BeginGunpackTransaction("uninstall-all", text);
		await SaveStateAsync(new InstalledGunpackState());
		ISelectedGunsInstaller.EmitProgress emit2 = BandedRebuildEmit(emit, 32, 97);
		InjectResultDto injectResultDto;
		try
		{
			injectResultDto = await _selectedGuns.RebuildAsync(emit2, ct);
		}
		catch (Exception ex2)
		{
			emit("error", 0, Loc.T("error.dlcRebuildFailed", ("reason", ex2.Message)) + RollbackNote(tx), null);
			return false;
		}
		if (!injectResultDto.Success)
		{
			emit("error", 0, (injectResultDto.ErrorMessage ?? Loc.T("error.dlcBuildFailed")) + RollbackNote(tx), null);
			return false;
		}
		tx.Commit();
		emit("done", 100, null, Loc.T("install.gunpackRemovedDlcRebuilt"));
		return true;
	}

	public async Task<bool> UninstallLayerAsync(string packId, string gtaPath, EmitProgress emit, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
		{
			emit("error", 0, Loc.T("error.gtaNotFoundShort"), null);
			return false;
		}
		InstalledGunpackState prev = await ReadStateAsync();
		if (prev.IsAnimated || !prev.HasPack(packId))
		{
			if (string.Equals(prev.ActiveGunpackId, packId, StringComparison.OrdinalIgnoreCase))
			{
				return await UninstallAsync(gtaPath, emit, ct);
			}
			emit("error", 0, Loc.T("error.gunpackLayerNotInstalled"), null);
			return false;
		}
		LayerStack layerStack = prev.LayerStackOrLegacy();
		LayerStack next = LayerPlanner.Remove(layerStack, packId);
		if (next.Layers.Count == 0)
		{
			return await UninstallAsync(gtaPath, emit, ct);
		}
		emit("starting", 0, null, null);
		LayerRecord removed = layerStack.Find(packId);
		List<string> revealedFrom = (from v in LayerPlanner.Revealed(layerStack, packId).Values
			where v != null
			select next.Find(v)?.Name ?? v).Distinct().ToList();
		if (!(await EnsureLayerWeaponCachedAsync(next.Bottom, emit, ct)))
		{
			emit("error", 0, Loc.T("error.gunpackLayerBaseUnavailable", ("pack", next.Bottom.Name ?? next.Bottom.ModId)), null);
			return false;
		}
		emit("restoring", 30, null, Loc.T("install.preparingDlcWithoutGunpack"));
		string targetDlc = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		using InstallTransaction tx = BeginGunpackTransaction("uninstall-" + packId, targetDlc);
		await SaveStateAsync(StateFor(next, prev));
		InjectResultDto injectResultDto;
		try
		{
			injectResultDto = await _selectedGuns.RebuildAsync(BandedRebuildEmit(emit, 32, 97), ct);
		}
		catch (Exception ex)
		{
			emit("error", 0, Loc.T("error.dlcRebuildFailed", ("reason", ex.Message)) + RollbackNote(tx), null);
			return false;
		}
		if (!injectResultDto.Success)
		{
			emit("error", 0, (injectResultDto.ErrorMessage ?? Loc.T("error.dlcBuildFailed")) + RollbackNote(tx), null);
			return false;
		}
		tx.Commit();
		SessionLog.Info("gunpack.uninstall", $"слой {packId} снят, осталось [{string.Join(" < ", next.Layers.Select((LayerRecord l) => l.ModId))}]");
		emit("done", 100, null, Loc.T("install.gunpackLayerRemoved", ("pack", removed?.Name ?? packId), ("under", (revealedFrom.Count > 0) ? string.Join(", ", revealedFrom) : Loc.T("install.gunpackLayerRevealedGame"))));
		return true;
	}

	private InstallTransaction BeginGunpackTransaction(string modId, string targetDlc)
	{
		InstallTransaction installTransaction = InstallTransaction.Begin("gunpack", modId);
		try
		{
			installTransaction.Protect(targetDlc);
			installTransaction.Protect(_stateFilePath);
			installTransaction.Protect(Path.Combine(AdminDir, "selected_guns.json"));
			installTransaction.Protect(Path.Combine(AdminDir, "custom_skins.json"));
			return installTransaction;
		}
		catch
		{
			installTransaction.Dispose();
			throw;
		}
	}

	private static string RollbackNote(InstallTransaction tx)
	{
		return " " + Loc.T(tx.Rollback() ? "installEngine.rolledBack" : "installEngine.rollbackPending");
	}

	private static string InstallDirOf(string packId)
	{
		return Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "install-" + SanitiseId(packId));
	}

	private async Task<List<string>?> TryListGunNamesAsync(string packId)
	{
		try
		{
			return (from g in await _packs.ListGunsAsync(packId)
				select g.WeaponPrefix + g.BaseName into n
				where n.Length > 0
				select n).ToList();
		}
		catch (Exception)
		{
			return null;
		}
	}

	private async Task<(LayerStack Next, InstallPlan? Plan)> PlanLayersAsync(InstalledGunpackState oldState, LayerRecord newLayer)
	{
		LayerStack alone = new LayerStack
		{
			Layers = { newLayer }
		};
		List<string> names = await TryListGunNamesAsync(newLayer.ModId);
		HashSet<string> vanilla = await ReadVanillaSlotsOfAsync(newLayer.ModId);
		if (names != null && names.Count > 0)
		{
			newLayer.Slots = GunpackSlots.Of(names.Where((string n) => !vanilla.Contains(n)));
		}
		if (vanilla.Count > 0 && newLayer.Extra != null)
		{
			newLayer.Extra["vanillaSlots"] = string.Join(",", vanilla.OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase));
		}
		LayerStack stack = (oldState.IsAnimated ? new LayerStack() : oldState.LayerStackOrLegacy());
		bool flag = !string.IsNullOrEmpty(newLayer.Extra?.GetValueOrDefault("packZipUrl")) && !string.IsNullOrEmpty(newLayer.Extra?.GetValueOrDefault("packZipSha256"));
		if (stack.Layers.Count == 0 || newLayer.Slots.Count == 0 || !flag)
		{
			return (Next: alone, Plan: null);
		}
		foreach (LayerRecord layer in stack.Layers.Where((LayerRecord l) => l.Slots.Count == 0))
		{
			List<string> list = await TryListGunNamesAsync(layer.ModId);
			if (list != null && list.Count > 0)
			{
				layer.Slots = GunpackSlots.Of(list);
			}
		}
		InstallPlan installPlan = LayerPlanner.Plan(stack, newLayer.ModId, newLayer.Slots);
		LayerStack layerStack = LayerPlanner.Apply(stack, installPlan, newLayer);
		foreach (string item in (from l in layerStack.Layers.Skip(1)
			where string.IsNullOrEmpty(l.Extra?.GetValueOrDefault("packZipUrl"))
			select l.ModId).ToList())
		{
			layerStack = LayerPlanner.Remove(layerStack, item);
		}
		return (Next: layerStack, Plan: installPlan);
	}

	private static async Task<HashSet<string>> ReadVanillaSlotsOfAsync(string packId)
	{
		HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		JsonElement? jsonElement = await ReadSelectedGunsStateRawAsync();
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				if (!valueOrDefault.TryGetProperty("vanillaSlotsPackId", out var value) || value.ValueKind != JsonValueKind.String || !string.Equals(value.GetString(), packId, StringComparison.OrdinalIgnoreCase))
				{
					return set;
				}
				if (valueOrDefault.TryGetProperty("vanillaSlotInternalNames", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value2.EnumerateArray())
					{
						if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
						{
							set.Add(item.GetString());
						}
					}
				}
				return set;
			}
		}
		return set;
	}

	private static InstalledGunpackState StateFor(LayerStack stack, InstalledGunpackState old)
	{
		LayerRecord bottom = stack.Bottom;
		string text = bottom.Extra?.GetValueOrDefault("weaponsSha256");
		if (string.IsNullOrEmpty(text) && string.Equals(bottom.ModId, old.ActiveGunpackId, StringComparison.OrdinalIgnoreCase))
		{
			text = old.WeaponsRpfSha256;
		}
		return new InstalledGunpackState
		{
			ActiveGunpackId = bottom.ModId,
			ActiveGunpackName = bottom.Name,
			WeaponsRpfSha256 = text,
			InstalledAt = bottom.InstalledAt,
			Layers = stack
		};
	}

	private static async Task<bool> EnsureLayerWeaponCachedAsync(LayerRecord layer, EmitProgress emit, CancellationToken ct)
	{
		string path = Path.Combine(InstallDirOf(layer.ModId), "miami_weapon.rpf");
		string text = layer.Extra?.GetValueOrDefault("weaponsUrl");
		string text2 = layer.Extra?.GetValueOrDefault("weaponsSha256");
		if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(text2))
		{
			return File.Exists(path);
		}
		long.TryParse(layer.Extra?.GetValueOrDefault("weaponsSize"), out var result);
		try
		{
			await EnsureCachedAsync(text, path, text2, result, "downloading_pack", 62, 68, Loc.T("misc.weaponRpfOfPack", ("pack", layer.Name ?? layer.ModId)), emit, ct);
			return File.Exists(path);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public async Task<ReleaseGate> GetReleaseGateAsync(GunpackItem pack)
	{
		DateTime? releaseAt = pack.ReleaseAt;
		if (releaseAt.HasValue)
		{
			DateTime at = releaseAt.GetValueOrDefault();
			DateTime dateTime = await GetServerNowUtcAsync();
			DateTime dateTime2 = ((at.Kind == DateTimeKind.Unspecified) ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : at.ToUniversalTime());
			long num = (long)Math.Ceiling((dateTime2 - dateTime).TotalSeconds);
			return new ReleaseGate(dateTime2, dateTime, Math.Max(0L, num), num > 0);
		}
		return new ReleaseGate(null, DateTime.UtcNow, 0L, Locked: false);
	}

	private async Task<DateTime> GetServerNowUtcAsync()
	{
		try
		{
			string text = (await _supabase.RpcJsonAsync("server_now", new { }))?.GetValue<string>();
			if (!string.IsNullOrWhiteSpace(text) && DateTimeOffset.TryParse(text, null, DateTimeStyles.AssumeUniversal, out var result))
			{
				return result.UtcDateTime;
			}
		}
		catch (Exception)
		{
		}
		return DateTime.UtcNow;
	}

	private static string FormatLeft(long seconds)
	{
		TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Max(0L, seconds));
		if (timeSpan.TotalHours >= 1.0)
		{
			return $"{(int)timeSpan.TotalHours:D2}:{timeSpan.Minutes:D2}:{timeSpan.Seconds:D2}";
		}
		return $"{timeSpan.Minutes:D2}:{timeSpan.Seconds:D2}";
	}

	private static EmitProgress BandedEmit(EmitProgress outer, string phase, int from, int to)
	{
		return (string p, int percent, string? err, string? detail) =>
		{
			if (!string.Equals(p, "error", StringComparison.Ordinal))
			{
				if (string.Equals(p, "done", StringComparison.Ordinal))
				{
					outer(phase, to, null, detail);
				}
				else
				{
					int percent2 = ((percent < 0) ? percent : (from + (int)Math.Round((double)((to - from) * Math.Clamp(percent, 0, 100)) / 100.0)));
					outer(phase, percent2, err, detail);
				}
			}
		};
	}

	private static string AnimInstallDir(string gunpackId)
	{
		return Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "install-" + SanitiseId(gunpackId));
	}

	private async Task<InjectResultDto> InstallAnimatedAsync(GunpackItem pack, string gtaPath, EmitProgress emit, CancellationToken ct)
	{
		string displayName = (string.IsNullOrEmpty(pack.Name) ? pack.Id : pack.Name);
		if (string.IsNullOrWhiteSpace(pack.AnimBundleUrl))
		{
			return Fail(Loc.T("error.animPackNoBundleUrl"), emit);
		}
		if (string.IsNullOrWhiteSpace(pack.AnimBundleSha256))
		{
			return Fail(Loc.T("error.animPackNoBundleSha"), emit);
		}
		string updateRpf = Path.Combine(gtaPath, "update", "update.rpf");
		if (!File.Exists(updateRpf))
		{
			return Fail(Loc.T("error.updateRpfNotFound"), emit);
		}
		InstalledGunpackState installedGunpackState = await ReadStateAsync();
		if (!string.IsNullOrEmpty(installedGunpackState.ActiveGunpackId))
		{
			string prevName = installedGunpackState.ActiveGunpackName ?? installedGunpackState.ActiveGunpackId;
			emit("installing", 2, null, Loc.T("install.animRemovingPrevious", ("pack", prevName)));
			if (installedGunpackState.IsAnimated)
			{
				var (flag, item) = await RemoveAnimatedOverlayAsync(gtaPath, installedGunpackState, BandedEmit(emit, "installing", 2, 12), ct);
				if (!flag)
				{
					return Fail(Loc.T("error.animPackPreviousRemoveFailed", ("pack", prevName), ("reason", item)), emit);
				}
			}
			else
			{
				string lastErr = string.Empty;
				EmitProgress inner = BandedEmit(emit, "installing", 2, 12);
				EmitProgress emit2 = (string p, int pct, string? e, string? d) =>
				{
					if (p == "error")
					{
						lastErr = e ?? string.Empty;
					}
					inner(p, pct, e, d);
				};
				if (!(await UninstallAsync(gtaPath, emit2, ct)))
				{
					return Fail(Loc.T("error.animPackPreviousRemoveFailed", ("pack", prevName), ("reason", lastErr)), emit);
				}
			}
		}
		string packDir = AnimInstallDir(pack.Id);
		Directory.CreateDirectory(packDir);
		PurgeStaleInstallDirs(packDir);
		string bundlePath = Path.Combine(packDir, "anim_bundle.zip");
		try
		{
			await EnsureCachedAsync(pack.AnimBundleUrl, bundlePath, pack.AnimBundleSha256, pack.AnimBundleSize.GetValueOrDefault(), "downloading_pack", 14, 50, Loc.T("misc.animBundleOfPack", ("pack", displayName)), emit, ct);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			return Fail(Loc.T("error.animPackBundleDownloadFailed", ("reason", ex2.Message)), emit);
		}
		emit("installing", 52, null, Loc.T("install.preparingDlcContents"));
		var (flag2, message, animSnapshotDir) = await ApplyAnimatedBundleAsync(pack.Id, gtaPath, packDir, bundlePath, emit, 52, 96, ct);
		if (!flag2)
		{
			return Fail(message, emit);
		}
		emit("registering", 97, null, null);
		await SaveStateAsync(new InstalledGunpackState
		{
			ActiveGunpackId = pack.Id,
			ActiveGunpackName = pack.Name,
			WeaponsRpfSha256 = pack.AnimBundleSha256,
			InstalledAt = DateTime.UtcNow,
			Kind = "animated",
			AnimSnapshotDir = animSnapshotDir
		});
		try
		{
			await _packs.IncrementDownloadsAsync(pack.Id);
		}
		catch (Exception)
		{
		}
		emit("done", 100, null, Loc.T("install.gunpackInstalled", ("pack", displayName)));
		return new InjectResultDto(Success: true, Loc.T("install.gunpackInstalledDot", ("pack", displayName)), updateRpf);
	}

	private async Task<(bool Ok, string Error, string SnapshotDir)> ApplyAnimatedBundleAsync(string gunpackId, string gtaPath, string packDir, string bundlePath, EmitProgress emit, int from, int to, CancellationToken ct, string? snapshotDirOverride = null)
	{
		string updateRpf = Path.Combine(gtaPath, "update", "update.rpf");
		string workDir = Path.Combine(packDir, "anim");
		string patchFiles = Path.Combine(workDir, "patch_files");
		string snapshotDir = snapshotDirOverride ?? Path.Combine(packDir, "anim_snapshot");
		int span = Math.Max(1, to - from);
		try
		{
			emit("installing", from, null, Loc.T("install.animExtracting"));
			DeleteDirQuiet(workDir);
			Directory.CreateDirectory(patchFiles);
			await Task.Run(() =>
			{
				ZipFile.ExtractToDirectory(bundlePath, patchFiles, overwriteFiles: true);
			}, ct);
			string root = AnimatedGunpackService.FindBundleRoot(patchFiles);
			if (root == null)
			{
				return (Ok: false, Error: Loc.T("error.animPackBadLayout", ("reason", Loc.T("error.animPackRootMissing", ("file", "gunpack.rpf")))), SnapshotDir: snapshotDir);
			}
			if (!string.Equals(Path.GetFullPath(root), Path.GetFullPath(patchFiles), StringComparison.OrdinalIgnoreCase))
			{
				await Task.Run(() =>
				{
					HoistDirectory(root, patchFiles);
				}, ct);
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			return (Ok: false, Error: Loc.T("error.animPackExtractFailed", ("reason", ex2.Message)), SnapshotDir: snapshotDir);
		}
		DeleteDirQuiet(snapshotDir);
		Directory.CreateDirectory(snapshotDir);
		string rollback = updateRpf + ".preinstall";
		bool haveRollback = false;
		try
		{
			emit("installing", from + span * 4 / 100, null, Loc.T("install.animRestorePoint"));
			await RollbackPoint.CreateAsync(updateRpf, rollback, (int pct) =>
			{
				emit("installing", from + span * (4 + pct * 16 / 100) / 100, null, Loc.T("install.animRestorePoint"));
			}, ct);
			haveRollback = true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception)
		{
		}
		try
		{
			AnimatedGunpackService.Result result = await Task.Run(() => AnimatedGunpackService.Apply(gtaPath, workDir, snapshotDir, gunpackId, (string phase, int pct) =>
			{
				string detailMessage = phase switch
				{
					"snapshot" => Loc.T("install.animSnapshot"), 
					"injecting" => Loc.T("install.animInjecting"), 
					"verifying" => Loc.T("install.animVerifying"), 
					_ => null, 
				};
				emit("installing", from + span * (20 + pct * 78 / 100) / 100, null, detailMessage);
			}), ct);
			foreach (string warning in result.Warnings)
			{
				_ = warning;
			}
			if (result.Success)
			{
				try
				{
					if (File.Exists(rollback))
					{
						File.Delete(rollback);
					}
				}
				catch
				{
				}
				DeleteDirQuiet(workDir);
				return (Ok: true, Error: string.Empty, SnapshotDir: snapshotDir);
			}
			bool restored = TryRestoreRollback(updateRpf, rollback, haveRollback);
			DeleteDirQuiet(snapshotDir);
			return (Ok: false, Error: Loc.T("error.animPackApplyFailed", ("reason", result.Error)) + " " + RollbackNote(restored), SnapshotDir: snapshotDir);
		}
		catch (Exception ex5)
		{
			bool restored2 = TryRestoreRollback(updateRpf, rollback, haveRollback);
			DeleteDirQuiet(snapshotDir);
			if (ex5 is OperationCanceledException)
			{
				throw;
			}
			return (Ok: false, Error: Loc.T("error.animPackApplyFailed", ("reason", ex5.Message)) + " " + RollbackNote(restored2), SnapshotDir: snapshotDir);
		}
	}

	private async Task<(bool Ok, string Error)> RemoveAnimatedOverlayAsync(string gtaPath, InstalledGunpackState state, EmitProgress emit, CancellationToken ct)
	{
		string updateRpf = Path.Combine(gtaPath, "update", "update.rpf");
		if (!File.Exists(updateRpf))
		{
			await SaveStateAsync(new InstalledGunpackState());
			DeleteDirQuiet(state.AnimSnapshotDir);
			return (Ok: true, Error: string.Empty);
		}
		string workDir = Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "anim_remove");
		string rollback = updateRpf + ".preinstall";
		bool haveRollback = false;
		try
		{
			emit("restoring", 2, null, Loc.T("install.animRestorePoint"));
			await RollbackPoint.CreateAsync(updateRpf, rollback, (int pct) =>
			{
				emit("restoring", 2 + pct * 18 / 100, null, Loc.T("install.animRestorePoint"));
			}, ct);
			haveRollback = true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception)
		{
		}
		try
		{
			AnimatedGunpackService.Result result = await Task.Run(() => AnimatedGunpackService.Remove(gtaPath, state.AnimSnapshotDir, workDir, (string phase, int pct) =>
			{
				emit("restoring", 20 + pct * 78 / 100, null, (phase == "injecting") ? Loc.T("install.animRemoving") : null);
			}), ct);
			foreach (string warning in result.Warnings)
			{
				_ = warning;
			}
			if (!result.Success)
			{
				bool restored = TryRestoreRollback(updateRpf, rollback, haveRollback);
				return (Ok: false, Error: result.Error + " " + RollbackNote(restored));
			}
			try
			{
				if (File.Exists(rollback))
				{
					File.Delete(rollback);
				}
			}
			catch
			{
			}
			await SaveStateAsync(new InstalledGunpackState());
			DeleteDirQuiet(state.AnimSnapshotDir);
			DeleteDirQuiet(workDir);
			emit("restoring", 100, null, null);
			return (Ok: true, Error: string.Empty);
		}
		catch (Exception ex3)
		{
			bool restored2 = TryRestoreRollback(updateRpf, rollback, haveRollback);
			if (ex3 is OperationCanceledException)
			{
				throw;
			}
			return (Ok: false, Error: ex3.Message + " " + RollbackNote(restored2));
		}
	}

	public async Task ReapplyAnimatedIfInstalledAsync(string gtaPath)
	{
		await ReapplyAnimatedAsync(gtaPath, null);
	}

	public async Task<bool?> ReapplyAnimatedAsync(string gtaPath, AnimLayerCommit? deferred)
	{
		InstalledGunpackState state = await GetInstalledStateAsync();
		if (!state.IsAnimated || string.IsNullOrEmpty(state.ActiveGunpackId))
		{
			return null;
		}
		try
		{
			string packDir = AnimInstallDir(state.ActiveGunpackId);
			string bundlePath = Path.Combine(packDir, "anim_bundle.zip");
			GunpackItem pack = null;
			try
			{
				pack = await _packs.GetByIdAsync(state.ActiveGunpackId);
			}
			catch (Exception)
			{
			}
			EmitProgress silent = (string _, int _, string? _, string? _) =>
			{
			};
			if (pack != null && !string.IsNullOrWhiteSpace(pack.AnimBundleUrl) && !string.IsNullOrWhiteSpace(pack.AnimBundleSha256))
			{
				Directory.CreateDirectory(packDir);
				await EnsureCachedAsync(pack.AnimBundleUrl, bundlePath, pack.AnimBundleSha256, pack.AnimBundleSize.GetValueOrDefault(), "downloading_pack", 0, 100, Loc.T("misc.animBundleOfPack", ("pack", pack.Name)), silent, CancellationToken.None);
			}
			else if (!File.Exists(bundlePath))
			{
				return false;
			}
			string finalSnapshot = Path.Combine(packDir, "anim_snapshot");
			var (flag, _, snapshotDir) = await ApplyAnimatedBundleAsync(state.ActiveGunpackId, gtaPath, packDir, bundlePath, silent, 0, 100, CancellationToken.None, (deferred == null) ? null : (finalSnapshot + ".layer"));
			if (!flag)
			{
				return false;
			}
			if (deferred != null)
			{
				deferred.Commit = async () =>
				{
					DeleteDirQuiet(finalSnapshot);
					Directory.Move(snapshotDir, finalSnapshot);
					state.AnimSnapshotDir = finalSnapshot;
					state.InstalledAt = DateTime.UtcNow;
					await SaveStateAsync(state);
				};
				deferred.Drop = () =>
				{
					DeleteDirQuiet(snapshotDir);
				};
				return true;
			}
			state.AnimSnapshotDir = snapshotDir;
			state.InstalledAt = DateTime.UtcNow;
			await SaveStateAsync(state);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static bool TryRestoreRollback(string updateRpf, string rollback, bool haveRollback)
	{
		bool result = false;
		try
		{
			if (haveRollback && File.Exists(rollback) && File.Exists(updateRpf) && RollbackPoint.SameFile(updateRpf, rollback))
			{
				result = true;
			}
			else if (haveRollback && File.Exists(rollback))
			{
				File.Copy(rollback, updateRpf, overwrite: true);
				result = true;
			}
		}
		catch (Exception)
		{
		}
		try
		{
			if (File.Exists(rollback))
			{
				File.Delete(rollback);
			}
		}
		catch
		{
		}
		return result;
	}

	private static string RollbackNote(bool restored)
	{
		if (!restored)
		{
			return Loc.T("error.animPackRollbackFailed");
		}
		return Loc.T("error.animPackRolledBack");
	}

	private static void HoistDirectory(string inner, string outer)
	{
		foreach (string item in Directory.EnumerateFiles(inner).ToList())
		{
			string text = Path.Combine(outer, Path.GetFileName(item));
			if (File.Exists(text))
			{
				File.Delete(text);
			}
			File.Move(item, text);
		}
		foreach (string item2 in Directory.EnumerateDirectories(inner).ToList())
		{
			string text2 = Path.Combine(outer, Path.GetFileName(item2));
			if (Directory.Exists(text2))
			{
				Directory.Delete(text2, recursive: true);
			}
			Directory.Move(item2, text2);
		}
		string text3 = inner;
		while (!string.IsNullOrEmpty(text3) && !string.Equals(Path.GetFullPath(text3), Path.GetFullPath(outer), StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				Directory.Delete(text3, recursive: false);
			}
			catch
			{
				break;
			}
			text3 = Path.GetDirectoryName(text3) ?? string.Empty;
		}
	}

	private static void DeleteDirQuiet(string? dir)
	{
		if (string.IsNullOrWhiteSpace(dir))
		{
			return;
		}
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch (Exception)
		{
		}
	}

	private async Task SaveStateAsync(InstalledGunpackState state)
	{
		await _stateLock.WaitAsync();
		try
		{
			await Task.Run(() =>
			{
				AtomicFile.WriteJson(_stateFilePath, state, Json);
			});
		}
		finally
		{
			_stateLock.Release();
		}
	}

	private async Task TryRestoreStateAsync(InstalledGunpackState old, string reason)
	{
		try
		{
			await SaveStateAsync(old);
		}
		catch (Exception)
		{
		}
	}

	private async Task<InstalledGunpackState> ReadStateAsync()
	{
		if (!File.Exists(_stateFilePath))
		{
			return new InstalledGunpackState();
		}
		try
		{
			return (await Task.Run(() => AtomicFile.ReadJson<InstalledGunpackState>(_stateFilePath, Json))) ?? new InstalledGunpackState();
		}
		catch (Exception)
		{
			return new InstalledGunpackState();
		}
	}

	private static void PurgeStaleInstallDirs(string keepDir, IEnumerable<string>? alsoKeep = null)
	{
		HashSet<string> hashSet = new HashSet<string>((alsoKeep ?? Array.Empty<string>()).Append(keepDir).Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
		try
		{
			string directoryName = Path.GetDirectoryName(keepDir);
			if (string.IsNullOrEmpty(directoryName) || !Directory.Exists(directoryName))
			{
				return;
			}
			foreach (string item in Directory.EnumerateDirectories(directoryName, "install-*"))
			{
				if (!hashSet.Contains(Path.GetFullPath(item)))
				{
					try
					{
						Directory.Delete(item, recursive: true);
					}
					catch (Exception)
					{
					}
				}
			}
		}
		catch (Exception)
		{
		}
	}

	private static void EmitMirrorSwitch(EmitProgress emit, string phase, int phasePctStart, string fileLabel, string candidate, int index, int count)
	{
		string item = (Uri.TryCreate(candidate, UriKind.Absolute, out Uri result) ? result.Host : candidate);
		emit(phase, phasePctStart, null, Loc.T("install.fileMirrorSwitch", ("file", fileLabel), ("host", item), ("next", Math.Min(index + 2, count)), ("total", count)));
	}

	private static async Task EnsureCachedAsync(string url, string destPath, string expectedSha, long expectedSize, string phase, int phasePctStart, int phasePctEnd, string fileLabel, EmitProgress emit, CancellationToken ct)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(destPath));
		VerifiedDownload.RequireReference(expectedSha, fileLabel);
		if (File.Exists(destPath))
		{
			try
			{
				if ((expectedSize <= 0 || new FileInfo(destPath).Length == expectedSize) && VerifiedDownload.Matches(expectedSha, await Task.Run(() => VerifiedDownload.ComputeSha256(destPath), ct)))
				{
					emit(phase, phasePctEnd, null, Loc.T("install.fileCacheOk", ("file", fileLabel)));
					return;
				}
			}
			catch (Exception)
			{
			}
		}
		emit(phase, phasePctStart, null, Loc.T("install.fileDownloading", ("file", fileLabel)));
		string partPath = destPath + ".part";
		if (File.Exists(partPath))
		{
			try
			{
				File.Delete(partPath);
			}
			catch
			{
			}
		}
		List<string> candidates = AppBridge.BuildDownloadCandidates(url);
		try
		{
			string text = await MirrorSelector.RewriteUrlAsync(url, ct);
			if (!string.IsNullOrWhiteSpace(text))
			{
				candidates.Remove(text);
				candidates.Insert(0, text);
			}
		}
		catch (Exception)
		{
		}
		using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromMinutes(20.0));
		Exception ex3 = null;
		double hardCapMinutes = ((expectedSize > 0) ? Math.Clamp((double)expectedSize / 1843200.0, 25.0, 120.0) : 25.0);
		for (int pass = 0; pass < 2; pass++)
		{
			if (pass == 1)
			{
				emit(phase, phasePctStart, null, Loc.T("install.fileAllMirrorsSlow", ("file", fileLabel)));
			}
			for (int ci = 0; ci < candidates.Count; ci++)
			{
				string candidate = candidates[ci];
				CancellationTokenSource bodyCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				try
				{
					bodyCts.CancelAfter(TimeSpan.FromMinutes(hardCapMinutes));
					long receivedSoFar = 0L;
					bool slowStartTripped = false;
					if (pass == 1 && ci < candidates.Count - 1)
					{
						CancellationToken wd = bodyCts.Token;
						Task.Run(async () =>
						{
							try
							{
								await Task.Delay(TimeSpan.FromMinutes(2.0), wd);
							}
							catch
							{
								return;
							}
							if (Volatile.Read(in receivedSoFar) >= 1048576)
							{
								return;
							}
							Volatile.Write(ref slowStartTripped, value: true);
							try
							{
								bodyCts.Cancel();
							}
							catch
							{
							}
						});
					}
					try
					{
						if (File.Exists(partPath))
						{
							try
							{
								File.Delete(partPath);
							}
							catch
							{
							}
						}
						using CancellationTokenSource headerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
						headerCts.CancelAfter(TimeSpan.FromSeconds(90.0));
						using HttpResponseMessage resp = await http.GetAsync(candidate, HttpCompletionOption.ResponseHeadersRead, headerCts.Token);
						resp.EnsureSuccessStatusCode();
						long total = resp.Content.Headers.ContentLength ?? expectedSize;
						await using (Stream src = await resp.Content.ReadAsStreamAsync(ct))
						{
							await using FileStream dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true);
							long lastEmit = 0L;
							await GuardedDownload.CopyAsync(src, dst, (long received) =>
							{
								Volatile.Write(ref receivedSoFar, received);
								if (received - lastEmit >= 524288 && total > 0)
								{
									lastEmit = received;
									int num = phasePctEnd - phasePctStart;
									int num2 = phasePctStart + (int)(received * num / Math.Max(1L, total));
									if (num2 >= phasePctEnd)
									{
										num2 = phasePctEnd - 1;
									}
									emit(phase, num2, null, Loc.T("install.fileDownloadMb", ("file", fileLabel), ("done", received / 1048576), ("total", ((total > 0) ? total : received) / 1048576)));
								}
							}, bodyCts.Token, pass == 0, total);
						}
						if (expectedSize > 0 && new FileInfo(partPath).Length != expectedSize)
						{
							throw new IOException($"size {new FileInfo(partPath).Length} != expected {expectedSize}");
						}
						string text2 = await Task.Run(() => VerifiedDownload.ComputeSha256(partPath), ct);
						if (!VerifiedDownload.Matches(expectedSha, text2))
						{
							throw new InvalidOperationException(Loc.T("error.sha256Mismatch", ("got", text2.Substring(0, 16))));
						}
						if (File.Exists(destPath))
						{
							try
							{
								File.Delete(destPath);
							}
							catch
							{
							}
						}
						File.Move(partPath, destPath);
						emit(phase, phasePctEnd, null, Loc.T("install.fileDone", ("file", fileLabel)));
						return;
					}
					catch (OperationCanceledException) when (ct.IsCancellationRequested)
					{
						throw;
					}
					catch (OperationCanceledException) when (bodyCts.IsCancellationRequested)
					{
						ex3 = (Volatile.Read(in slowStartTripped) ? new IOException(Loc.T("error.mirrorNoProgress2Min")) : new IOException(Loc.T("error.downloadExceededMinutes", ("minutes", hardCapMinutes.ToString("F0")))));
						try
						{
							if (File.Exists(partPath))
							{
								File.Delete(partPath);
							}
						}
						catch
						{
						}
						EmitMirrorSwitch(emit, phase, phasePctStart, fileLabel, candidate, ci, candidates.Count);
					}
					catch (OperationCanceledException)
					{
						ex3 = new IOException(Loc.T("error.mirrorNoResponse90Sec"));
						try
						{
							if (File.Exists(partPath))
							{
								File.Delete(partPath);
							}
						}
						catch
						{
						}
						EmitMirrorSwitch(emit, phase, phasePctStart, fileLabel, candidate, ci, candidates.Count);
					}
					catch (Exception ex7)
					{
						ex3 = ex7;
						try
						{
							if (File.Exists(partPath))
							{
								File.Delete(partPath);
							}
						}
						catch
						{
						}
						EmitMirrorSwitch(emit, phase, phasePctStart, fileLabel, candidate, ci, candidates.Count);
					}
				}
				finally
				{
					if (bodyCts != null)
					{
						((IDisposable)bodyCts).Dispose();
					}
				}
			}
		}
		throw new InvalidOperationException(Loc.T("error.fileDownloadAllMirrorsFailed", ("file", fileLabel), ("reason", ex3?.Message)));
	}

	private async Task<(string? url, string sha, long size, bool lookupOk)> TryGetTemplateMetaAsync()
	{
		try
		{
			TemplateRow templateRow = (await _supabase.SelectAsync<TemplateRow>("gta_versions", "select=guns_rpf_url,guns_rpf_sha256,guns_rpf_size&guns_rpf_url=not.is.null&limit=1")).FirstOrDefault();
			if (templateRow == null)
			{
				return (url: null, sha: string.Empty, size: 0L, lookupOk: true);
			}
			return (url: string.IsNullOrWhiteSpace(templateRow.GunsRpfUrl) ? null : templateRow.GunsRpfUrl, sha: templateRow.GunsRpfSha256 ?? string.Empty, size: templateRow.GunsRpfSize.GetValueOrDefault(), lookupOk: true);
		}
		catch (Exception)
		{
			return (url: null, sha: string.Empty, size: 0L, lookupOk: false);
		}
	}

	private static string SanitiseId(string id)
	{
		StringBuilder stringBuilder = new StringBuilder(id.Length);
		foreach (char c in id)
		{
			stringBuilder.Append(Enumerable.Contains(Path.GetInvalidFileNameChars(), c) ? '_' : c);
		}
		string text = stringBuilder.ToString().TrimEnd('.', ' ');
		if (text.Length != 0)
		{
			return text;
		}
		return "_";
	}

	private static InjectResultDto Fail(string message, EmitProgress emit)
	{
		emit("error", 0, message, null);
		return new InjectResultDto(Success: false, message, null);
	}
}
