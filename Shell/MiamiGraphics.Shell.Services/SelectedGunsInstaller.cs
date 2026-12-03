using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.InstallEngine;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Admin;

namespace MiamiGraphics.Shell.Services;

public sealed class SelectedGunsInstaller : ISelectedGunsInstaller
{
	private sealed record DroppedCustom(Func<Task> RestoreAsync);

	private sealed class TemplateRow
	{
		public string? GunsRpfUrl { get; set; }

		public string? GunsRpfSha256 { get; set; }

		public long? GunsRpfSize { get; set; }
	}

	public const string PROGRESS_EVENT = "selectedguns:installProgress";

	private const string TARGET_DLC_REL_PATH = "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf";

	private const string SELECTED_RPF_NAME = "miami_guns_selected.rpf";

	private const string CACHE_WEAPON_RPF_NAME = "miami_weapon.rpf";

	private readonly IGunpackRepository _packs;

	private readonly IGunpackWhitelistRepository _whitelist;

	private readonly IAdminConfigService _adminConfig;

	private readonly PackZipCache _packZipCache;

	private readonly GunAttachmentCache _attachCache = new GunAttachmentCache();

	private readonly Func<Task<string>> _resolveGtaPath;

	private readonly SupabaseClient? _supabase;

	private readonly string _stateFilePath;

	private readonly SemaphoreSlim _stateLock = new SemaphoreSlim(1, 1);

	private readonly SemaphoreSlim _customsLock = new SemaphoreSlim(1, 1);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	private const uint RPF7_MAGIC = 1380992567u;

	private const long MIN_EMPTY_TEMPLATE_BYTES = 2048L;

	private string CustomSkinsFilePath => Path.Combine(Path.GetDirectoryName(_stateFilePath), "custom_skins.json");

	private string LegacyCustomSkinFilePath => Path.Combine(Path.GetDirectoryName(_stateFilePath), "custom_skin.json");

	private static string CustomsCacheRoot => AppDataRoot.Dir("gunsmith", "customs");

	public SelectedGunsInstaller(IGunpackRepository packs, IGunpackWhitelistRepository whitelist, IAdminConfigService adminConfig, PackZipCache packZipCache, Func<Task<string>> resolveGtaPath, SupabaseClient? supabase = null)
	{
		_packs = packs;
		_whitelist = whitelist;
		_adminConfig = adminConfig;
		_packZipCache = packZipCache;
		_resolveGtaPath = resolveGtaPath;
		_supabase = supabase;
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "admin");
		Directory.CreateDirectory(text);
		_stateFilePath = Path.Combine(text, "selected_guns.json");
	}

	public async Task<List<SelectedGun>> ListInstalledAsync()
	{
		return new List<SelectedGun>((await LoadStateAsync()).Guns);
	}

	public async Task<bool> ReconcileStateAsync()
	{
		SelectedGunsState state = await LoadStateAsync();
		if (state.Guns.Count == 0)
		{
			return false;
		}
		if (!string.IsNullOrWhiteSpace((await ReadInstalledGunpackStateAsync())?.ActiveGunpackId))
		{
			return false;
		}
		string text = await _resolveGtaPath();
		if (string.IsNullOrWhiteSpace(text) || !Directory.Exists(text))
		{
			return false;
		}
		string text2 = Path.Combine(text, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		bool flag = File.Exists(text2);
		bool? flag2 = (flag ? TargetDlcEditor.TryRpfExistsInsideTarget(text2, "miami_weapon.rpf") : new bool?(false));
		bool? flag3 = (flag ? TargetDlcEditor.TryRpfExistsInsideTarget(text2, "miami_guns_selected.rpf") : new bool?(false));
		if (flag && (!flag2.HasValue || !flag3.HasValue))
		{
			return false;
		}
		bool flag4 = flag2 == true || flag3 == true;
		bool flag5 = false;
		_ = string.Empty;
		if (!flag)
		{
			flag5 = true;
		}
		else if (!flag4)
		{
			flag5 = true;
		}
		else if (!string.IsNullOrEmpty(state.LastInjectedSha256))
		{
			string.Equals(TargetDlcEditor.ComputeEmbeddedRpfSha256(text2, "miami_weapon.rpf") ?? TargetDlcEditor.ComputeEmbeddedRpfSha256(text2, "miami_guns_selected.rpf"), state.LastInjectedSha256, StringComparison.OrdinalIgnoreCase);
		}
		if (!flag5)
		{
			return false;
		}
		await MutateStateAsync((SelectedGunsState s) =>
		{
			s.Guns.Clear();
			s.LastBuiltAt = DateTime.UtcNow;
			s.LastBuiltSize = 0L;
			s.LastBuiltSha256 = null;
			s.LastInjectedSha256 = null;
		});
		return true;
	}

	public async Task<bool> IsInstalledAsync(string internalName)
	{
		if (string.IsNullOrWhiteSpace(internalName))
		{
			return false;
		}
		return (await LoadStateAsync()).Guns.Any((SelectedGun g) => string.Equals(g.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
	}

	public async Task<bool> HasAnySelectedAsync()
	{
		return (await LoadStateAsync()).Guns.Count > 0;
	}

	public async Task<bool> HasStandaloneGunFilesAsync()
	{
		if ((await LoadStateAsync()).Guns.Count > 0)
		{
			return true;
		}
		foreach (CustomSkinEntry custom in (await LoadCustomsAsync()).Customs)
		{
			try
			{
				string path = CustomCacheDir(custom.InternalName);
				if (Directory.Exists(path) && Directory.EnumerateFiles(path).Any())
				{
					return true;
				}
			}
			catch (Exception)
			{
			}
		}
		return false;
	}

	public async Task<InjectResultDto> InstallGunAsync(string gunpackId, string internalName, ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(gunpackId) || string.IsNullOrWhiteSpace(internalName))
		{
			return Fail("gunpackId / internalName required", emit);
		}
		emit("starting", 0, null, null);
		GunpackItem pack = await _packs.GetByIdAsync(gunpackId);
		if (pack == null)
		{
			return Fail(Loc.T("error.packNotFound"), emit);
		}
		List<GunpackGun> source = await _packs.ListGunsAsync(gunpackId);
		GunpackGun gun = source.FirstOrDefault((GunpackGun g) => string.Equals(g.WeaponPrefix + g.BaseName, internalName, StringComparison.OrdinalIgnoreCase));
		if (gun == null)
		{
			string.Join(", ", source.Select((GunpackGun g) => "'" + g.WeaponPrefix + g.BaseName + "'").Take(20));
			return Fail(Loc.T("error.gunNotInPack", ("pack", pack.Name), ("gun", internalName)), emit);
		}
		if (string.IsNullOrWhiteSpace(pack.PackZipUrl))
		{
			return Fail(Loc.T("error.packNoPackZip"), emit);
		}
		if (string.IsNullOrWhiteSpace(pack.PackZipSha256))
		{
			return Fail(Loc.T("error.packNoPackZipSha"), emit);
		}
		InstalledGunpackState installedGunpackState = await ReadInstalledGunpackStateAsync();
		string extractedFrom = null;
		if (!string.IsNullOrWhiteSpace(installedGunpackState?.ActiveGunpackId))
		{
			string activeId = installedGunpackState.ActiveGunpackId;
			try
			{
				if ((await _packs.ListGunsAsync(activeId)).Any((GunpackGun g) => string.Equals(g.WeaponPrefix + g.BaseName, internalName, StringComparison.OrdinalIgnoreCase)))
				{
					extractedFrom = activeId;
				}
			}
			catch (Exception)
			{
			}
		}
		SelectedGun selectedGun = new SelectedGun
		{
			GunpackId = pack.Id,
			GunpackName = pack.Name,
			GunId = gun.Id.ToString(),
			InternalName = internalName,
			DisplayName = (gun.DisplayName ?? gun.BaseName),
			BaseName = gun.BaseName,
			WeaponPrefix = gun.WeaponPrefix
		};
		IEnumerable<string> files = gun.Files;
		selectedGun.Files = new List<string>(files ?? Enumerable.Empty<string>());
		selectedGun.PackZipUrl = pack.PackZipUrl ?? string.Empty;
		selectedGun.PackZipSha256 = pack.PackZipSha256 ?? string.Empty;
		selectedGun.SelectedAt = DateTime.UtcNow;
		selectedGun.ExtractedFromActivePackId = extractedFrom;
		SelectedGun record = selectedGun;
		emit("updating_state", 1, null, Loc.T("install.addingGunToSelection", ("gun", record.DisplayName)));
		await MutateStateAsync((SelectedGunsState state) =>
		{
			state.Guns.RemoveAll((SelectedGun g) => string.Equals(g.InternalName, record.InternalName, StringComparison.OrdinalIgnoreCase));
			state.Guns.Add(record);
		});
		DroppedCustom customs = await DropCustomWithSnapshotAsync(internalName);
		InjectResultDto result = await RebuildAsync(emit, ct);
		if (!result.Success && (object)customs != null)
		{
			await customs.RestoreAsync();
		}
		return result;
	}

	public async Task<InjectResultDto> RemoveGunAsync(string internalName, ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(internalName))
		{
			return Fail("internalName required", emit);
		}
		emit("starting", 0, null, null);
		bool removed = false;
		await MutateStateAsync((SelectedGunsState state) =>
		{
			int count = state.Guns.Count;
			state.Guns.RemoveAll((SelectedGun g) => string.Equals(g.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			removed = state.Guns.Count != count;
		});
		DroppedCustom customs = await DropCustomWithSnapshotAsync(internalName);
		if (!removed && (object)customs == null)
		{
			emit("done", 100, null, Loc.T("install.gunWasNotInstalledSkip"));
			return new InjectResultDto(Success: true, Loc.T("install.wasNotInSelection"), null);
		}
		InjectResultDto result = await RebuildAsync(emit, ct);
		if (!result.Success && (object)customs != null)
		{
			await customs.RestoreAsync();
		}
		return result;
	}

	public async Task SetVanillaSlotsAsync(string? packId, IReadOnlyCollection<string>? internalNames)
	{
		List<string> list = internalNames?.Where((string n) => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
		await MutateStateAsync((SelectedGunsState s) =>
		{
			s.VanillaSlotsPackId = ((list.Count > 0) ? packId : null);
			s.VanillaSlotInternalNames = list;
		});
	}

	public async Task<InjectResultDto> RebuildAsync(ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		SelectedGunsState state = await LoadStateAsync();
		SessionLog.Info("selguns.rebuild", $"START: {state.Guns.Count} guns [{string.Join(", ", state.Guns.Select((SelectedGun g) => g.InternalName))}]");
		string text = await _resolveGtaPath();
		if (string.IsNullOrWhiteSpace(text) || !Directory.Exists(text))
		{
			return Fail(Loc.T("error.gtaNotFoundAdminSettings"), emit);
		}
		string targetDlc = Path.Combine(text, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		string dlcTemplate = Path.Combine(WorkDirDefaults.ResultBaseDir, "backup", "dlc.rpf");
		InstalledGunpackState gunpackState = await ReadInstalledGunpackStateAsync();
		bool hasActiveGunpack = !string.IsNullOrWhiteSpace(gunpackState?.ActiveGunpackId);
		List<CustomSkinEntry> customs = (await LoadCustomsAsync()).Customs;
		Dictionary<string, byte[]> customFiles = LoadCustomFilesFromCache(customs);
		if (customFiles.Count > 0)
		{
			IEnumerable<(string InternalName, string PackId)> guns = customs.Select((CustomSkinEntry c) => (InternalName: c.InternalName, PackId: c.PackId));
			await AddOwnAttachmentsAsync(guns, (await ReadInstalledGunpackStateAsync())?.ActiveGunpackId, customFiles, ct);
		}
		bool hasCustoms = customFiles.Count > 0;
		if (hasActiveGunpack)
		{
			try
			{
				HashSet<string> activeNames = new HashSet<string>((await _packs.ListGunsAsync(gunpackState.ActiveGunpackId)).Select((GunpackGun g) => g.WeaponPrefix + g.BaseName), StringComparer.OrdinalIgnoreCase);
				await MutateStateAsync((SelectedGunsState s) =>
				{
					foreach (SelectedGun gun in s.Guns)
					{
						gun.ExtractedFromActivePackId = (activeNames.Contains(gun.InternalName) ? gunpackState.ActiveGunpackId : null);
					}
				});
				state = await LoadStateAsync();
			}
			catch (Exception)
			{
			}
		}
		else
		{
			await MutateStateAsync((SelectedGunsState s) =>
			{
				foreach (SelectedGun gun2 in s.Guns)
				{
					gun2.ExtractedFromActivePackId = null;
				}
			});
			state = await LoadStateAsync();
		}
		if (hasActiveGunpack)
		{
			List<SelectedGun> list;
			try
			{
				list = await LayerGunsAsync(gunpackState, state);
			}
			catch (Exception ex2)
			{
				SessionLog.Error("selguns.rebuild", "стволы слоёв ганпаков не получены", ex2);
				return Fail(Loc.T("error.gunpackLayersUnavailable", ("reason", ex2.Message)), emit);
			}
			LayerRecord layerRecord = gunpackState.Layers?.Bottom;
			string text2 = layerRecord?.Extra?.GetValueOrDefault("vanillaSlots");
			if (!string.IsNullOrEmpty(text2) && string.Equals(layerRecord.ModId, gunpackState.ActiveGunpackId, StringComparison.OrdinalIgnoreCase) && !string.Equals(state.VanillaSlotsPackId, layerRecord.ModId, StringComparison.OrdinalIgnoreCase))
			{
				state = WithExtraGuns(state, Array.Empty<SelectedGun>());
				state.VanillaSlotsPackId = layerRecord.ModId;
				state.VanillaSlotInternalNames = text2.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
				SessionLog.Info("selguns.rebuild", $"ванильные слоты основы {layerRecord.ModId} из её слоя: {state.VanillaSlotInternalNames.Count}");
			}
			if (list.Count > 0)
			{
				SessionLog.Info("selguns.rebuild", $"слои ганпаков: стволов {list.Count} [{string.Join(", ", list.Select((SelectedGun g) => g.InternalName + "<-" + g.GunpackId))}]");
				state = WithExtraGuns(state, list);
			}
		}
		byte[] selectedBytes = null;
		byte[] weaponBytes = null;
		HunterGunsSelectedRpfBuilder.BuildResult buildResult = null;
		if (hasActiveGunpack)
		{
			if (state.Guns.Any((SelectedGun g) => string.Equals(g.ExtractedFromActivePackId, gunpackState.ActiveGunpackId, StringComparison.OrdinalIgnoreCase)))
			{
				try
				{
					byte[] mergedBytes;
					List<string> droppedInternalNames;
					(mergedBytes, droppedInternalNames) = await BuildMergedWeaponBytesAsync(gunpackState.ActiveGunpackId, state, emit, ct);
					if (droppedInternalNames.Count > 0)
					{
						await MutateStateAsync((SelectedGunsState s) =>
						{
							s.Guns.RemoveAll((SelectedGun g) => droppedInternalNames.Contains(g.InternalName, StringComparer.OrdinalIgnoreCase));
						});
						state = await LoadStateAsync();
					}
					weaponBytes = mergedBytes;
				}
				catch (PackZipUnavailableException ex3)
				{
					return Fail(Loc.T("error.gunFilesDownloadFailed", ("gun", ex3.GunDisplayName)), emit);
				}
				catch (Exception ex4)
				{
					return Fail(Loc.T("error.gunpackNonStandardWeaponRpf", ("reason", ex4.Message)), emit);
				}
				if (weaponBytes == null || weaponBytes.Length == 0)
				{
					return Fail(Loc.T("error.weaponRpfBuildNoCache"), emit);
				}
			}
			else
			{
				string path = Path.Combine(Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "install-" + SanitiseId(gunpackState.ActiveGunpackId)), "miami_weapon.rpf");
				if (!File.Exists(path))
				{
					return Fail(Loc.T("error.cachedWeaponRpfMissing"), emit);
				}
				try
				{
					weaponBytes = await File.ReadAllBytesAsync(path, ct);
				}
				catch (Exception ex5)
				{
					return Fail(Loc.T("error.cachedWeaponRpfReadFailed", ("reason", ex5.Message)), emit);
				}
				if (state.Guns.Count > 0)
				{
					try
					{
						(buildResult, selectedBytes) = await BuildSelectedBytesInternalAsync(state, emit, ct);
					}
					catch (Exception ex6)
					{
						return Fail(Loc.T("error.selectedRpfBuildCrashed", ("reason", ex6.Message)), emit);
					}
					if ((object)buildResult == null || !buildResult.Success || selectedBytes == null || selectedBytes.Length == 0)
					{
						return Fail(Loc.T("error.selectedRpfBuildFailed", ("reason", buildResult?.Message ?? "?")), emit);
					}
					InjectResultDto injectResultDto = AuditSelectedBytes(selectedBytes, emit);
					if ((object)injectResultDto != null)
					{
						return injectResultDto;
					}
				}
				try
				{
					byte[] mergedBytes;
					List<string> droppedInternalNames2;
					(mergedBytes, droppedInternalNames2) = await BuildMergedWeaponBytesAsync(gunpackState.ActiveGunpackId, state, emit, ct);
					if (droppedInternalNames2.Count > 0)
					{
						await MutateStateAsync((SelectedGunsState s) =>
						{
							s.Guns.RemoveAll((SelectedGun g) => droppedInternalNames2.Contains(g.InternalName, StringComparer.OrdinalIgnoreCase));
						});
						state = await LoadStateAsync();
					}
					weaponBytes = mergedBytes;
					selectedBytes = null;
				}
				catch (PackZipUnavailableException ex7)
				{
					return Fail(Loc.T("error.gunFilesDownloadFailed", ("gun", ex7.GunDisplayName)), emit);
				}
				catch (Exception ex8)
				{
					return Fail(Loc.T("error.mergeSelectedIntoWeaponRpfFailed", ("reason", ex8.Message)), emit);
				}
				if (weaponBytes == null || weaponBytes.Length == 0)
				{
					return Fail(Loc.T("error.weaponRpfFromCacheFailed"), emit);
				}
			}
		}
		else if (state.Guns.Count > 0)
		{
			SessionLog.Info("selguns.rebuild", $"BuildSelectedBytes BEGIN - {state.Guns.Count} guns (no active gunpack)");
			try
			{
				(buildResult, selectedBytes) = await BuildSelectedBytesInternalAsync(state, emit, ct, customFiles, ownAttachments: true);
			}
			catch (Exception ex9)
			{
				SessionLog.Error("selguns.rebuild", "BuildSelectedBytes FAILED", ex9);
				return Fail(Loc.T("error.rpfBuildCrashed", ("reason", ex9.Message)), emit);
			}
			if ((object)buildResult == null || !buildResult.Success || selectedBytes == null || selectedBytes.Length == 0)
			{
				return Fail(Loc.T("error.rpfBuildFailed", ("reason", buildResult?.Message ?? "?")), emit);
			}
			InjectResultDto injectResultDto2 = AuditSelectedBytes(selectedBytes, emit);
			if ((object)injectResultDto2 != null)
			{
				return injectResultDto2;
			}
		}
		if (hasCustoms)
		{
			if ((weaponBytes != null && weaponBytes.Length > 0) || selectedBytes == null)
			{
				await Task.Run(() =>
				{
					ScaleGunModels(customFiles, emit, 71);
				}, ct);
			}
			if (weaponBytes != null && weaponBytes.Length > 0)
			{
				emit("merging_guns", 72, null, Loc.T("install.applyingCustomSkinsToWeaponRpf"));
				try
				{
					weaponBytes = await Task.Run(() => RpfFileMutator.Apply(weaponBytes, Array.Empty<string>(), customFiles), ct);
				}
				catch (Exception ex10)
				{
					return Fail(Loc.T("error.applyCustomSkinsFailed", ("reason", ex10.Message)), emit);
				}
			}
			else if (selectedBytes == null)
			{
				string custTemplate = await EnsureEmptyTemplateCachedAsync(emit, ct);
				string custOverlay = WalkUpForDirectory("templates\\overlaymags") ?? WalkUpForDirectory("MiamiGraphics.Core\\templates\\overlaymags");
				if (custTemplate == null || custOverlay == null)
				{
					return Fail(Loc.T("error.emptyTemplateOrOverlaymagsMissing"), emit);
				}
				emit("building_rpf", 60, null, Loc.T("install.buildingRpfCustomSkinsOnly", ("file", "miami_guns_selected.rpf")));
				bool custStubs = StandaloneAddStubs(customFiles);
				try
				{
					(HunterGunsSelectedRpfBuilder.BuildResult, byte[]) tuple5 = await Task.Run(() => HunterGunsSelectedRpfBuilder.BuildToBytes(customFiles, custOverlay, custTemplate, custStubs), ct);
					buildResult = tuple5.Item1;
					selectedBytes = tuple5.Item2;
				}
				catch (Exception ex11)
				{
					return Fail(Loc.T("error.customSkinsBuildFailed", ("reason", ex11.Message)), emit);
				}
				if ((object)buildResult == null || !buildResult.Success || selectedBytes == null || selectedBytes.Length == 0)
				{
					return Fail(Loc.T("error.customSkinsBuildFailed", ("reason", buildResult?.Message ?? "?")), emit);
				}
				InjectResultDto injectResultDto3 = AuditSelectedBytes(selectedBytes, emit);
				if ((object)injectResultDto3 != null)
				{
					return injectResultDto3;
				}
			}
		}
		if (selectedBytes == null && weaponBytes == null)
		{
			if (File.Exists(dlcTemplate))
			{
				emit("removing_from_dlc", 50, null, Loc.T("install.resettingDlcToCleanTemplate"));
				try
				{
					await Task.Run(() =>
					{
						TargetDlcEditor.RebuildFromTemplate(dlcTemplate, targetDlc, null, null);
					}, ct);
				}
				catch (Exception ex12)
				{
					return Fail(Loc.T("error.dlcRebuildFailed", ("reason", ex12.Message)), emit);
				}
			}
			else if (File.Exists(targetDlc))
			{
				try
				{
					TargetDlcEditor.DeleteTargetDlc(targetDlc);
				}
				catch (Exception ex13)
				{
					return Fail(Loc.T("error.dlcDeleteFailed", ("reason", ex13.Message)), emit);
				}
			}
			await MutateStateAsync((SelectedGunsState s) =>
			{
				s.LastBuiltAt = DateTime.UtcNow;
				s.LastBuiltSize = 0L;
				s.LastBuiltSha256 = null;
				s.LastInjectedSha256 = null;
			});
			emit("done", 100, null, Loc.T("install.nothingToPutInDlc"));
			return new InjectResultDto(Success: true, Loc.T("install.listEmptyDlcReset"), targetDlc);
		}
		if (!File.Exists(dlcTemplate))
		{
			emit("preparing", 65, null, Loc.T("install.downloadingCleanDlcTemplate"));
			if (!(await TrySeedTemplateFromR2Async(dlcTemplate, ct)) || !File.Exists(dlcTemplate))
			{
				return Fail(Loc.T("error.cleanDlcTemplateUnavailable"), emit);
			}
		}
		ISelectedGunsInstaller.EmitProgress emitProgress = emit;
		string detailMessage;
		if (weaponBytes != null && weaponBytes.Length > 0 && selectedBytes != null && selectedBytes.Length > 0)
		{
			detailMessage = Loc.T("install.rebuildingDlcGunpackAndSelected");
		}
		else
		{
			detailMessage = ((selectedBytes != null && selectedBytes.Length > 0) ? Loc.T("install.rebuildingDlcSelectedOnly") : Loc.T("install.rebuildingDlcGunpackOnly"));
		}
		emitProgress("injecting", 80, null, detailMessage);
		SessionLog.Info("selguns.rebuild", $"native RebuildFromTemplate BEGIN - weaponBytes={weaponBytes?.Length ?? 0}, selectedBytes={selectedBytes?.Length ?? 0}, guns={state.Guns.Count}, target={targetDlc}");
		try
		{
			await Task.Run(() =>
			{
				TargetDlcEditor.RebuildFromTemplate(dlcTemplate, targetDlc, weaponBytes, selectedBytes);
			}, ct);
		}
		catch (Exception ex14)
		{
			SessionLog.Error("selguns.rebuild", "native RebuildFromTemplate FAILED", ex14);
			return Fail(Loc.T("error.targetDlcRebuildFailed", ("reason", ex14.Message)), emit);
		}
		SessionLog.Info("selguns.rebuild", "native RebuildFromTemplate OK");
		string animWarning = null;
		try
		{
			await ReapplyAnimLooseFilesAsync(targetDlc, ct);
		}
		catch (Exception ex15)
		{
			SessionLog.Error("selguns.rebuild", "anim re-register failed", ex15);
			emit("injecting", 85, null, Loc.T("install.animDetailsFailedRebuildingWithout"));
			try
			{
				await Task.Run(() =>
				{
					TargetDlcEditor.RebuildFromTemplate(dlcTemplate, targetDlc, weaponBytes, selectedBytes);
				}, ct);
				animWarning = Loc.T("install.animDetailsNotReinstalled", ("reason", ex15.Message));
			}
			catch (Exception ex16)
			{
				SessionLog.Error("selguns.rebuild", "anim rollback rebuild FAILED", ex16);
				return Fail(Loc.T("error.animDetailsRollbackFailed", ("reason", ex15.Message)), emit);
			}
		}
		string injectedSha = (((object)buildResult != null) ? (TargetDlcEditor.ComputeEmbeddedRpfSha256(targetDlc, "miami_weapon.rpf") ?? TargetDlcEditor.ComputeEmbeddedRpfSha256(targetDlc, "miami_guns_selected.rpf") ?? buildResult.Sha256) : null);
		await MutateStateAsync((SelectedGunsState s) =>
		{
			s.LastBuiltAt = DateTime.UtcNow;
			s.LastBuiltSize = buildResult?.FinalSize ?? 0;
			s.LastBuiltSha256 = buildResult?.Sha256;
			s.LastInjectedSha256 = injectedSha;
		});
		string text3 = (((((object)buildResult == null) & hasActiveGunpack) && weaponBytes != null && weaponBytes.Length > 0) ? Loc.T("install.gunpackDlcDone", ("pack", gunpackState.ActiveGunpackName ?? gunpackState.ActiveGunpackId ?? "?"), ("mb", weaponBytes.Length / 1048576)) : Loc.T("install.selectedGunsDone", ("count", state.Guns.Count), ("kb", (buildResult?.FinalSize ?? 0) / 1024), ("sha", (buildResult?.Sha256 ?? "-").Substring(0, Math.Min(8, buildResult?.Sha256?.Length ?? 1)))));
		if (animWarning != null)
		{
			text3 += Loc.T("install.doneWarningSuffix", ("warning", animWarning));
		}
		emit("done", 100, null, text3);
		return new InjectResultDto(Success: true, (animWarning == null) ? Loc.T("install.gunsSelectedDlcRebuilt", ("count", state.Guns.Count)) : Loc.T("install.gunsSelectedDlcRebuiltBut", ("count", state.Guns.Count), ("warning", animWarning)), targetDlc);
	}

	private async Task<List<SelectedGun>> LayerGunsAsync(InstalledGunpackState gunpackState, SelectedGunsState state)
	{
		List<SelectedGun> result = new List<SelectedGun>();
		LayerStack stack = gunpackState.Layers;
		if (stack == null || stack.Layers.Count < 2)
		{
			return result;
		}
		string baseId = stack.Bottom.ModId;
		HashSet<string> picked = new HashSet<string>(state.Guns.Select((SelectedGun g) => g.InternalName), StringComparer.OrdinalIgnoreCase);
		IReadOnlyDictionary<string, string> owners = LayerPlanner.EffectiveOwners(stack);
		HashSet<string> baseGuns = new HashSet<string>((await _packs.ListGunsAsync(baseId)).Select((GunpackGun g) => g.WeaponPrefix + g.BaseName), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<GunpackGun>> catalog = new Dictionary<string, List<GunpackGun>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (slot, owner) in owners.OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.Ordinal))
		{
			if (string.Equals(owner, baseId, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string internalName = GunpackSlots.InternalNameOf(slot);
			if (internalName == null || picked.Contains(internalName))
			{
				continue;
			}
			LayerRecord layer = stack.Find(owner);
			string zipUrl = layer.Extra?.GetValueOrDefault("packZipUrl");
			string zipSha = layer.Extra?.GetValueOrDefault("packZipSha256");
			if (string.IsNullOrEmpty(zipUrl) || string.IsNullOrEmpty(zipSha))
			{
				throw new InvalidOperationException(Loc.T("error.packNoPackZip") + " (" + (layer.Name ?? owner) + ")");
			}
			if (!catalog.TryGetValue(owner, out List<GunpackGun> value))
			{
				Dictionary<string, List<GunpackGun>> dictionary = catalog;
				string key = owner;
				value = (dictionary[key] = await _packs.ListGunsAsync(owner));
			}
			GunpackGun gunpackGun = value.FirstOrDefault((GunpackGun g) => string.Equals(g.WeaponPrefix + g.BaseName, internalName, StringComparison.OrdinalIgnoreCase));
			if (gunpackGun != null)
			{
				List<string> files = gunpackGun.Files;
				if (files != null && files.Count > 0)
				{
					result.Add(new SelectedGun
					{
						GunpackId = owner,
						GunpackName = (layer.Name ?? owner),
						GunId = gunpackGun.Id.ToString(),
						InternalName = gunpackGun.WeaponPrefix + gunpackGun.BaseName,
						DisplayName = (gunpackGun.DisplayName ?? gunpackGun.BaseName ?? internalName),
						BaseName = (gunpackGun.BaseName ?? ""),
						WeaponPrefix = (gunpackGun.WeaponPrefix ?? ""),
						Files = new List<string>(gunpackGun.Files),
						PackZipUrl = zipUrl,
						PackZipSha256 = zipSha,
						SelectedAt = layer.InstalledAt,
						ExtractedFromActivePackId = (baseGuns.Contains(internalName) ? baseId : null)
					});
					continue;
				}
			}
			SessionLog.Warn("selguns.rebuild", $"слой {owner}: ствола {internalName} нет в каталоге - остаётся у основы");
		}
		return result;
	}

	private static SelectedGunsState WithExtraGuns(SelectedGunsState state, IEnumerable<SelectedGun> extra)
	{
		return new SelectedGunsState
		{
			SchemaVersion = state.SchemaVersion,
			Guns = state.Guns.Concat(extra).ToList(),
			LastBuiltAt = state.LastBuiltAt,
			LastBuiltSize = state.LastBuiltSize,
			LastBuiltSha256 = state.LastBuiltSha256,
			LastInjectedSha256 = state.LastInjectedSha256,
			VanillaSlotsPackId = state.VanillaSlotsPackId,
			VanillaSlotInternalNames = state.VanillaSlotInternalNames
		};
	}

	public async Task<byte[]?> BuildBytesFromStateAsync(CancellationToken ct)
	{
		SelectedGunsState selectedGunsState = await LoadStateAsync();
		if (selectedGunsState.Guns.Count == 0)
		{
			return null;
		}
		ISelectedGunsInstaller.EmitProgress emit = (string _, int _, string? _, string? _) =>
		{
		};
		var (buildResult, array) = await BuildSelectedBytesInternalAsync(selectedGunsState, emit, ct);
		if (!buildResult.Success || array.Length == 0)
		{
			throw new InvalidOperationException("BuildBytesFromState failed: " + buildResult.Message);
		}
		return array;
	}

	private async Task<(HunterGunsSelectedRpfBuilder.BuildResult result, byte[] bytes)> BuildSelectedBytesInternalAsync(SelectedGunsState state, ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct, IReadOnlyDictionary<string, byte[]>? extraOverlayFiles = null, bool ownAttachments = false)
	{
		string templatePath;
		string key = (templatePath = await EnsureEmptyTemplateCachedAsync(emit, ct));
		string overlayDir = WalkUpForDirectory("templates\\overlaymags") ?? WalkUpForDirectory("MiamiGraphics.Core\\templates\\overlaymags");
		if (templatePath == null || overlayDir == null)
		{
			throw new FileNotFoundException(Loc.T("error.emptyRpfOrOverlaymagsUnavailable"));
		}
		List<IGrouping<string, SelectedGun>> packs = state.Guns.GroupBy((SelectedGun g) => g.GunpackId, StringComparer.OrdinalIgnoreCase).ToList();
		emit("downloading_packs", 5, null, Loc.T("install.sourcesPacksGuns", ("packs", packs.Count), ("guns", state.Guns.Count)));
		Dictionary<string, string> packZipPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		int packIdx = 0;
		foreach (IGrouping<string, SelectedGun> item in packs)
		{
			ct.ThrowIfCancellationRequested();
			SelectedGun first = item.First();
			packIdx++;
			int pctStart = 5 + (packIdx - 1) * 30 / Math.Max(1, packs.Count);
			int pctEnd = 5 + packIdx * 30 / Math.Max(1, packs.Count);
			emit("downloading_packs", pctStart, null, Loc.T("install.packZipOfPack", ("pack", first.GunpackName), ("index", packIdx), ("total", packs.Count)));
			string value = await _packZipCache.EnsurePackZipAsync(first.PackZipUrl, first.PackZipSha256, null, new Progress<(long, long)>(((long received, long total) p) =>
			{
				if (p.total > 0)
				{
					int percent = pctStart + (int)((pctEnd - pctStart) * p.received / Math.Max(1L, p.total));
					emit("downloading_packs", percent, null, Loc.T("install.packDownloadMb", ("pack", first.GunpackName), ("done", p.received / 1048576), ("total", p.total / 1048576)));
				}
			}), ct);
			packZipPaths[first.GunpackId] = value;
		}
		emit("extracting", 40, null, Loc.T("install.extractingSelectedGunFiles"));
		Dictionary<string, byte[]> allFiles = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		byte[] value2;
		foreach (IGrouping<string, SelectedGun> item2 in packs)
		{
			string packZipPath = packZipPaths[item2.Key];
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (SelectedGun item3 in item2)
			{
				foreach (string file in item3.Files)
				{
					hashSet.Add(file);
				}
			}
			if (hashSet.Count == 0)
			{
				continue;
			}
			Dictionary<string, byte[]> dictionary = PackZipCache.ExtractFiles(packZipPath, hashSet);
			_ = dictionary.Count;
			foreach (KeyValuePair<string, byte[]> item4 in dictionary)
			{
				item4.Deconstruct(out key, out value2);
				string key2 = key;
				byte[] value3 = value2;
				allFiles[key2] = value3;
			}
		}
		if (ownAttachments)
		{
			await AddOwnAttachmentsAsync(state.Guns.Select((SelectedGun g) => (InternalName: g.InternalName, GunpackId: g.GunpackId)), null, allFiles, ct);
		}
		if (extraOverlayFiles != null && extraOverlayFiles.Count > 0)
		{
			foreach (KeyValuePair<string, byte[]> extraOverlayFile in extraOverlayFiles)
			{
				extraOverlayFile.Deconstruct(out key, out value2);
				string text = key;
				byte[] array = value2;
				if (!string.IsNullOrEmpty(text) && array != null && array.Length > 0)
				{
					allFiles[Path.GetFileName(text)] = array;
				}
			}
		}
		if (allFiles.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.noGunFilesInPackZips"));
		}
		GunScaleSettings.Snapshot snapshot = GunScaleSettings.Get();
		GunsmithShadow.PrepareTicket prepareTicket = GunsmithShadow.BeginPrepare("selected", allFiles, shrink: true, snapshot.IsStandard ? 1f : snapshot.PackScale, snapshot.IsStandard ? null : snapshot.PerGun, 100663296L);
		ShrinkOversizedResources(allFiles, emit, prepareTicket);
		ScaleGunModels(allFiles, emit, 55, snapshot, prepareTicket);
		GunsmithShadow.EndPrepare(prepareTicket, allFiles, null);
		AddBakedMagazineStubs(state.Guns.Select((SelectedGun g) => (GunpackId: g.GunpackId, InternalName: g.InternalName)), overlayDir, allFiles);
		emit("building_rpf", 60, null, Loc.T("install.buildingRpf", ("file", "miami_guns_selected.rpf")));
		bool addStubs = StandaloneAddStubs(allFiles);
		return await Task.Run(() => HunterGunsSelectedRpfBuilder.BuildToBytes(allFiles, overlayDir, templatePath, addStubs), ct);
	}

	private static void AddBakedMagazineStubs(IEnumerable<(string PackId, string InternalName)> guns, string overlayDir, Dictionary<string, byte[]> files)
	{
		if (!GunAttachmentSettings.InvisibleAttachments)
		{
			return;
		}
		IReadOnlyList<string> readOnlyList = BakedMagazines.StubFileNames(guns, files.ContainsKey);
		if (readOnlyList.Count == 0)
		{
			return;
		}
		string path = Path.Combine(overlayDir, "w_sr_mr_mk2_barrel_1.ydr");
		if (!File.Exists(path))
		{
			return;
		}
		byte[] value = File.ReadAllBytes(path);
		foreach (string item in readOnlyList)
		{
			files[item] = value;
		}
		SessionLog.Info("selguns.build", $"вшитые магазины: пустые магазины {readOnlyList.Count} [{string.Join(", ", readOnlyList)}]");
	}

	private static bool StandaloneAddStubs(IReadOnlyDictionary<string, byte[]> files)
	{
		if (!GunAttachmentSettings.InvisibleAttachments)
		{
			return OverlayStubPolicy.HasOwnAttachments(files.Select((KeyValuePair<string, byte[]> kv) => ((string Key, long))(Key: kv.Key, kv.Value.Length)));
		}
		return true;
	}

	private async Task<InstalledGunpackState?> ReadInstalledGunpackStateAsync()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "admin", "installed_gunpack.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			InstalledGunpackState result;
			await using (FileStream fs = File.OpenRead(path))
			{
				InstalledGunpackState installedGunpackState = await JsonSerializer.DeserializeAsync<InstalledGunpackState>(fs, Json);
				result = ((installedGunpackState == null || !installedGunpackState.IsAnimated) ? installedGunpackState : null);
			}
			return result;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private async Task<(byte[]? bytes, List<string> droppedInternalNames)> BuildMergedWeaponBytesAsync(string activePackId, SelectedGunsState state, ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		string path = Path.Combine(Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "install-" + SanitiseId(activePackId)), "miami_weapon.rpf");
		if (!File.Exists(path))
		{
			return (bytes: null, droppedInternalNames: new List<string>());
		}
		byte[] weaponBytes;
		byte[] value = (weaponBytes = await File.ReadAllBytesAsync(path, ct));
		IReadOnlyList<GunpackGun> readOnlyList;
		try
		{
			readOnlyList = await _packs.ListGunsAsync(activePackId);
		}
		catch (Exception)
		{
			readOnlyList = Array.Empty<GunpackGun>();
		}
		Dictionary<string, GunpackGun> activeByInternal = new Dictionary<string, GunpackGun>(StringComparer.OrdinalIgnoreCase);
		foreach (GunpackGun item in readOnlyList)
		{
			activeByInternal[item.WeaponPrefix + item.BaseName] = item;
		}
		HashSet<string> removeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> addByName = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> droppedInternalNames = new List<string>();
		int idx = 0;
		string key;
		foreach (SelectedGun s in state.Guns)
		{
			idx++;
			int percent = 60 + ((state.Guns.Count > 0) ? (idx * 8 / state.Guns.Count) : 0);
			emit("merging_guns", percent, null, Loc.T("install.preparingGun", ("gun", s.DisplayName)));
			Dictionary<string, byte[]> dictionary;
			try
			{
				if (string.IsNullOrWhiteSpace(s.PackZipUrl) || string.IsNullOrWhiteSpace(s.PackZipSha256))
				{
					droppedInternalNames.Add(s.InternalName);
					continue;
				}
				dictionary = PackZipCache.ExtractFiles(await _packZipCache.EnsurePackZipAsync(s.PackZipUrl, s.PackZipSha256, null, null, ct), s.Files);
				if (dictionary.Count == 0)
				{
					droppedInternalNames.Add(s.InternalName);
					continue;
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception inner)
			{
				throw new PackZipUnavailableException(s.DisplayName, inner);
			}
			if (s.ExtractedFromActivePackId == activePackId && activeByInternal.TryGetValue(s.InternalName, out GunpackGun value2))
			{
				List<string> files = value2.Files;
				if (files != null && files.Count > 0)
				{
					foreach (string file in value2.Files)
					{
						removeNames.Add(file);
					}
				}
			}
			foreach (KeyValuePair<string, byte[]> item2 in dictionary)
			{
				item2.Deconstruct(out key, out value);
				string key2 = key;
				byte[] value3 = value;
				addByName[key2] = value3;
			}
		}
		await AddOwnAttachmentsAsync(from g in state.Guns
			where !droppedInternalNames.Contains(g.InternalName, StringComparer.OrdinalIgnoreCase)
			select (InternalName: g.InternalName, GunpackId: g.GunpackId), activePackId, addByName, ct);
		GunsmithShadow.PrepareTicket prepareTicket = GunsmithShadow.BeginPrepare("merge.shrink", addByName, shrink: true, 1f, null, 100663296L);
		ShrinkOversizedResources(addByName, emit, prepareTicket);
		GunsmithShadow.EndPrepare(prepareTicket, addByName, null);
		if (!string.IsNullOrWhiteSpace(state.VanillaSlotsPackId) && string.Equals(state.VanillaSlotsPackId, activePackId, StringComparison.OrdinalIgnoreCase))
		{
			List<string> files = state.VanillaSlotInternalNames;
			if (files != null && files.Count > 0)
			{
				HashSet<string> hashSet = new HashSet<string>(state.Guns.Select((SelectedGun g) => g.InternalName), StringComparer.OrdinalIgnoreCase);
				int num = 0;
				foreach (string vanillaSlotInternalName in state.VanillaSlotInternalNames)
				{
					if (hashSet.Contains(vanillaSlotInternalName) || !activeByInternal.TryGetValue(vanillaSlotInternalName, out GunpackGun value4))
					{
						continue;
					}
					files = value4.Files;
					if (files == null || files.Count <= 0)
					{
						continue;
					}
					foreach (string file2 in value4.Files)
					{
						removeNames.Add(file2);
					}
					num++;
				}
			}
		}
		Dictionary<string, byte[]> overlayStubs = LoadOverlayMagStubs();
		bool addStubs = true;
		bool invisible = GunAttachmentSettings.InvisibleAttachments;
		if (overlayStubs.Count > 0 && !invisible)
		{
			try
			{
				List<(string Name, long Size)> root = await Task.Run(() => RpfFileMutator.RootFiles(weaponBytes), ct);
				OverlayStubPolicy.Decision decision = OverlayStubPolicy.Decide(invisible: false, root, overlayStubs.ContainsKey);
				addStubs = decision.AddStubs;
				foreach (string item3 in decision.RemoveBaked)
				{
					removeNames.Add(item3);
				}
				if (addStubs)
				{
					GunpackAttachmentsLook.Result result = await Task.Run(() => RpfFileMutator.ClassifyAttachments(weaponBytes), ct);
					if ((object)result != null && result.Look == "hides")
					{
						addStubs = false;
						int num2 = 0;
						foreach (var item4 in root.Where(((string Name, long Size) f) => OverlayStubPolicy.IsAttachment(f.Name)))
						{
							if (removeNames.Add(item4.Name))
							{
								num2++;
							}
						}
						SessionLog.Info("selguns.merge", $"«Невидимые обвесы» выкл, пак прячет обвесы пустышками - снято {num2}, видны ванильные");
					}
				}
			}
			catch (Exception)
			{
			}
		}
		SessionLog.Info("selguns.merge", "невидимые обвесы: " + (invisible ? "вкл" : "выкл") + ", заглушки " + (addStubs ? "кладём" : "не кладём"));
		if (invisible && overlayStubs.TryGetValue("w_sr_mr_mk2_barrel_1.ydr", out byte[] value5))
		{
			IReadOnlyList<string> readOnlyList2 = BakedMagazines.StubFileNames((from kv in activeByInternal.Where((KeyValuePair<string, GunpackGun> kv) =>
				{
					List<string> files2 = kv.Value.Files;
					return files2 != null && files2.Count > 0 && !kv.Value.Files.All(removeNames.Contains);
				})
				select (activePackId: activePackId, Key: kv.Key)).Concat(from g in state.Guns
				where !droppedInternalNames.Contains(g.InternalName, StringComparer.OrdinalIgnoreCase)
				select (GunpackId: g.GunpackId, InternalName: g.InternalName)), addByName.ContainsKey);
			if (readOnlyList2.Count > 0)
			{
				overlayStubs = new Dictionary<string, byte[]>(overlayStubs, StringComparer.OrdinalIgnoreCase);
				foreach (string item5 in readOnlyList2)
				{
					overlayStubs.TryAdd(item5, value5);
				}
				SessionLog.Info("selguns.merge", $"вшитые магазины: пустые магазины {readOnlyList2.Count} [{string.Join(", ", readOnlyList2)}]");
			}
		}
		GunScaleSettings.Snapshot scale = GunScaleSettings.Get();
		if (!scale.IsStandard)
		{
			try
			{
				foreach (KeyValuePair<string, byte[]> item6 in await Task.Run(() => RpfFileMutator.ReadRootFiles(weaponBytes, (string name, long size) => name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) && size > 4096 && !removeNames.Contains(name) && !addByName.ContainsKey(name)), ct))
				{
					item6.Deconstruct(out key, out value);
					string key3 = key;
					byte[] value6 = value;
					addByName[key3] = value6;
				}
			}
			catch (Exception ex4)
			{
				SessionLog.Warn("selguns.scale", "модели пака не прочитать: " + ex4.Message + " - уменьшатся только выбранные стволы");
			}
		}
		GunsmithShadow.PrepareTicket prepScale = (scale.IsStandard ? null : GunsmithShadow.BeginPrepare("merge.scale", addByName, shrink: false, scale.PackScale, scale.PerGun, 100663296L));
		await Task.Run(() =>
		{
			ScaleGunModels(addByName, emit, 68, scale, prepScale);
		}, ct);
		GunsmithShadow.EndPrepare(prepScale, addByName, null);
		if (removeNames.Count > 0 || addByName.Count > 0)
		{
			emit("merging_guns", 70, null, Loc.T("install.rebuildingWeaponRpf"));
			try
			{
				weaponBytes = RpfFileMutator.Apply(weaponBytes, removeNames, addByName, overlayStubs, addStubs);
			}
			catch (Exception)
			{
				throw;
			}
		}
		else
		{
			emit("merging_guns", 70, null, Loc.T("install.rebuildingWeaponRpf"));
			weaponBytes = await Task.Run(() => RpfFileMutator.NormalizeAndFix(weaponBytes, overlayStubs, addStubs), ct);
		}
		return (bytes: weaponBytes, droppedInternalNames: droppedInternalNames);
	}

	private async Task AddOwnAttachmentsAsync(IEnumerable<(string InternalName, string PackId)> guns, string? activePackId, IDictionary<string, byte[]> into, CancellationToken ct)
	{
		foreach (var (internalName, packId) in guns)
		{
			if (string.IsNullOrWhiteSpace(packId) || string.Equals(packId, activePackId, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			IReadOnlyList<string> models = GunAttachments.FromPack(internalName);
			if (models.Count == 0)
			{
				continue;
			}
			try
			{
				GunpackItem pack = await _packs.GetByIdAsync(packId);
				if (pack == null)
				{
					continue;
				}
				Dictionary<string, byte[]> dictionary = await _attachCache.FetchAsync(pack, models.ToList(), ct);
				foreach (var (key, value) in dictionary)
				{
					into[key] = value;
				}
				SessionLog.Info("selguns.attach", $"{internalName}: свои обвесы и магазины из «{pack.Name}» - {dictionary.Count} файлов" + ((dictionary.Count > 0) ? (" [" + string.Join(", ", dictionary.Keys.OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase)) + "]") : ""));
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex2)
			{
				SessionLog.Info("selguns.attach", $"{internalName}: обвесы пака {packId} не взяты ({ex2.Message}) - останутся от основного");
			}
		}
	}

	private static Dictionary<string, byte[]> LoadOverlayMagStubs()
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		try
		{
			string text = WalkUpForDirectory("templates\\overlaymags") ?? WalkUpForDirectory("MiamiGraphics.Core\\templates\\overlaymags");
			if (text == null)
			{
				return dictionary;
			}
			foreach (string item in Directory.EnumerateFiles(text, "*", SearchOption.AllDirectories))
			{
				byte[] array = File.ReadAllBytes(item);
				if (array.Length != 0)
				{
					dictionary[Path.GetFileName(item)] = array;
				}
			}
		}
		catch (Exception)
		{
		}
		return dictionary;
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

	public async Task<InjectResultDto> ApplyStandaloneCustomAsync(string internalName, string displayName, string packId, IReadOnlyDictionary<string, byte[]> gunFilesByName, ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		if (gunFilesByName == null || gunFilesByName.Count == 0)
		{
			return Fail(Loc.T("error.noFilesForSkinInstall"), emit);
		}
		if (string.IsNullOrWhiteSpace(internalName))
		{
			return Fail(Loc.T("error.customSkinInternalNameRequired"), emit);
		}
		using (await UpdateRpfMutex.AcquireAsync("gunskin-apply", ct))
		{
			emit("starting", 0, null, Loc.T("install.preparingCustomSkin"));
			CustomSkinEntry prev = (await LoadCustomsAsync()).Customs.FirstOrDefault((CustomSkinEntry c) => string.Equals(c.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			Dictionary<string, byte[]> prevFiles = SnapshotDir(CustomCacheDir(internalName));
			Dictionary<string, byte[]> prevAnimFiles = SnapshotDir(AnimCacheDir(internalName));
			List<AnimDetailEntry> prevAnims = new List<AnimDetailEntry>();
			await MutateCustomsAsync((CustomSkinsState s) =>
			{
				prevAnims = s.TakeAnimDetails(internalName);
			});
			if (prevAnims.Count > 0)
			{
				try
				{
					string path = AnimCacheDir(internalName);
					if (Directory.Exists(path))
					{
						Directory.Delete(path, recursive: true);
					}
				}
				catch
				{
				}
				SessionLog.Info("selguns.customs", $"{internalName}: новый скин без детали - снята аним-деталь прежнего ({prevAnims.Count})");
			}
			await AddOrReplaceCustomAsync(internalName, displayName, packId, gunFilesByName);
			InjectResultDto result = await RebuildAsync(emit, ct);
			if (!result.Success)
			{
				if ((object)prev == null)
				{
					await ForgetCustomAsync(internalName);
				}
				else
				{
					await AddOrReplaceCustomAsync(prev.InternalName, prev.DisplayName, prev.PackId, prevFiles);
				}
				if (prevAnims.Count > 0)
				{
					RestoreDir(AnimCacheDir(internalName), prevAnimFiles);
					await MutateCustomsAsync((CustomSkinsState s) =>
					{
						s.AnimDetails.AddRange(prevAnims);
					});
				}
			}
			return result;
		}
	}

	public async Task<InjectResultDto> ApplyStandaloneAnimAsync(string internalName, string displayName, string packId, IReadOnlyDictionary<string, byte[]> gunFilesByName, IReadOnlyList<TargetDlcEditor.AnimLooseFile> looseFiles, (string DlcName, string RelPath, byte[] Bytes)? updateRpfPatch, ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		if (gunFilesByName == null || gunFilesByName.Count == 0)
		{
			return Fail(Loc.T("error.noFilesForAnimDetailInstall"), emit);
		}
		if (string.IsNullOrWhiteSpace(internalName))
		{
			return Fail(Loc.T("error.animDetailGunUnknown"), emit);
		}
		using (await UpdateRpfMutex.AcquireAsync("anim-apply", ct))
		{
			emit("starting", 0, null, Loc.T("install.preparingAnimDetail"));
			string gtaPath = await _resolveGtaPath();
			if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
			{
				return Fail(Loc.T("error.gtaNotFoundSetPathInSettings"), emit);
			}
			string targetDlc = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
			await AddOrReplaceCustomAsync(internalName, displayName, packId, gunFilesByName);
			await AddOrReplaceAnimDetailAsync(internalName, displayName, packId, looseFiles, updateRpfPatch);
			emit("injecting", 40, null, Loc.T("install.rebuildingDlcWithAnimDetail"));
			InjectResultDto injectResultDto = await RebuildAsync(emit, ct);
			if (!injectResultDto.Success)
			{
				return injectResultDto;
			}
			if (updateRpfPatch.HasValue)
			{
				(string DlcName, string RelPath, byte[] Bytes) p = updateRpfPatch.GetValueOrDefault();
				byte[] item = p.Bytes;
				if (item != null && item.Length > 0)
				{
					emit("weaponmeta", 92, null, Loc.T("install.writingWeaponMetaToUpdateRpf"));
					try
					{
						string updateRpf = Path.Combine(gtaPath, "update", "update.rpf");
						await Task.Run(() =>
						{
							TargetDlcEditor.PatchUpdateRpfDlcPatch(updateRpf, p.DlcName, p.RelPath, p.Bytes);
						}, ct);
					}
					catch (Exception ex)
					{
						return Fail(Loc.T("error.weaponMetaPatchFailed", ("reason", ex.Message)), emit);
					}
				}
			}
			emit("done", 100, null, Loc.T("install.animDetailInstalledCheckInGame"));
			return new InjectResultDto(Success: true, Loc.T("install.animDetailInstalledCoexists"), targetDlc);
		}
	}

	private static string AnimCacheDir(string internalName)
	{
		return Path.Combine(CustomsCacheRoot, "anim", SanitiseId(internalName));
	}

	private async Task AddOrReplaceAnimDetailAsync(string internalName, string displayName, string packId, IReadOnlyList<TargetDlcEditor.AnimLooseFile> looseFiles, (string DlcName, string RelPath, byte[] Bytes)? updateRpfPatch)
	{
		string dir = AnimCacheDir(internalName);
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
		Directory.CreateDirectory(dir);
		List<AnimLooseDesc> descs = new List<AnimLooseDesc>();
		int i = 0;
		foreach (TargetDlcEditor.AnimLooseFile f in looseFiles ?? Array.Empty<TargetDlcEditor.AnimLooseFile>())
		{
			if ((object)f != null && !string.IsNullOrWhiteSpace(f.RelPath))
			{
				string bytesFile = null;
				byte[] bytes = f.Bytes;
				if (bytes != null && bytes.Length > 0)
				{
					bytesFile = $"loose_{i++}_{SanitiseId(Path.GetFileName(f.RelPath))}";
					await File.WriteAllBytesAsync(Path.Combine(dir, bytesFile), f.Bytes);
				}
				descs.Add(new AnimLooseDesc(f.RelPath, f.ContentXmlFileType, f.Contents, bytesFile));
			}
		}
		string updDlc = null;
		string updRel = null;
		string updFile = null;
		if (updateRpfPatch.HasValue)
		{
			(string, string, byte[]) valueOrDefault = updateRpfPatch.GetValueOrDefault();
			byte[] bytes = valueOrDefault.Item3;
			if (bytes != null && bytes.Length > 0)
			{
				updDlc = valueOrDefault.Item1;
				updRel = valueOrDefault.Item2;
				updFile = "update_meta.bin";
				await File.WriteAllBytesAsync(Path.Combine(dir, updFile), valueOrDefault.Item3);
			}
		}
		await MutateCustomsAsync((CustomSkinsState s) =>
		{
			s.AnimDetails.RemoveAll((AnimDetailEntry a) => string.Equals(a.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			s.AnimDetails.Add(new AnimDetailEntry(internalName, string.IsNullOrWhiteSpace(displayName) ? internalName : displayName, packId ?? string.Empty, descs, updDlc, updRel, updFile));
		});
	}

	private async Task ReapplyAnimLooseFilesAsync(string targetDlc, CancellationToken ct)
	{
		List<AnimDetailEntry> animDetails = (await LoadCustomsAsync()).AnimDetails;
		if (animDetails == null || animDetails.Count == 0)
		{
			return;
		}
		List<TargetDlcEditor.AnimLooseFile> loose = new List<TargetDlcEditor.AnimLooseFile>();
		foreach (AnimDetailEntry item in animDetails)
		{
			string dir = AnimCacheDir(item.InternalName);
			foreach (AnimLooseDesc d in item.Loose ?? new List<AnimLooseDesc>())
			{
				byte[] bytes = null;
				if (!string.IsNullOrEmpty(d.BytesFile))
				{
					string path = Path.Combine(dir, d.BytesFile);
					if (File.Exists(path))
					{
						try
						{
							bytes = await File.ReadAllBytesAsync(path, ct);
						}
						catch
						{
						}
					}
				}
				loose.Add(new TargetDlcEditor.AnimLooseFile(d.RelPath, bytes, d.ContentXmlFileType, d.Contents));
			}
		}
		if (loose.Count != 0)
		{
			await Task.Run(() =>
			{
				TargetDlcEditor.InstallAnimLooseFiles(targetDlc, loose, Path.GetFileName(targetDlc));
			}, ct);
		}
	}

	private static string CustomCacheDir(string internalName)
	{
		return Path.Combine(CustomsCacheRoot, SanitiseId(internalName));
	}

	private static Dictionary<string, byte[]> LoadCustomFilesFromCache(IEnumerable<CustomSkinEntry> entries)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (CustomSkinEntry entry in entries)
		{
			string path = CustomCacheDir(entry.InternalName);
			if (!Directory.Exists(path))
			{
				continue;
			}
			foreach (string item in Directory.EnumerateFiles(path))
			{
				try
				{
					dictionary[Path.GetFileName(item)] = File.ReadAllBytes(item);
				}
				catch (Exception)
				{
				}
			}
		}
		return dictionary;
	}

	private async Task<CustomSkinsState> ReadCustomsUnlocked()
	{
		if (File.Exists(CustomSkinsFilePath))
		{
			try
			{
				CustomSkinsState result;
				await using (FileStream fs = File.OpenRead(CustomSkinsFilePath))
				{
					result = (await JsonSerializer.DeserializeAsync<CustomSkinsState>(fs, Json)) ?? new CustomSkinsState();
				}
				return result;
			}
			catch (Exception)
			{
				return new CustomSkinsState();
			}
		}
		if (File.Exists(LegacyCustomSkinFilePath))
		{
			try
			{
				CustomSkinAppliedDto customSkinAppliedDto = JsonSerializer.Deserialize<CustomSkinAppliedDto>(await File.ReadAllTextAsync(LegacyCustomSkinFilePath));
				CustomSkinsState customSkinsState = new CustomSkinsState();
				if ((object)customSkinAppliedDto != null && !string.IsNullOrWhiteSpace(customSkinAppliedDto.InternalName))
				{
					customSkinsState.Customs.Add(new CustomSkinEntry(customSkinAppliedDto.InternalName, customSkinAppliedDto.DisplayName, customSkinAppliedDto.PackId));
				}
				return customSkinsState;
			}
			catch (Exception)
			{
			}
		}
		return new CustomSkinsState();
	}

	private async Task<CustomSkinsState> LoadCustomsAsync()
	{
		await _customsLock.WaitAsync();
		try
		{
			return await ReadCustomsUnlocked();
		}
		finally
		{
			_customsLock.Release();
		}
	}

	private async Task MutateCustomsAsync(Action<CustomSkinsState> mutate)
	{
		await _customsLock.WaitAsync();
		try
		{
			CustomSkinsState customSkinsState = await ReadCustomsUnlocked();
			mutate(customSkinsState);
			await using FileStream fs = File.Create(CustomSkinsFilePath);
			await JsonSerializer.SerializeAsync((Stream)fs, customSkinsState, Json, default(CancellationToken));
		}
		finally
		{
			_customsLock.Release();
		}
	}

	public async Task<List<CustomSkinEntry>> GetCustomsAsync()
	{
		return new List<CustomSkinEntry>((await LoadCustomsAsync()).Customs);
	}

	public async Task AddOrReplaceCustomAsync(string internalName, string displayName, string packId, IReadOnlyDictionary<string, byte[]> files)
	{
		if (string.IsNullOrWhiteSpace(internalName))
		{
			throw new ArgumentException("internalName required", "internalName");
		}
		string dir = CustomCacheDir(internalName);
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
		Directory.CreateDirectory(dir);
		if (files != null)
		{
			foreach (var (text2, array2) in files)
			{
				if (!string.IsNullOrWhiteSpace(text2) && array2 != null && array2.Length != 0)
				{
					string fileName = Path.GetFileName(text2);
					if (!string.IsNullOrEmpty(fileName))
					{
						await File.WriteAllBytesAsync(Path.Combine(dir, fileName), array2);
					}
				}
			}
		}
		await MutateCustomsAsync((CustomSkinsState s) =>
		{
			s.Customs.RemoveAll((CustomSkinEntry c) => string.Equals(c.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			s.Customs.Add(new CustomSkinEntry(internalName, string.IsNullOrWhiteSpace(displayName) ? internalName : displayName, packId ?? string.Empty));
		});
	}

	public async Task<InjectResultDto> RemoveCustomAsync(string internalName, ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(internalName))
		{
			return Fail("internalName required", emit);
		}
		using (await UpdateRpfMutex.AcquireAsync("gunskin-remove", ct))
		{
			emit("starting", 0, null, null);
			DroppedCustom customs = await DropCustomWithSnapshotAsync(internalName);
			if ((object)customs == null)
			{
				emit("done", 100, null, Loc.T("install.skinWasNotInListSkip"));
				return new InjectResultDto(Success: true, Loc.T("install.wasNotInList"), null);
			}
			InjectResultDto result = await RebuildAsync(emit, ct);
			if (!result.Success)
			{
				await customs.RestoreAsync();
			}
			return result;
		}
	}

	private async Task<DroppedCustom?> DropCustomWithSnapshotAsync(string internalName)
	{
		CustomSkinsState customSkinsState = await LoadCustomsAsync();
		List<CustomSkinEntry> removedCustoms = customSkinsState.Customs.Where((CustomSkinEntry c) => string.Equals(c.InternalName, internalName, StringComparison.OrdinalIgnoreCase)).ToList();
		List<AnimDetailEntry> removedAnims = customSkinsState.AnimDetails.Where((AnimDetailEntry a) => string.Equals(a.InternalName, internalName, StringComparison.OrdinalIgnoreCase)).ToList();
		Dictionary<string, byte[]> customFilesBackup = SnapshotDir(CustomCacheDir(internalName));
		Dictionary<string, byte[]> animFilesBackup = SnapshotDir(AnimCacheDir(internalName));
		bool removed = false;
		await MutateCustomsAsync((CustomSkinsState s) =>
		{
			int num = s.Customs.Count + s.AnimDetails.Count;
			s.Customs.RemoveAll((CustomSkinEntry c) => string.Equals(c.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			s.AnimDetails.RemoveAll((AnimDetailEntry a) => string.Equals(a.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			removed = s.Customs.Count + s.AnimDetails.Count != num;
		});
		try
		{
			string path = CustomCacheDir(internalName);
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch
		{
		}
		try
		{
			string path2 = AnimCacheDir(internalName);
			if (Directory.Exists(path2))
			{
				Directory.Delete(path2, recursive: true);
			}
		}
		catch
		{
		}
		if (!removed)
		{
			return null;
		}
		return new DroppedCustom(async () =>
		{
			RestoreDir(CustomCacheDir(internalName), customFilesBackup);
			RestoreDir(AnimCacheDir(internalName), animFilesBackup);
			await MutateCustomsAsync((CustomSkinsState s) =>
			{
				s.Customs.AddRange(removedCustoms);
				s.AnimDetails.AddRange(removedAnims);
			});
		});
	}

	private static Dictionary<string, byte[]> SnapshotDir(string dir)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (!Directory.Exists(dir))
		{
			return dictionary;
		}
		foreach (string item in Directory.EnumerateFiles(dir))
		{
			try
			{
				dictionary[Path.GetFileName(item)] = File.ReadAllBytes(item);
			}
			catch (Exception)
			{
			}
		}
		return dictionary;
	}

	private static void RestoreDir(string dir, Dictionary<string, byte[]> files)
	{
		if (files.Count == 0)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(dir);
			foreach (var (path, bytes) in files)
			{
				File.WriteAllBytes(Path.Combine(dir, path), bytes);
			}
		}
		catch (Exception)
		{
		}
	}

	public async Task ForgetCustomAsync(string internalName)
	{
		if (string.IsNullOrWhiteSpace(internalName))
		{
			return;
		}
		await MutateCustomsAsync((CustomSkinsState s) =>
		{
			s.Customs.RemoveAll((CustomSkinEntry c) => string.Equals(c.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			s.AnimDetails.RemoveAll((AnimDetailEntry a) => string.Equals(a.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
		});
		try
		{
			string path = CustomCacheDir(internalName);
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch
		{
		}
		try
		{
			string path2 = AnimCacheDir(internalName);
			if (Directory.Exists(path2))
			{
				Directory.Delete(path2, recursive: true);
			}
		}
		catch
		{
		}
	}

	public async Task<CustomSkinAppliedDto?> GetCustomSkinAsync()
	{
		CustomSkinEntry customSkinEntry = (await LoadCustomsAsync()).Customs.FirstOrDefault();
		return ((object)customSkinEntry == null) ? null : new CustomSkinAppliedDto(customSkinEntry.InternalName, customSkinEntry.DisplayName, customSkinEntry.PackId);
	}

	public async Task SetCustomSkinAsync(string internalName, string displayName, string packId)
	{
		if (string.IsNullOrWhiteSpace(internalName))
		{
			return;
		}
		await MutateCustomsAsync((CustomSkinsState s) =>
		{
			s.Customs.RemoveAll((CustomSkinEntry c) => string.Equals(c.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
			s.Customs.Add(new CustomSkinEntry(internalName, string.IsNullOrWhiteSpace(displayName) ? internalName : displayName, packId ?? string.Empty));
		});
	}

	public async Task<InjectResultDto> RemoveCustomSkinAsync(ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		using (await UpdateRpfMutex.AcquireAsync("gunskin-remove-all", ct))
		{
			await _customsLock.WaitAsync(ct);
			List<CustomSkinEntry> entries;
			try
			{
				entries = new List<CustomSkinEntry>((await ReadCustomsUnlocked()).Customs);
			}
			finally
			{
				_customsLock.Release();
			}
			await MutateCustomsAsync((CustomSkinsState s) =>
			{
				s.Customs.Clear();
			});
			foreach (CustomSkinEntry item in entries)
			{
				try
				{
					string path = CustomCacheDir(item.InternalName);
					if (Directory.Exists(path))
					{
						Directory.Delete(path, recursive: true);
					}
				}
				catch
				{
				}
			}
			return await RebuildAsync(emit, ct);
		}
	}

	public async Task<VerifyReport> VerifyAsync()
	{
		SelectedGunsState state = await LoadStateAsync();
		string text = await _resolveGtaPath();
		string targetDlc = (string.IsNullOrEmpty(text) ? null : Path.Combine(text, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf"));
		if (state.Guns.Count == 0)
		{
			return new VerifyReport(Ok: true, 0, targetDlc != null && File.Exists(targetDlc), RpfPresentInDlc: false, null, null, Loc.T("verify.noSelectedGuns"));
		}
		if (targetDlc == null || !File.Exists(targetDlc))
		{
			return new VerifyReport(Ok: false, state.Guns.Count, TargetDlcExists: false, RpfPresentInDlc: false, state.LastInjectedSha256, null, Loc.T("verify.targetDlcMissingButGunsSelected"));
		}
		InstalledGunpackState installedGunpackState = await ReadInstalledGunpackStateAsync();
		if (!string.IsNullOrWhiteSpace(installedGunpackState?.ActiveGunpackId))
		{
			return new VerifyReport(Ok: true, state.Guns.Count, TargetDlcExists: true, RpfPresentInDlc: false, null, null, Loc.T("verify.activePackGunsMerged", ("pack", installedGunpackState.ActiveGunpackName ?? installedGunpackState.ActiveGunpackId)));
		}
		if (!TargetDlcEditor.RpfExistsInsideTarget(targetDlc, "miami_weapon.rpf") && !TargetDlcEditor.RpfExistsInsideTarget(targetDlc, "miami_guns_selected.rpf"))
		{
			return new VerifyReport(Ok: false, state.Guns.Count, TargetDlcExists: true, RpfPresentInDlc: false, state.LastInjectedSha256, null, Loc.T("verify.selectedRpfMissingInsideDlc"));
		}
		string text2 = TargetDlcEditor.ComputeEmbeddedRpfSha256(targetDlc, "miami_weapon.rpf") ?? TargetDlcEditor.ComputeEmbeddedRpfSha256(targetDlc, "miami_guns_selected.rpf");
		bool flag = string.Equals(text2, state.LastInjectedSha256, StringComparison.OrdinalIgnoreCase);
		return new VerifyReport(flag, state.Guns.Count, TargetDlcExists: true, RpfPresentInDlc: true, state.LastInjectedSha256, text2, flag ? Loc.T("verify.integrityOk", ("count", state.Guns.Count), ("sha", text2?.Substring(0, 8) ?? "-")) : Loc.T("verify.shaMismatch"));
	}

	public async Task<InjectResultDto> UninstallAllAsync(ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		emit("starting", 0, null, null);
		await MutateStateAsync((SelectedGunsState state) =>
		{
			state.Guns.Clear();
		});
		return await RebuildAsync(emit, ct);
	}

	private async Task MutateStateAsync(Action<SelectedGunsState> mutate)
	{
		await _stateLock.WaitAsync();
		try
		{
			SelectedGunsState selectedGunsState = await ReadAsync();
			mutate(selectedGunsState);
			await WriteAsync(selectedGunsState);
		}
		finally
		{
			_stateLock.Release();
		}
	}

	private async Task<SelectedGunsState> LoadStateAsync()
	{
		await _stateLock.WaitAsync();
		try
		{
			return await ReadAsync();
		}
		finally
		{
			_stateLock.Release();
		}
	}

	private async Task<SelectedGunsState> ReadAsync()
	{
		if (!File.Exists(_stateFilePath))
		{
			return new SelectedGunsState();
		}
		try
		{
			return (await Task.Run(() => AtomicFile.ReadJson<SelectedGunsState>(_stateFilePath, Json))) ?? new SelectedGunsState();
		}
		catch (Exception)
		{
			return new SelectedGunsState();
		}
	}

	private async Task WriteAsync(SelectedGunsState state)
	{
		await Task.Run(() =>
		{
			AtomicFile.WriteJson(_stateFilePath, state, Json);
		});
	}

	private static InjectResultDto Fail(string message, ISelectedGunsInstaller.EmitProgress emit)
	{
		emit("error", 0, message, null);
		return new InjectResultDto(Success: false, message, null);
	}

	private static void ShrinkOversizedResources(Dictionary<string, byte[]> files, ISelectedGunsInstaller.EmitProgress emit, GunsmithShadow.PrepareTicket? shadow = null)
	{
		List<string> list = (from kv in files
			where OversizedResourceShrinker.IsShrinkable(kv.Key) && OversizedResourceShrinker.PayloadSizeFromHeader(kv.Value) > 100663296
			select kv.Key).ToList();
		if (list.Count == 0)
		{
			return;
		}
		emit("extracting", 50, null, Loc.T("install.shrinkingOversizedGunTextures", ("count", list.Count.ToString())));
		foreach (string item in list)
		{
			OversizedResourceShrinker.Outcome outcome = OversizedResourceShrinker.ShrinkIfNeeded(item, files[item], 100663296L);
			GunsmithShadow.NotePrepareShrink(shadow, item, outcome);
			foreach (string step in outcome.Steps)
			{
				SessionLog.Info("selguns.shrink", step);
			}
			if (outcome.Changed)
			{
				files[item] = outcome.Bytes;
				SessionLog.Info("selguns.shrink", $"{item}: {RpfIntegrityProbe.Mb(outcome.BeforeBytes)} -> {RpfIntegrityProbe.Mb(outcome.AfterBytes)} по флагам, файл {outcome.Bytes.Length:N0} B");
			}
			else
			{
				SessionLog.Warn("selguns.shrink", item + ": " + RpfIntegrityProbe.Mb(outcome.BeforeBytes) + " по флагам, ужать не вышло - пойдёт как есть");
			}
		}
	}

	private static void ScaleGunModels(Dictionary<string, byte[]> files, ISelectedGunsInstaller.EmitProgress emit, int percent, GunScaleSettings.Snapshot? settings = null, GunsmithShadow.PrepareTicket? shadow = null)
	{
		GunScaleSettings.Snapshot s = settings ?? GunScaleSettings.Get();
		if (s.IsStandard)
		{
			return;
		}
		List<(string, byte[], float)> list = (from kv in files
			where kv.Key.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)
			select (Name: kv.Key, Bytes: kv.Value, Scale: WeaponModelScaler.ScaleFor(kv.Key, s.PackScale, s.PerGun)) into j
			where WeaponModelScaler.IsMeaningful(j.Scale)
			select j).ToList();
		if (list.Count == 0)
		{
			return;
		}
		emit("extracting", percent, null, Loc.T("install.scalingGunModels", ("count", list.Count.ToString())));
		Stopwatch stopwatch = Stopwatch.StartNew();
		ConcurrentDictionary<string, WeaponModelScaler.Outcome> results = new ConcurrentDictionary<string, WeaponModelScaler.Outcome>(StringComparer.OrdinalIgnoreCase);
		Parallel.ForEach(list, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2)
		}, ((string Name, byte[] Bytes, float Scale) j) =>
		{
			results[j.Name] = WeaponModelScaler.ScaleYdr(j.Name, j.Bytes, j.Scale);
		});
		int num = 0;
		foreach (var item in list)
		{
			WeaponModelScaler.Outcome outcome = results[item.Item1];
			GunsmithShadow.NotePrepareScale(shadow, item.Item1, outcome.Changed);
			if (outcome.Changed)
			{
				files[item.Item1] = outcome.Bytes;
				num++;
				continue;
			}
			string note = outcome.Note;
			if (note != null && !(note == "нет геометрии"))
			{
				SessionLog.Warn("selguns.scale", item.Item1 + ": не уменьшилась (" + outcome.Note + ") - пойдёт обычного размера");
			}
		}
		SessionLog.Info("selguns.scale", $"размер оружия: общий {s.PackScale:0.##}, своих у стволов {s.PerGun.Count}; уменьшено моделей {num} из {list.Count} за {stopwatch.ElapsedMilliseconds} мс");
	}

	private static InjectResultDto? AuditSelectedBytes(byte[] selectedBytes, ISelectedGunsInstaller.EmitProgress emit)
	{
		RpfIntegrityProbe.Verdict verdict = RpfIntegrityProbe.CheckBytes(selectedBytes, "miami_guns_selected.rpf");
		SessionLog.Info("selguns.rebuild", $"{"miami_guns_selected.rpf"}: {selectedBytes.LongLength:N0} B - {RpfIntegrityProbe.Describe(verdict)}");
		if (selectedBytes.LongLength > 104857600)
		{
			SessionLog.Warn("selguns.rebuild", "miami_guns_selected.rpf целиком " + RpfIntegrityProbe.Mb(selectedBytes.LongLength) + " - больше потолка клиента на запись (100 МБ); если игра откажет на самом архиве, выбор надо делить");
		}
		if (verdict.Ok)
		{
			return null;
		}
		return Fail(Loc.T("error.selectedRpfRejectedByGame", ("why", verdict.Reason)), emit);
	}

	private async Task<string?> EnsureEmptyTemplateCachedAsync(ISelectedGunsInstaller.EmitProgress emit, CancellationToken ct)
	{
		string text = Path.Combine(WorkDirDefaults.ResultBaseDir, "backup");
		Directory.CreateDirectory(text);
		string cachePath = Path.Combine(text, "miami_empty.rpf");
		if (File.Exists(cachePath))
		{
			if (IsWellFormedRpf(cachePath))
			{
				return cachePath;
			}
			try
			{
				File.Delete(cachePath);
			}
			catch
			{
			}
		}
		string text2 = ((await _adminConfig.GetAsync()).R2PublicUrl ?? string.Empty).TrimEnd('/');
		if (string.IsNullOrEmpty(text2))
		{
			return LocalEmptyTemplateOrNull();
		}
		string url = text2 + "/gta_versions/1.0.3751.0/miami_empty.rpf";
		string text3 = await MirrorSelector.RewriteUrlAsync(url, ct);
		string.Equals(url, text3, StringComparison.OrdinalIgnoreCase);
		emit("downloading_empty_template", 2, null, Loc.T("install.downloadingEmptyTemplate"));
		string partPath = cachePath + ".part";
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
		try
		{
			using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromMinutes(2.0));
			using HttpResponseMessage resp = await http.GetAsync(text3, HttpCompletionOption.ResponseHeadersRead, ct);
			resp.EnsureSuccessStatusCode();
			long? expectedLen = resp.Content.Headers.ContentLength;
			long written;
			await using (Stream src = await resp.Content.ReadAsStreamAsync(ct))
			{
				await using FileStream dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None);
				await src.CopyToAsync(dst, ct);
				written = dst.Length;
			}
			if (expectedLen.HasValue && written != expectedLen.Value)
			{
				throw new InvalidOperationException(Loc.T("error.selectedGuns.emptyRpfTruncated", ("written", written), ("value", expectedLen.Value)));
			}
			if (!IsWellFormedRpf(partPath))
			{
				throw new InvalidOperationException(Loc.T("error.selectedGuns.emptyRpfCorrupt", ("written", written)));
			}
			if (File.Exists(cachePath))
			{
				try
				{
					File.Delete(cachePath);
				}
				catch
				{
				}
			}
			File.Move(partPath, cachePath);
			return cachePath;
		}
		catch (Exception)
		{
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
			return LocalEmptyTemplateOrNull();
		}
	}

	private static bool IsWellFormedRpf(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length < 2048)
			{
				return false;
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			Span<byte> span = stackalloc byte[4];
			return fileStream.Read(span) == 4 && BitConverter.ToUInt32(span) == 1380992567;
		}
		catch
		{
			return false;
		}
	}

	private static string? LocalEmptyTemplateOrNull()
	{
		string text = WalkUpForFile("templates\\miami_empty.rpf") ?? WalkUpForFile("MiamiGraphics.Core\\templates\\miami_empty.rpf");
		if (text != null && File.Exists(text) && new FileInfo(text).Length > 0)
		{
			return text;
		}
		return null;
	}

	private static string? WalkUpForFile(string rel)
	{
		string text = AppContext.BaseDirectory;
		for (int i = 0; i < 8; i++)
		{
			if (string.IsNullOrEmpty(text))
			{
				break;
			}
			string text2 = Path.Combine(text, rel);
			if (File.Exists(text2))
			{
				return text2;
			}
			text = Path.GetDirectoryName(text);
		}
		return null;
	}

	private static string? WalkUpForDirectory(string rel)
	{
		string text = AppContext.BaseDirectory;
		for (int i = 0; i < 8; i++)
		{
			if (string.IsNullOrEmpty(text))
			{
				break;
			}
			string text2 = Path.Combine(text, rel);
			if (Directory.Exists(text2))
			{
				return text2;
			}
			text = Path.GetDirectoryName(text);
		}
		return null;
	}

	private static string ComputeFileSha256(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: false);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}

	private static void _markUnused()
	{
		_ = new Func<string, string>(ComputeFileSha256);
	}

	private async Task<bool> TrySeedTemplateFromR2Async(string destPath, CancellationToken ct)
	{
		if (_supabase == null)
		{
			return false;
		}
		try
		{
			TemplateRow templateRow = (await _supabase.SelectAsync<TemplateRow>("gta_versions", "select=guns_rpf_url,guns_rpf_sha256,guns_rpf_size&guns_rpf_url=not.is.null&limit=1", ct)).FirstOrDefault();
			string text = templateRow?.GunsRpfUrl;
			if (string.IsNullOrWhiteSpace(text))
			{
				return false;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(destPath));
			string partPath = destPath + ".part";
			long expectedSize = (templateRow?.GunsRpfSize).GetValueOrDefault();
			string expectedSha = templateRow?.GunsRpfSha256;
			List<string> candidates = await BuildSeedCandidatesAsync(text, ct);
			using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromMinutes(20.0));
			for (int ci = 0; ci < candidates.Count; ci++)
			{
				string requestUri = candidates[ci];
				try
				{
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
					using CancellationTokenSource headerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
					headerCts.CancelAfter(TimeSpan.FromSeconds(90.0));
					using (HttpResponseMessage resp = await http.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, headerCts.Token))
					{
						resp.EnsureSuccessStatusCode();
						await using Stream src = await resp.Content.ReadAsStreamAsync(ct);
						await using FileStream dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true);
						await GuardedDownload.CopyAsync(src, dst, null, ct, ci < candidates.Count - 1, expectedSize);
					}
					if (expectedSize > 0 && new FileInfo(partPath).Length != expectedSize)
					{
						throw new IOException($"size {new FileInfo(partPath).Length} != expected {expectedSize}");
					}
					if (!string.IsNullOrEmpty(expectedSha))
					{
						string text2 = await Task.Run(() => ComputeFileSha256(partPath), ct);
						if (!string.Equals(text2, expectedSha, StringComparison.OrdinalIgnoreCase))
						{
							throw new InvalidOperationException("SHA mismatch (got " + text2.Substring(0, Math.Min(16, text2.Length)) + "…)");
						}
					}
					try
					{
						if (File.Exists(destPath))
						{
							File.Delete(destPath);
						}
					}
					catch
					{
					}
					File.Move(partPath, destPath);
					return true;
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested)
				{
					throw;
				}
				catch (Exception)
				{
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
				}
			}
			return false;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static async Task<List<string>> BuildSeedCandidatesAsync(string url, CancellationToken ct)
	{
		List<string> list = new List<string>();
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri))
		{
			list.Add(url);
			return list;
		}
		HashSet<string> ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "miamigraphicsstorage.uk", "cdn.miamigraphicsstorage.uk", "ru.miamigraphicsstorage.uk", "pub-f3641b214c164277964c1e92c826b19b.r2.dev" };
		if (!ours.Contains(uri.Host))
		{
			list.Add(url);
			return list;
		}
		try
		{
			if (Uri.TryCreate(await MirrorSelector.RewriteUrlAsync(url, ct), UriKind.Absolute, out Uri result) && ours.Contains(result.Host))
			{
				Add(result.Host);
			}
		}
		catch
		{
		}
		string[] array = new string[4] { "cdn.miamigraphicsstorage.uk", "miamigraphicsstorage.uk", "pub-f3641b214c164277964c1e92c826b19b.r2.dev", "ru.miamigraphicsstorage.uk" };
		for (int i = 0; i < array.Length; i++)
		{
			Add(array[i]);
		}
		return list;
		void Add(string host)
		{
			string u = new UriBuilder(uri)
			{
				Scheme = "https",
				Host = host,
				Port = -1
			}.Uri.ToString();
			if (!list.Any((string x) => string.Equals(x, u, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(u);
			}
		}
	}
}
