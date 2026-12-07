using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IAppBridge
{
	Task<SystemInfoDto> GetSystemInfoAsync();

	Task<string> GetAppVersionAsync();

	Task<List<bool>> AssetCacheContainsAsync(List<string> urls);

	Task<int> AssetCachePrewarmAsync(List<string> urls);

	Task<List<string>> GunpackAllGunPreviewUrlsAsync();

	Task SignOutAsync();

	Task<AppSettingsDto> GetAppSettingsAsync();

	Task SaveAppSettingsAsync(AppSettingsDto settings);

	Task SetUiLanguageAsync(string lang);

	Task WindowMinimizeAsync();

	Task WindowMaximizeAsync();

	Task WindowCloseAsync();

	Task WindowStartDragAsync();

	Task WindowSetFullscreenAsync(bool on);

	Task<string?> OpenFolderDialogAsync();

	Task OpenLogsFolderAsync();

	Task<SupportLogsDto> SupportLogsCollectAsync();

	Task<CacheSettingsDto> CacheSettingsGetAsync();

	Task<CacheSettingsDto> CacheSettingsSetAsync(bool enabled, string? rootOverride);

	Task<CacheSettingsDto> CacheLimitSetAsync(long limitBytes);

	Task<DataMoveResultDto> DataRootMoveAsync(string targetDir);

	Task DataRootMoveCancelAsync();

	Task<CacheCleanupResultDto> CacheCleanupNowAsync();

	Task<bool> ValidateGtaPathAsync(string path);

	Task<GtaPathInfoDto> GetGtaPathInfoAsync();

	Task<bool> SetGtaPathOverrideAsync(string path);

	Task<bool> ClearGtaPathOverrideAsync();

	Task<PlayServerInfoDto> GetPlayServerAsync();

	Task<InjectResultDto> SetPlayServerAsync(string? server, bool relocate = true);

	Task<List<GunpackBatchEntryDto>> ScanGunpackBatchFolderAsync(string parentPath);

	Task<AuthResultDto> AuthenticateUserAsync(string login, string password, string? totp);

	Task RegisterRequestAsync(string email, string username, string password);

	Task<AuthResultDto> RegisterConfirmAsync(string email, string code);

	Task<bool> RegisterCodesRequiredAsync();

	Task<string> InstallerPromoAsync();

	Task<PromoCheckDto> CheckPromoAsync(string code);

	Task<bool> AttachReferralAsync(string code);

	Task<bool?> DiscordInviteSeenAsync();

	Task<bool> DiscordInviteMarkSeenAsync();

	Task<JsonNode?> ModmakersListAsync(string? q);

	Task<JsonNode?> ModmakerDetailAsync(string code);

	Task<JsonNode?> ModmakerFollowAsync(string code, bool on);

	Task<JsonNode?> ModmakerFeedAsync(bool notify);

	Task<JsonNode?> ModmakerMapAsync();

	Task<JsonNode?> ModmakerCanEditAsync(string code);

	Task<BetaGateDto> BetaCodeCheckAsync(string code);

	Task<BetaGateDto> BetaRedeemAsync(string code);

	Task<BetaGateDto> BetaCheckAsync();

	Task<string> GetBuildChannelAsync();

	Task<GameOwnerDto> GetGameOwnerAsync();

	Task<bool> OpenOtherBranchAsync();

	Task<int> UserBuildsCopyFromOtherBranchAsync(string authorUserId);

	Task<TesterGateDto> TesterGateCheckAsync();

	Task<TesterGateDto> TesterRedeemAsync(string code);

	Task<string> SessionCheckAsync();

	Task<bool> BetaEnabledAsync();

	Task<List<string>> AnnouncementsActiveAsync();

	Task<bool> ActivityLogAsync(string eventType, string detail);

	Task<bool> ActivityLogAsync(string eventType, string detail, string? itemId);

	Task<string> PatronRequestSubmitAsync(string discord, string? variant);

	Task<PatronStatusDto> PatronStatusAsync();

	Task<JsonElement> RecGetAsync(string surface, string? ctx, string[]? exclude, int limit);

	Task<bool> RecLogAsync(JsonElement payload);

	Task<JsonElement> RecPrefsSetAsync(bool? personalized, string? server);

	Task<ServerStatusDto> GetServerStatusAsync();

	Task<AppUpdateInfoDto> AppUpdateCheckAsync();

	Task<AppUpdateInstallResultDto> AppUpdateInstallAsync(string version);

	Task RequestPasswordResetAsync(string email);

	Task ConsumePasswordResetAsync(string code, string newPassword);

	Task<UserProfileDto?> GetUserProfileAsync(string userId);

	Task<UserProfileDto> UpdateUserProfileAsync(string userId, string username, string? avatarUrl);

	Task ChangePasswordRequestAsync(string userId, string oldPassword, string newPassword);

	Task ChangePasswordConfirmAsync(string userId, string code);

	Task ChangeEmailRequestAsync(string userId, string currentPassword, string newEmail);

	Task<UserProfileDto> ChangeEmailConfirmAsync(string userId, string code);

	Task<string> UploadAvatarAsync(string userId, string localPath);

	Task<List<InstallHistoryEntryDto>> InstallHistoryListAsync(string userId);

	Task<InstallHistoryEntryDto> InstallRecordAsync(string userId, string reduxId, string name, string author, string? previewUrl);

	Task<BackupStatusDto> BackupGetStatusAsync();

	Task<BackupResultDto> BackupRunFullAsync();

	Task<bool> BackupCancelAsync();

	Task<bool> BackupRestoreCleanAsync();

	Task<bool> BackupRestoreSnapshotAsync();

	Task<RollbackReturnPrepareDto> RollbackReturnPrepareAsync(string kind, string[]? parts);

	Task<RollbackReturnInfoDto?> RollbackReturnCommitAsync();

	Task<RollbackReturnInfoDto?> RollbackReturnInfoAsync();

	Task<RollbackReturnApplyDto> RollbackReturnApplyAsync(bool force);

	Task<bool> RollbackReturnDiscardAsync();

	Task<int> KillProcessesByPidAsync(int[] pids);

	Task FactoryResetAndRestartAsync();

	Task LauncherUninstallAsync();

	Task<string?> OpenFileDialogAsync(string? filterDescription, string? filterPattern);

	Task<string?> PickLocalReticleAsync();

	Task<string?> PickLocalArmorAsync();

	Task<string[]> OpenFileDialogMultiAsync(string? filterDescription, string? filterPattern);

	Task<string?> SaveImageFileAsync(string suggestedName, string base64);

	Task<string?> SaveReduxTransferAsync(string suggestedName, string content, string extension);

	Task<List<ReduxVersionDto>> ReduxVersionsAsync(string reduxId);

	Task<List<FeaturedPickDto>> FeaturedPicksListAsync();

	Task<List<ReduxReviewDto>> ReduxReviewsListAsync(string reduxId);

	Task<ReduxReviewDto> ReduxReviewSubmitAsync(string reduxId, string userId, string username, string role, string? avatarUrl, int rating, string body);

	Task<Dictionary<string, object>> ReduxRatingsAggregateAsync();

	Task<bool> ReduxReviewDeleteAsync(string reviewId, string userId, string role);

	Task<List<BigMapReviewDto>> BigMapReviewsListAsync(string mapId);

	Task<BigMapReviewDto> BigMapReviewSubmitAsync(string mapId, string userId, string username, string role, string? avatarUrl, int rating, string body);

	Task<Dictionary<string, object>> BigMapRatingsAggregateAsync();

	Task<bool> BigMapReviewDeleteAsync(string reviewId, string userId, string role);

	Task<List<UserBuildReviewDto>> UserBuildReviewsListAsync(string buildId);

	Task<UserBuildReviewDto> UserBuildReviewSubmitAsync(string buildId, string userId, string username, string role, string? avatarUrl, int rating, string body);

	Task<bool> UserBuildReviewDeleteAsync(string reviewId, string userId, string role);

	Task<List<ReduxItemDto>> ReduxListAsync(string? search, string? server);

	Task<List<string>> ReduxFavoriteListAsync(string userId);

	Task ReduxFavoriteAddAsync(string userId, string reduxId);

	Task ReduxFavoriteRemoveAsync(string userId, string reduxId);

	Task<List<string>> ItemFavoritesListAsync(string userId, string itemType);

	Task ItemFavoriteAddAsync(string userId, string itemType, string itemId);

	Task ItemFavoriteRemoveAsync(string userId, string itemType, string itemId);

	Task<long> ReduxIncrementDownloadsAsync(string reduxId);

	Task<InjectResultDto> ReduxInstallAsync(string reduxId, Guid? versionId);

	Task<InjectResultDto> ReduxInstallForceCleanAsync(string reduxId, Guid? versionId);

	Task<InjectResultDto> ReduxInstallPreserveAsync(string reduxId, Guid? versionId);

	Task ReduxInstallCancelAsync();

	Task ReduxDeferMinimapReapplyOnceAsync();

	Task<bool> InstallCancelAsync(string progressId);

	Task<InjectResultDto> ArmorInstallStandaloneAsync(string reduxId, Guid? versionId);

	Task<InjectResultDto> ArmorInstallStandaloneAsync(string reduxId, Guid? versionId, bool force);

	Task<InjectResultDto> ArmorInstallStandaloneAsync(string reduxId, Guid? versionId, bool force, bool confirmWipe);

	Task<DlcArmorInspectionResultDto> InspectDlcRpfArmorAsync(string dlcRpfPath);

	Task<bool> InspectDlcRpfArmorCancelAsync();

	Task<DlcArmorImportResultDto> ImportDlcRpfArmorAsync(DlcArmorImportRequestDto request);

	Task<string?> ReadLocalFileBase64Async(string absolutePath);

	Task<List<ArmorLibraryItemDto>> ArmorLibraryListAsync();

	Task<List<ArmorLibraryItemDto>> ArmorLibraryListAllAsync();

	Task<bool> ArmorLibrarySetVisibilityAsync(string armorLibraryId, bool visible);

	Task<bool> ArmorLibrarySetSupportedServersAsync(string armorLibraryId, List<string> servers);

	Task<bool> ArmorLibraryDeleteAsync(string armorLibraryId);

	Task<List<string>> ArmorLibraryRenderVariantsAsync(string armorLibraryId);

	Task<bool> ArmorLibrarySetPreviewAsync(string armorLibraryId, string previewUrl);

	Task<string?> ReduxArmorRenderPreviewAsync(string reduxId);

	Task<(int total, int rendered)> ReduxArmorBackfillPreviewsAsync();

	Task<List<string>> ReduxArmorRenderVariantsAsync(string reduxId);

	Task<List<string>> ReduxArmorVariantUrlsAsync(string reduxId);

	Task<bool> ReduxArmorSetPreviewAsync(string reduxId, string previewUrl);

	Task<InjectResultDto> ArmorLibraryInstallAsync(string armorLibraryId);

	Task<InjectResultDto> ArmorLibraryInstallAsync(string armorLibraryId, bool overlayMode);

	Task<InjectResultDto> ArmorLibraryInstallAsync(string armorLibraryId, bool overlayMode, bool force);

	Task<InjectResultDto> ArmorLibraryInstallAsync(string armorLibraryId, bool overlayMode, bool force, bool alreadyLocked, bool confirmWipe);

	Task<InjectResultDto> ReduxApplyArmorSwapAsync(string donorReduxId, Guid? donorVersionId);

	Task<InjectResultDto> ReduxClearArmorAsync();

	Task<CurrentArmorInfoDto?> GetCurrentArmorInfoAsync();

	Task<InjectResultDto> ReduxUninstallAsync();

	Task<InjectResultDto> ReduxUninstallForceCleanAsync();

	Task<InjectResultDto> ReduxUninstallPreserveAsync();

	Task<InjectResultDto> ReduxCustomizeApplyAsync(string reduxId, CustomizationDraftDto draft);

	Task<InjectResultDto> ReduxCustomizeApplyExplicitAsync(string reduxId, CustomizationDraftDto draft);

	Task<List<GtaVersionDto>> GtaVersionsListAsync();

	Task GtaVersionsUpsertAsync(GtaVersionDto version);

	Task GtaVersionsDeleteAsync(string exeVersion);

	Task<GtaVersionAutoFillDto> GtaVersionsAutoFillAsync(string cleanRpfPath);

	Task<GtaVersionDto> GtaVersionsUploadAsync(string cleanRpfPath, string exeVersion, string notes);

	Task<List<GunpackWhitelistEntryDto>> GunpackWhitelistListAsync();

	Task<List<GunpackDto>> GunpacksListAsync(string? search, string? status);

	Task<GunpackDto?> GunpackGetAsync(string id);

	Task<List<GunpackGunDto>> GunpackGunsAsync(string gunpackId);

	Task<List<GunpackFlatGunDto>> GunpackAllGunsAsync();

	Task<long> GunpackIncrementDownloadsAsync(string id);

	Task<List<CustomGunDto>> CustomGunsListAsync(string? search, string? sort, string? viewerUserId);

	Task<List<CustomGunDto>> CustomGunsMineAsync(string ownerUserId);

	Task<CustomGunLimitsDto> CustomGunLimitsAsync(string ownerUserId);

	Task CustomGunPatchAsync(string id, CustomGunPatchDto patch);

	Task CustomGunDeleteAsync(string id);

	Task CustomGunInstallAsync(string id);

	Task<CustomSkinAppliedDto[]> CustomSkinAppliedAsync();

	Task<InjectResultDto> CustomSkinRemoveAsync(string internalName);

	Task<WorkshopSessionDto> WorkshopOpenAsync(WorkshopOpenRequestDto req);

	Task<WorkshopReplaceResultDto> WorkshopReplaceTextureAsync(string draftId, string textureName, string pngBase64);

	Task WorkshopSaveDraftAsync(string draftId);

	Task WorkshopApplyToGameAsync(string draftId);

	Task<CustomGunDto> WorkshopPublishAsync(string draftId, WorkshopPublishMetaDto meta, string ownerUserId, string ownerName);

	Task<List<CustomGunDto>> CustomGunListPendingAsync();

	Task<CustomGunDto> CustomGunApproveAsync(string id, string reviewerUserId);

	Task<CustomGunDto> CustomGunRejectAsync(string id, string reviewerUserId, string reason);

	Task<List<CustomGunDto>> CustomGunAdminListAsync(string? status, string? search);

	Task<CustomGunDto> CustomGunAdminPatchAsync(string id, string? displayName, string? description, string? category);

	Task<CustomGunDto> CustomGunAdminDeleteAsync(string id, string? reason, bool hard);

	Task<WorkshopFlowLimitsDto> WorkshopFlowLimitsAsync();

	Task<List<UserGunpackDto>> UserGunpacksListAsync();

	Task UserGunpackInstallAsync(string id);

	Task UserGunpackDeleteAsync(string id);

	Task<string> CustomGunPreviewDownloadAsync(string url, string suggestedName);

	Task<List<GunpackVariantDto>> GunpackVariantsListAsync(string gunpackId);

	Task<InjectResultDto> GunpackInstallAllAsync(string gunpackId, Dictionary<string, string>? perGunResolutions = null, Guid? variantId = null);

	Task<InjectResultDto> GunpackInstallSelectedAsync(string gunpackId, List<Guid> gunIds);

	Task<bool> GunpackUninstallAsync();

	Task<List<GunpackInstallConflictDto>> GunpackCheckInstallConflictsAsync(string gunpackId);

	Task<GunpackInstalledStateDto> GunpackGetInstalledStateAsync();

	Task<bool> GunpackUninstallLayerAsync(string packId);

	Task<GunpackReleaseInfoDto> GunpackReleaseInfoAsync(string gunpackId);

	Task<GunpackVerifyReportDto> GunpackVerifyInstalledAsync();

	Task<bool> ReconcileInstallStateAsync();

	Task<List<SelectedGunDto>> SelectedGunsListAsync();

	Task<bool> SelectedGunsIsInstalledAsync(string internalName);

	Task<InjectResultDto> SelectedGunsInstallAsync(string gunpackId, string internalName);

	Task<InjectResultDto> SelectedGunsRemoveAsync(string internalName);

	Task<InjectResultDto> SelectedGunsRebuildAsync();

	Task<InjectResultDto> SelectedGunsUninstallAllAsync();

	Task<SelectedGunsVerifyReportDto> SelectedGunsVerifyAsync();

	GunAttachmentsStateDto GunAttachmentsGet();

	Task<GunAttachmentsSetResultDto> GunAttachmentsSetAsync(bool invisible);

	GunScaleStateDto GunScaleGet();

	Task<GunScaleSetResultDto> GunScaleSetAsync(string? internalName, float? scale);

	Task<GunpackAttachmentsCatalogDto> GunpackAttachmentsCatalogAsync();

	Task<GunpackAttachmentsLookDto?> GunpackAttachmentsLookAsync(string packId);

	Task<UserGunpackAttachmentsSetDto> UserGunpackSetAttachmentsAsync(string packId, bool hide);

	Task<WeaponDefaultsDto> WeaponDefaultsGetAsync(string internalName);

	Task<InjectResultDto> WeaponDefaultsSetAsync(string internalName, string bone, string? component, bool reset);

	Task<AmbientMixStatusDto> AmbientMixStatusAsync();

	Task<InjectResultDto> AmbientMixApplyAsync(Dictionary<string, int>? levels);

	Task<InjectResultDto> AmbientMixRemoveAsync();

	Task<AmbientPreviewDto> AmbientMixPreviewAsync(string channel, int index);

	Task<AmbientWavesDto> AmbientReplaceListAsync(string channel);

	Task<AmbientPreviewDto> AmbientReplacePreviewAsync(string key, bool mine);

	Task<AmbientReplaceSetDto> AmbientReplaceSetAsync(string channel, string key, string name, string wavBase64);

	Task<bool> AmbientReplaceClearAsync(string key);

	Task<InjectResultDto> AmbientReplaceApplyAsync();

	Task<SkyEditorStatusDto> SkyEditorStatusAsync();

	Task<string> SkyEditorBasePackAsync();

	Task<InjectResultDto> SkyEditorApplyAsync(string settingsJson);

	Task<InjectResultDto> SkyEditorResetAsync();

	Task<List<LibraryComponentDto>> LibraryListAsync(string? type);

	Task LibraryDeleteAsync(string id);

	Task<LibraryComponentDto> LibraryUploadComponentAsync(LibraryUploadDto payload);

	Task<LibraryComponentDto> LibraryPatchAsync(LibraryPatchDto payload);

	Task<JsonElement> InstallModAsync(string modId, string type, JsonElement payload, CancellationToken ct);

	Task<JsonElement> UninstallModAsync(string modId, CancellationToken ct);

	Task<JsonElement> CompareRpfAsync(string path, CancellationToken ct);

	Task<JsonElement[]> GetDownloadQueueAsync();

	Task ApplyColorizationAsync(string type, string hex);

	Task<JsonElement> ExtractComponentAsync(string modId, string component, CancellationToken ct);

	Task RollbackAsync(string operationId, CancellationToken ct);

	Task<JsonElement> VerifyRpfAsync(string path, CancellationToken ct);

	Task ApplySettingsXmlAsync(JsonElement parameters);

	Task<HntCodeDto> HntCodeExportAsync(string userId);

	Task<HntCodeDto> HntCodeExportAsync(string userId, bool includeRedux, bool includeGunpack, bool includeSelectedGuns, bool includeComponents = true, IReadOnlyList<string>? gunFilter = null);

	Task<HntCodeDto> HntCodePreviewAsync(string code);

	Task<HntImportResultDto> HntCodeApplyAsync(HntPayloadDto payload);

	Task<HntPayloadDto> HntCodeDraftAsync();

	Task<List<HntCodeDto>> HntCodeListMyAsync(string userId);

	Task<HntCodeDto> HntCodeDeleteAsync(string code, string userId);

	Task<List<UserBuildDto>> UserBuildsListAsync(string? search, string? authorUserId);

	Task<UserBuildDto?> UserBuildGetAsync(string id);

	Task<UserBuildDto?> UserBuildGetByHntCodeAsync(string hntCode);

	Task<UserBuildDto> UserBuildCreateAsync(UserBuildDto dto);

	Task UserBuildDeleteAsync(string id);

	Task<long> UserBuildIncrementDownloadsAsync(string id);

	Task<long> UserBuildIncrementViewsAsync(string id);

	Task<Dictionary<string, long>> DonorPickCountsAsync(string component);

	Task<long> DonorPickIncrementAsync(string donorReduxId, string component);

	Task<UserBuildDto> UserBuildSubmitAsync(UserBuildDto dto);

	Task<UserBuildDto> UserBuildUpdateAsync(string id, IReadOnlyDictionary<string, object?> patch);

	Task<string> UserBuildUploadSettingsXmlAsync(string buildId, string sourceXmlPath);

	Task<string> UserBuildUploadCoverAsync(string sourcePath);

	Task<CurrentMinimapInfoDto?> GetCurrentMinimapInfoAsync();

	Task<CustomizationDraftDto?> GetInstalledDraftAsync();

	Task<string> GetCurrentReduxIdAsync();

	Task<string> GetCurrentReduxVersionIdAsync();

	Task<InjectResultDto> ReduxApplyMinimapAsync(string source, string id);

	Task<InjectResultDto> ReduxApplyMinimapAsync(string source, string id, string? displayName);

	Task<InjectResultDto> TimecycleInstallAsync(string donorReduxId, string? displayName, string? donorVersionId = null);

	Task<CurrentMinimapInfoDto?> GetCurrentTimecycleInfoAsync();

	Task<InjectResultDto> TimecycleRestoreVanillaAsync();

	Task<InjectResultDto> FxInstallAsync(string kind, string donorReduxId, string? displayName, string? donorVersionId = null, bool tracersOnly = false, bool showOwnTracers = false);

	Task<CurrentMinimapInfoDto?> GetCurrentFxInfoAsync(string kind);

	Task<InjectResultDto> FxRestoreAsync(string kind);

	Task<InjectResultDto> FxMixInstallAsync(FxMixPickDto[] picks);

	Task<FxMixPickDto[]> GetFxMixPicksAsync();

	Task<Dictionary<string, List<string>>> ReduxShipsIndexAsync();

	Task<InjectResultDto> ArenaInstallAsync(string donorReduxId, string? displayName, string? donorVersionId = null);

	Task<CurrentMinimapInfoDto?> GetCurrentArenaInfoAsync();

	Task<InjectResultDto> ArenaRestoreAsync();

	Task<Dictionary<string, MappingInstalledDto>> MappingStateAsync();

	Task<InjectResultDto> MappingInstallReduxAsync(string loc, string reduxId, string? versionId, string pack, string? displayName);

	Task<InjectResultDto> MappingRemoveAsync(string loc);

	Task<InjectResultDto> MappingInstallVanillaAsync(string loc);

	Task<List<MappingWorkDto>> MappingWorksListAsync(string kind, string source);

	Task<MappingWorkDto?> MappingWorkGetAsync(string id);

	Task<MappingWorkResultDto> MappingWorkSaveAsync(string? id, string kind, string name, JsonElement recipe, string? coverBase64, bool publish);

	Task<bool> MappingDraftSaveAsync(string kind, JsonElement recipe);

	Task<JsonElement?> MappingDraftGetAsync(string kind);

	Task<bool> MappingDraftDeleteAsync(string kind);

	Task<List<string>> MappingDraftsListAsync();

	Task<MappingWorkResultDto> MappingWorkPublishAsync(string id, bool publish);

	Task<MappingWorkResultDto> MappingWorkDeleteAsync(string id);

	Task<List<MappingWorkDto>> ReduxWorksListAsync(string source);

	Task<ReduxWorkDto?> ReduxWorkGetAsync(string id);

	Task<MappingWorkResultDto> ReduxWorkSaveAsync(string? id, string name, string? description, string recipeJson, string? coverBase64, bool publish);

	Task<bool> ReduxWorkInstalledAsync(string id);

	Task<SvoyInstallResultDto> SvoyReduxInstallAsync(string recipeJson, string? optionsJson = null);

	Task<SvoyFinishResultDto> SvoyReduxFinishAsync(string? reportJson);

	Task<SvoyInstallResultDto> SvoyReduxPrecheckAsync(string recipeJson);

	Task<SvoyInstalledDto?> SvoyReduxInstalledAsync();

	Task<List<ReticleWorkDto>> ReticleWorksListAsync();

	Task<ReticleWorkResultDto> ReticleWorkSaveAsync(string? id, string name, ReticleSpecDto spec, string? sourceId, string? sourceAuthor);

	Task<ReticleWorkResultDto> ReticleWorkRenameAsync(string id, string name);

	Task<ReticleWorkResultDto> ReticleWorkDeleteAsync(string id);

	Task<ReticleWorkResultDto> ReticleWorkPublishAsync(string id);

	Task<List<ClimbSlotTemplateDto>> ClimbsTemplatesAsync();

	Task<List<ClimbPlaceDto>> ClimbsPlacesAsync();

	Task<ClimbsStateDto> ClimbsStateAsync();

	Task<List<ClimbScenePlaceDto>> ClimbsScenePlacesAsync();

	Task<ClimbSceneDto> ClimbsPlaceSceneAsync(string id);

	Task<List<ClimbScenePlaceDto>> CaptZonesScenePlacesAsync();

	Task<ClimbSceneDto> CaptZonesPlaceSceneAsync(string id);

	Task<ClimbsApplyResultDto> ClimbsApplyAsync(ClimbsApplyRequest req);

	Task<ClimbsApplyResultDto> ClimbsRemoveAsync();

	Task<List<ClimbWorkDto>> ClimbWorksListAsync();

	Task<ClimbWorkResultDto> ClimbWorkSaveAsync(string? id, string name, JsonElement design, string? sourceId, string? sourceAuthor);

	Task<ClimbWorkResultDto> ClimbWorkDeleteAsync(string id);

	Task<ClimbWorkResultDto> ClimbWorkPublishAsync(string id);

	Task<ClimbWorkResultDto> ClimbWorkUnpublishAsync(string id);

	Task<List<ClimbPlayerWorkDto>> ClimbPlayersListAsync();

	Task<JsonElement?> ClimbPlayerGetAsync(string id);

	Task<bool> ClimbPlayerInstalledAsync(string id);

	Task<ReticleWorkResultDto> ReticleWorkUnpublishAsync(string id);

	Task<List<ReticlePlayerWorkDto>> ReticlePlayersListAsync();

	Task<bool> ReticlePlayerInstalledAsync(string id);

	Task<List<PlayerWorkDto>> PlayerWorksListAsync(string kind);

	Task<PlayerWorkFullDto?> PlayerWorkGetAsync(string kind, string id);

	Task<PlayerWorkResultDto> PlayerWorkPublishAsync(string kind, string name, JsonElement recipe, string? source);

	Task<PlayerWorkResultDto> PlayerWorkUnpublishAsync(string kind);

	Task<PlayerWorkMineDto?> PlayerWorkMineAsync(string kind);

	Task<bool> PlayerWorkInstalledAsync(string id);

	Task<PlayerWorkResultDto> FxShareWorkPublishAsync(string kind, string docJson, string name, string? source);

	Task<FxShareTakeDto> FxShareWorkTakeAsync(string id);

	Task<List<GameFontOwnDto>> GameFontsOwnListAsync();

	Task<string?> GameFontsOwnDataAsync(string id);

	Task<PlayerWorkResultDto> FontWorkPublishAsync(string ownId, string name, string? previewImage);

	Task<object> FontPlayerTakeAsync(string id);

	Task<PlayerWorkResultDto> HitSoundWorkPublishAsync(string name);

	Task<PlayerWorkResultDto> AmbientWorkPublishAsync(string name);

	Task<InjectResultDto> AmbientWorkApplyAsync(string workJson);

	Task<string?> VegetationWorkCoverAsync(string id);

	Task<ReduxSoundPreviewDto> ReduxSoundPreviewAsync(string reduxId, string? weaponKey);

	Task<CatalogTrashResultDto> CatalogRemoveAsync(string kind, string id, string? reason);

	Task<List<CatalogTrashEntryDto>> CatalogTrashListAsync(string? scope, string? removedBy);

	Task<CatalogTrashResultDto> CatalogTrashRestoreAsync(long trashId);

	Task<CatalogTrashResultDto> CatalogCommunityRestoreAsync(string kind, string id);

	Task<CatalogTrashResultDto> CatalogTrashRestoreByAsync(string removedBy, DateTime? since);

	Task<List<string>> PreviewFlagsAsync();

	Task<List<PreviewFlagDto>> AdminPreviewFlagsListAsync();

	Task AdminPreviewFlagSetAsync(PreviewFlagDto flag);

	Task AdminPreviewFlagDeleteAsync(string prefix);

	Task<InjectResultDto> MappingWorkInstallAsync(string id, string? place = null);

	Task<MappingTextureDto> MappingTextureAsync(string loc, string tex, string? arch);

	Task<FlagsStateDto> FlagsStateAsync(bool refresh);

	Task<Dictionary<string, FlagSheetImgDto>> FlagsSheetsAsync(IReadOnlyList<string> ids, string size);

	Task<List<FlagEncodedDto>> FlagsEncodeAsync(IReadOnlyList<FlagEncodeItemDto> items, bool decode);

	Task<FlagsResultDto> FlagsInstallAsync(FlagsInstallRequestDto req);

	Task<FlagsResultDto> FlagsRemoveAsync();

	Task<List<FlagConflictDto>> FlagsConflictsAsync();

	Task<GasSignsStateDto> GasSignsStateAsync(bool refresh);

	Task<Dictionary<string, string>> GasSignsSheetsAsync(IReadOnlyList<string> ids);

	Task<GasSignsResultDto> GasSignsInstallAsync(GasSignsInstallRequestDto req);

	Task<GasSignsResultDto> GasSignsRemoveAsync();

	Task<InjectResultDto> TreesInstallAsync(string treeId, string? displayName);

	Task<CurrentMinimapInfoDto?> GetCurrentTreesInfoAsync();

	Task<InjectResultDto> TreesRestoreAsync();

	Task<InjectResultDto> RoadsInstallAsync(string roadId, string? displayName);

	Task<CurrentMinimapInfoDto?> GetCurrentRoadsInfoAsync();

	Task<InjectResultDto> RoadsRestoreAsync();

	Task<RoadsFixStatusDto> GetRoadsFixStatusAsync();

	Task<InjectResultDto> RoadsFixApplyAsync();

	Task<CustomRoadsStatusDto> CustomRoadsStatusAsync();

	Task<CustomRoadsInventoryDto> CustomRoadsInventoryAsync(string baseId);

	Task<CustomRoadsPreviewDto> CustomRoadsPreviewSheetsAsync(string baseId, int maxSize);

	Task<CustomRoadsImageDto> CustomRoadsStoreImageAsync(string dataUrl);

	Task<InjectResultDto> CustomRoadsInstallAsync(string lookJson, string? name, string? workId);

	Task<bool> CustomRoadsCancelAsync();

	Task<InjectResultDto> CustomRoadsRestoreAsync();

	Task<CurrentMinimapInfoDto?> GetCurrentCustomRoadsInfoAsync();

	Task<CustomRoadsImageDto?> CustomRoadsGetImageAsync(string id);

	Task<IReadOnlyList<CustomRoadsWorkDto>> CustomRoadsWorksListAsync();

	Task<CustomRoadsWorkDto> CustomRoadsWorkSaveAsync(string? id, string name, string lookJson, string? thumb);

	Task<bool> CustomRoadsWorkDeleteAsync(string id);

	Task<string> CustomRoadsWorkShareAsync(string userId, string id);

	Task<CustomRoadsWorkDto> CustomRoadsWorkImportAsync(string code);

	Task<CustomRoadsPlaceDto> CustomRoadsPlaceAsync(string baseId, string placeId);

	Task<bool> CustomRoadsPlacesWarmAsync(string baseId);

	Task<InjectResultDto> GraphicsModRestoreAsync(string modId);

	Task<GraphicsModInfoDto[]> GetInstalledGraphicsModsAsync();

	Task<MinimapLayoutDto> MinimapLayoutGetAsync();

	Task<InjectResultDto> MinimapLayoutApplyAsync(string ratio, string placement, bool transparent, double? scaleX = null, double? scaleY = null);

	Task<InjectResultDto> MinimapLayoutApplyCustomAsync(string ratio, double posX, double posY, bool transparent, double? scaleX = null, double? scaleY = null);

	Task<List<MinimapLayoutPresetDto>> MinimapLayoutPresetsAsync();

	Task<int?> MinimapGetSafezoneAsync();

	Task<MinimapScreenDto> MinimapGetScreenAsync();

	Task<InjectResultDto> MinimapApplyTweaksAsync(MinimapTweaksDto tweaks);

	Task<MinimapGpsInfoDto> MinimapGpsInfoAsync();

	Task<MinimapRangeStateDto> MinimapRangeGetAsync(string? reduxId = null, string? versionId = null);

	Task<RadarPreviewMapDto?> MinimapRadarPreviewGlbAsync(bool probeOnly, string? reduxId = null, string? versionId = null);

	Task<PauseMapZoomStateDto> PauseMapZoomGetAsync();

	Task<InjectResultDto> PauseMapZoomApplyAsync(double distance);

	Task<PauseMapPreviewDto?> PauseMapPreviewAsync(bool probeOnly);

	Task<string?> MinimapGpsIconPreviewAsync(string icon, string? pngPath);

	Task<MinimapGpsCompareDto> MinimapGpsRouteCompareAsync(bool keepClosed);

	Task<List<MarkerPresetDto>> MinimapMarkerPresetsAsync();

	Task<MarkerArtSetDto> MinimapMarkerArtAsync(MinimapMarkersDto? markers, string? baseKind = null);

	Task<MinimapHudShotDto?> MinimapLiveHudShotAsync();

	Task<MinimapBaseHudDto> MinimapBaseHudShotAsync(string kind, string id);

	Task<MinimapMarkersToolStatusDto> MinimapMarkersToolGetAsync(bool probe);

	Task<InjectResultDto> MinimapMarkersToolApplyAsync(MinimapMarkersToolDto? settings);

	Task<string?> MinimapWorldMarkPreviewAsync(bool ours);

	Task<List<MyMarkerPresetDto>> MinimapMarkerMineAsync();

	Task<MyMarkerPresetDto> MinimapMarkerSaveMineAsync(string name, MinimapMarkersDto markers, string? basePresetId, string? id);

	Task MinimapMarkerDeleteMineAsync(string id);

	Task<MinimapTweaksDto?> MinimapGetTweaksAsync();

	Task<MinimapSaveDto?> MinimapGetSaveAsync();

	Task<MinimapSaveDto> MinimapWriteSaveAsync(string name, MinimapTweaksDto tweaks);

	Task MinimapClearSaveAsync();

	Task<IReadOnlyList<MinimapWorkDto>> MinimapWorksListAsync();

	Task<MinimapWorkDto> MinimapWorkSaveAsync(string? id, string name, MinimapTweaksDto tweaks, MinimapWorkBaseDto? setBase = null);

	Task MinimapWorkDeleteAsync(string id);

	Task<string> MinimapWorkShareAsync(string userId, string id);

	Task<MinimapWorkDto> MinimapWorkImportAsync(string code);

	Task<ArenaStateDto> ArenaStateAsync(string? place = null);

	Task<ArenaStateDto> ArenaPrepareBaseAsync(string? place = null, string? ticket = null);

	void ArenaCancelPrepare(string ticket);

	Task<string> ArenaStoreImageAsync(string dataUrl);

	Task<string> ArenaStoreAtlasPartAsync(string token, int index, int count, string dataUrl);

	Task ArenaSaveDraftAsync(string recipeJson, string? place = null);

	Task<InjectResultDto> ArenaApplyAsync(string recipeJson, string? place = null);

	Task<InjectResultDto> ArenaRemoveAsync(string? place = null);

	Task<object> ArenaMajesticRejectsAsync();

	Task<InjectResultDto> ArenaProtectRejectsAsync(string place, IReadOnlyList<string> files);

	Task<BillboardsCatalogDto> BillboardsCatalogAsync();

	Task<BillboardsStateDto> BillboardsStateAsync();

	Task BillboardsSaveDraftAsync(string projectJson);

	Task<Dictionary<string, string?>> BillboardsTexturesAsync(List<BillboardTextureRequestDto> requests);

	Task<BillboardsApplyResultDto> BillboardsApplyAsync(string projectJson, string? workId = null, string? workName = null);

	Task<BillboardsApplyResultDto> BillboardsRemoveAsync();

	Task<VegetationStateDto> VegetationStateAsync();

	Task<VegetationIndexInfoDto> VegetationIndexAsync(bool rebuild);

	Task<VegetationSceneInfoDto> VegetationSceneAsync(string locationId);

	Task<Dictionary<string, string?>> VegetationSheetsAsync(List<VegetationSheetRequestDto> items, int size);

	Task<VegetationEstimateDto> VegetationEstimateAsync(string project);

	Task<InjectResultDto> VegetationApplyAsync(string project);

	Task VegetationCancelAsync();

	Task<InjectResultDto> VegetationRemoveAsync();

	Task<object> ClothingStatusAsync();

	Task<object> ClothingImportAsync(string[]? paths);

	Task<object> ClothingWorksAsync();

	Task<object> ClothingCreateWorkAsync(string targetJson, string? importId, int? itemIndex, string? letter, string? name, string? sourceJson = null, string? colourMapJson = null);

	Task<object> ClothingCreateComboAsync(string targetJson, string partsJson, string? name);

	Task<object> ClothingWorkSetColoursAsync(string workId, string colourMapJson);

	Task<object> ClothingWorkSetArmsAsync(string workId, bool noArms);

	Task<object> ClothingWorkSwapAsync(string workId, string colourMapJson, string? name);

	Task<object> ClothingWorkSetTextureAsync(string workId, string letter, string pngBase64);

	Task<object> ClothingWorkRenameAsync(string workId, string name);

	Task<object> ClothingPublishAsync(string workId);

	Task<object> ClothingCommunityInstallAsync(string id);

	Task<object> ClothingPresetInstallAsync(string id);

	Task<object> ClothingCommunityRemoveAsync(string id);

	Task<InjectResultDto> ClothingWorkDeleteAsync(string workId);

	Task<InjectResultDto> ClothingApplyAsync(string? workId, bool installed);

	Task<object> ClothingEditSaveAsync(string workId, string letter, string json, string basePng, string? paintGz, Dictionary<string, string>? images);

	Task<object> ClothingInstalledAsync();

	Task<InjectResultDto> ClothingRemoveAllAsync();

	Task<object> ClothingMajesticRejectsAsync();

	Task<object> ClothingHairSquashAsync();

	Task<InjectResultDto> ClothingHairSquashSetAsync(bool noSquash);

	Task<object> GameFontsStateAsync(bool light = false);

	Task<object> GameFontsInspectAsync(string path);

	Task<InjectResultDto> GameFontsInstallAsync(string requestJson);

	Task<InjectResultDto> GameFontsRestoreAsync();

	Task<object> OverlayWorksAsync();

	Task<object> OverlayCreateAsync(string itemId, string gender, string? name);

	Task<object> OverlaySetTextureAsync(string workId, string image);

	Task<object> OverlayRenameAsync(string workId, string name);

	Task<InjectResultDto> OverlayDeleteAsync(string workId);

	Task<InjectResultDto> OverlayApplyAsync(string? workId, bool installed);

	Task<object> OverlaySwapAsync(string itemId, string gender, string sourceId, string sourceGender, string? name, string? workId);

	Task<InjectResultDto> OverlayRemoveAllAsync(string? kind = null);

	Task<ArmorEdBodyResultDto> OverlayBodyAsync(string gender);

	Task<object> AnimWorksAsync();

	Task<object> AnimSaveAsync(string target, string source, string? name);

	Task<object> AnimRenameAsync(string workId, string name);

	Task<InjectResultDto> AnimDeleteAsync(string workId);

	Task<InjectResultDto> AnimApplyAsync(string? workId, bool installed);

	Task<InjectResultDto> AnimRemoveAllAsync();

	Task<object> AnimPreviewAsync(string key, string gender);

	Task VegetationDraftSaveAsync(string project);

	Task<List<VegetationWorkDto>> VegetationWorksListAsync();

	Task<VegetationWorkDto> VegetationWorkSaveAsync(string? id, string name, string project, string? coverBase64);

	Task<bool> VegetationWorkDeleteAsync(string id);

	Task<string> MinimapStoreLogoImageAsync(string dataUrl);

	Task<InjectResultDto> MinimapInstallFontAsync(string gfxPath, string? slot);

	Task<InjectResultDto> MinimapRestoreFontAsync();

	Task<MinimapFontStateDto> MinimapGetFontStateAsync();

	Task<MinimapFontOptionDto[]> MinimapGetFontOptionsAsync();

	Task<object> MinimapOwnFontAddAsync(string path);

	Task<object> MinimapOwnFontListAsync();

	Task<object> MapOwnFontListAsync();

	Task<string?> OtherGetArchiveFingerprintAsync();

	Task<string[]> GameProcessesRunningAsync();

	Task<GameCloseResultDto> GameProcessesCloseAsync();

	Task<HotSwapStatusDto> HotSwapGetStatusAsync();

	Task<InjectResultDto> HotSwapSetEnabledAsync(bool enabled, int? method = null);

	Task<InjectResultDto> HotSwapArmNowAsync();

	Task<InjectResultDto> HotSwapDisarmNowAsync();

	Task<InjectResultDto> HotSwapRebuildAsync();

	Task<HotSwapLogDto> HotSwapGetLogAsync(int tailKb = 64);

	Task<HotSwapLogDto> FeatureGetLogAsync(int tailKb = 64);

	Task<DownloadLogDto> DownloadGetLogAsync(int tailKb = 64);

	Task<string?> FileToDataUrlAsync(string path);

	Task<InjectResultDto> MinimapSetRangeRingsAsync(int[] radiiMeters);

	Task<int[]> MinimapGetRangeRingsAsync();

	Task<bool> MinimapDetectRingsAsync(bool quick = false);

	Task<InjectResultDto> MinimapRestoreVanillaAsync();

	Task ReduxDeferArmorReapplyOnceAsync();

	Task ReduxDeferFastJoinReapplyOnceAsync();

	Task<InjectResultDto> OtherSetZalazyAsync(bool enabled, string server);

	Task<ZalazyStateDto> OtherGetZalazyAsync();

	Task<InjectResultDto> OtherSetZapretkiAsync(bool enabled, string server);

	Task<ZalazyStateDto> OtherGetZapretkiAsync();

	Task<OverlayDetectDto> OtherDetectOverlaysAsync();

	Task<InjectResultDto> OtherRemoveForeignOverlayAsync(string kind, bool includeRedux = false);

	Task<InjectResultDto> OtherSetFastJoinAsync(bool enabled);

	Task<ReduxBundledFeaturesDto> ReduxBundledFeaturesAsync(string reduxId, string? versionId);

	Task<bool> OtherGetFastJoinAsync();

	Task<FastJoinStatusDto> OtherGetFastJoinStatusAsync();

	Task<InjectResultDto> OtherSetGreenZoneAsync(bool enabled, string? color = null, double? opacity = null, double? glow = null);

	Task<bool> OtherGetGreenZoneAsync();

	Task<ZoneLookDto> OtherGetGreenZoneLookAsync();

	Task<InjectResultDto> OtherSetMclAsync(bool enabled, string? variant = null);

	Task<bool> OtherGetMclAsync();

	Task<string?> OtherGetMclVariantAsync();

	Task<InjectResultDto> OtherSetGpsRoutesAsync(bool enabled);

	Task<GpsRoutesStateDto> OtherGetGpsRoutesAsync();

	Task<InjectResultDto> OtherRemoveForeignGpsRoutesAsync();

	Task<InjectResultDto> OtherSetCaptZonesAsync(bool enabled, string? variant);

	Task<CaptZonesStatusDto> OtherGetCaptZonesAsync();

	Task<InjectResultDto> OtherRemoveForeignCaptZonesAsync(bool includeRedux);

	Task<CaptZonesEditorDto> CaptZonesEditorGetAsync();

	Task<InjectResultDto> CaptZonesEditorApplyAsync(CaptZonesLookDto? look, string? variant);

	Task<WheelSmokeLookDto> WheelSmokeLookGetAsync();

	Task<InjectResultDto> WheelSmokeLookApplyAsync(WheelSmokeLookDto? look);

	Task<InjectResultDto> OtherSetMatkaZonesAsync(bool enabled, string? color = null, double? opacity = null, double? glow = null);

	Task<MatkaZonesStatusDto> OtherGetMatkaZonesAsync();

	Task<ScheduleStateDto> ScheduleGetAsync();

	Task<InjectResultDto> ScheduleApplyAsync(string workJson, string? sheetPngBase64);

	Task<InjectResultDto> ScheduleRemoveAsync();

	Task<List<ClimbScenePlaceDto>> ScheduleScenePlacesAsync();

	Task<ClimbSceneDto> SchedulePlaceSceneAsync(string id);

	Task<ScheduleSceneDto> ScheduleCustomSceneAsync(SchedulePlaceDto place);

	Task<ScheduleSceneDto> BillboardsPlaceSceneAsync(string boardId);

	Task<List<ClimbScenePlaceDto>> TimecyclePlacesAsync();

	Task<ScheduleSceneDto> TimecyclePlaceSceneAsync(string spotId);

	Task<IReadOnlyList<OtherTweakStatusDto>> OtherGetTweaksAsync();

	Task<InjectResultDto> OtherSetTweakAsync(string id, bool enabled, string? level = null);

	Task<InjectResultDto> OtherRemoveForeignTweakAsync(string id);

	Task<string?> OtherDayNightSkyAsync(string? knownHash);

	Task<ReduxMclInfoDto> ReduxMclInfoAsync();

	Task<InjectResultDto> ReduxMclChooseAsync(bool analog, bool off = false);

	Task<bool> ReduxMclPeekAsync(string reduxId, string? versionId);

	Task ReduxMclNextInstallAsync(string reduxId, bool analog, bool off = false);

	Task<InjectResultDto> OtherSetMiamiOptAsync(bool main, bool tex, bool? reduxOpt = null);

	Task<MiamiOptStatusDto> OtherGetMiamiOptAsync();

	Task OtherSetMiamiOptPrefsAsync(bool main, bool tex, bool? reduxOpt = null);

	Task<List<ReduxOptIndexItemDto>> OptReduxIndexAsync();

	Task<InjectResultDto> OptReduxInstallAsync(string reduxId, string versionId, string? displayName);

	Task<InjectResultDto> OptReduxRemoveAsync();

	Task<ReduxOptDonorDto?> OptReduxCurrentAsync();

	Task<InjectResultDto> OtherSetCarLogosAsync(bool enabled);

	Task<CarLogosStatusDto> OtherGetCarLogosAsync(bool quick = false);

	Task<InjectResultDto> OtherSetNoDirtAsync(bool enabled);

	Task<NoDirtStatusDto> OtherGetNoDirtAsync();

	Task<InjectResultDto> OtherSetProstrelAsync(bool enabled);

	Task<bool> OtherGetProstrelAsync();

	Task<ProstrelLookDto?> ProstrelGetLookAsync();

	Task<InjectResultDto> ProstrelSetLookAsync(ProstrelLookDto? look);

	Task<InjectResultDto> OtherSetRukzakAsync(bool enabled);

	Task<bool> OtherGetRukzakAsync();

	Task<BackpackStatusDto> OtherGetBackpackStatusAsync();

	Task<InjectResultDto> OtherApplyBackpackAsync(string action);

	Task<InjectResultDto> OtherSetSmokeAsync(bool enabled);

	Task<bool> OtherGetSmokeAsync();

	Task<SmokeStatusDto> OtherGetSmokeStatusAsync();

	Task<TracerOwnStatusDto> OtherGetTracerOwnAsync();

	Task<InjectResultDto> OtherSetTracerOwnAsync(string? mode);

	Task<string?> OtherGetTracerOwnWantedAsync();

	Task<bool> OtherSetTracerOwnWantedAsync(string? mode);

	Task<InjectResultDto> OtherSetNoTracerAsync(bool enabled, string[]? categories = null, bool keepSnipers = false);

	Task<NoTracerStateDto> OtherGetNoTracerAsync();

	Task<InjectResultDto> OtherSetTracerStudioAsync(string? settings);

	Task<TracerStudioStateDto> OtherGetTracerStudioAsync();

	Task<List<ImprovementDto>> ImprovementsListAsync();

	Task<InjectResultDto> ImprovementInstallAsync(string id);

	Task<InjectResultDto> ImprovementRemoveAsync(string id);

	Task<List<BigMapDto>> BigMapListAsync();

	Task<BigMapStateDto> BigMapGetStateAsync();

	Task<InjectResultDto> BigMapInstallAsync(string id);

	Task<InjectResultDto> BigMapUninstallAsync();

	Task<string?> BigMapPreviewGlbAsync(string id);

	Task<MapCreatorSessionDto> MapCreatorPrepareAsync(string baseId, bool addLabels, bool addZones, bool removeLabels, bool removeZones, string? labelsDonorId = null, string? zonesDonorId = null);

	Task<InjectResultDto> MapCreatorInstallAsync(Dictionary<string, string> colours, string? seaFill, string? name, List<MapCreatorPhotoDto> photos, List<MapCreatorStrokeDto> strokes, bool removeWater = false, string? userMapId = null, MapCreatorReliefDto? relief = null, List<string>? layerOrder = null, List<MapCreatorLabelEraseDto>? labelErase = null);

	Task<string?> MapCreatorPreviewGlbAsync(string cacheKey, bool probeOnly, Dictionary<string, string> colours, string? seaFill, List<MapCreatorPhotoDto> photos, List<MapCreatorStrokeDto> strokes, bool removeWater, MapCreatorReliefDto? relief = null, List<string>? layerOrder = null, List<MapCreatorLabelEraseDto>? labelErase = null);

	Task<List<UserMapDto>> UserMapListAsync();

	Task<List<UserMapDto>> UserMapMineAsync();

	Task<UserMapDto?> UserMapGetAsync(string id);

	Task<UserMapResultDto> UserMapSaveAsync(string? id, string name, string baseId, JsonElement recipe, string? coverBase64, bool publish);

	Task<UserMapResultDto> UserMapPublishAsync(string id, bool publish);

	Task<UserMapResultDto> UserMapDeleteAsync(string id);

	Task UserMapIncrementDownloadsAsync(string id);

	Task<CurrentReticleInfoDto?> GetCurrentReticleInfoAsync();

	Task<string?> MajesticCrosshairPackAsync();

	Task<IReadOnlyList<MajesticPackDto>> MajesticPacksAsync();

	Task<InjectResultDto> ReduxApplyReticleAsync(string source, string id);

	Task<InjectResultDto> ReduxApplyReticleAsync(string source, string id, string? displayName);

	Task<InjectResultDto> ReduxResetCustomizationAsync(string part);

	Task<InjectResultDto> ComponentRestoreStockAsync(string part);

	Task<InjectResultDto> ReticleApplyCustomAsync(ReticleSpecDto spec);

	Task<string> KnkShareAsync(string userId, ReticleSpecDto spec);

	Task<ReticleSpecDto> KnkFetchAsync(string code);

	Task<string> BuilderRecipeShareAsync(string userId, string recipeJson);

	Task<string> BuilderRecipeFetchAsync(string code);

	Task<IReadOnlyList<BuilderWorkDto>> BuilderWorksListAsync();

	Task<BuilderWorkDto> BuilderWorkSaveAsync(string? id, string name, string recipeJson);

	Task BuilderWorkDeleteAsync(string id);

	Task<string> TimecycleVanillaPackAsync();

	Task<string> TimecycleHatCatalogAsync();

	Task<string> TimecycleProBaseAsync(string kind, string? donorReduxId, string? donorVersionId);

	Task<string> TimecycleWorksListAsync();

	Task<string> TimecycleWorkSaveAsync(string? id, string name, string workJson);

	Task<bool> TimecycleWorkDeleteAsync(string id);

	Task<string> TimecycleStudioStateAsync();

	Task<InjectResultDto> TimecycleStudioApplyAsync(string workJson, string? name);

	Task<InjectResultDto> TimecycleStudioRemoveAsync();

	Task<LegitReportDto> LegitCheckReduxAsync(string reduxId, string? versionId = null);

	Task<LegitReportDto> LegitCheckUpdateRpfAsync(string? rpfPath = null);

	Task<string> LegitReportShareAsync(string userId, LegitReportDto report);

	Task<LegitReportDto> LegitReportFetchAsync(string code);

	Task<CurrentSoundPackInfoDto?> GetCurrentSoundPackInfoAsync();

	Task<List<CurrentSoundPackInfoDto>> GetInstalledSoundPacksAsync();

	Task<InjectResultDto> SoundPackInstallAsync(string libraryId);

	Task<InjectResultDto> SoundPackInstallAsync(string libraryId, string? displayName);

	Task<InjectResultDto> SoundPackInstallAsync(string libraryId, string? displayName, IReadOnlyCollection<(string Weapon, string Mode)>? excludedGuns);

	Task<InjectResultDto> SoundPackUninstallAsync();

	Task<InjectResultDto> SoundPackUninstallAsync(string? packId);

	Task<List<UserBuildDto>> UserBuildListPendingAsync();

	Task<List<UserBuildDto>> UserBuildListMyPendingAsync(string authorUserId);

	Task<UserBuildDto> UserBuildApproveAsync(string id, string reviewerUserId, int? tier);

	Task<UserBuildDto> UserBuildRejectAsync(string id, string reviewerUserId, string reason);

	Task<UserBuildDto> UserBuildResubmitAsync(string id);

	Task<List<GtaPresetDto>> GtaPresetsListAsync(string? search);

	Task<GtaPresetDto?> GtaPresetGetAsync(string id);

	Task<GtaPresetApplyResultDto> GtaPresetApplyAsync(string id);

	Task<GtaPresetApplyResultDto> GtaPresetApplyEditedAsync(string id, IReadOnlyDictionary<string, string> overrides);

	Task<GtaPresetApplyResultDto> GtaSettingsApplyFromUrlAsync(string xmlUrl);

	Task<string?> GtaPresetDetectInstalledAsync(string? hintPresetId);

	Task<long> GtaPresetIncrementDownloadsAsync(string id);

	Task<Dictionary<string, long>> GtaInstallCountsAsync(string eventType);

	Task<PresetReactionsDto> GtaPresetReactionsGetAsync(string presetId, string userId);

	Task<PresetReactionsDto> GtaPresetReactionSetAsync(string presetId, int reaction);

	Task<AccountStatsDto> AccountStatsGetAsync();

	Task<GtaSettingsReadResultDto> GtaSettingsReadAsync();

	Task<GtaSettingsOwnInfoDto> GtaSettingsOwnInfoAsync();

	Task<GtaPresetApplyResultDto> GtaSettingsRestoreOwnAsync();

	Task<GtaSettingsAnalysisDto> GtaSettingsAnalyzeModelAsync(GtaSettingsModelDto model);

	Task<GtaPresetApplyResultDto> GtaSettingsWriteAsync(GtaSettingsModelDto model);

	Task<GtaSettingsModelDto> GtaSettingsDefaultsAsync();

	Task<GtaSettingsModelDto> GtaPresetReadModelAsync(string presetId);

	Task<List<CustomGtaSettingDto>> GtaCustomSettingsListAsync();

	Task<CustomGtaSettingDto> GtaCustomSettingSaveAsync(string? id, string name, GtaSettingsModelDto model, bool? screenChosen = null);

	Task<CustomGtaSettingDto> GtaCustomSettingDuplicateAsync(string id, string copyName);

	Task GtaCustomSettingDeleteAsync(string id);

	Task<GtaPresetApplyResultDto> GtaCustomSettingApplyAsync(string id);

	Task<string?> GtaCustomSettingInstalledAsync();

	Task<GtaPresetApplyResultDto> GtaSettingsResetToStockAsync();

	Task<OptimizationCatalogDto> OptimizationCatalogGetAsync();

	Task<OptimizationResolutionDto> OptimizationStateGetAsync();

	Task<OptimizationApplyResultDto> OptimizationApplyAsync(IReadOnlyList<OptimizationSelectionDto> selections);

	Task<OptimizationResolutionDto> OptimizationResolveFromPresetAsync(string presetId);

	Task MirrorSetOverrideAsync(string? choice);

	Task<MirrorProbeResultDto> MirrorProbeAsync(string? choice);

	Task<ServerRegionStatusDto> ServerRegionGetAsync();

	Task ServerRegionSetAsync(string region);

	Task<ServerRegionPingDto> ServerRegionPingAsync();

	Task<DownloadSourceStatusDto> DownloadSourceGetAsync();

	Task DownloadSourceSetAsync(string source);

	Task<RuStorageStatusDto> RuStorageGetAsync();

	Task<RuStorageStatusDto> RuStorageSetAsync(string choice);

	Task<RuStorageSpeedDto[]> RuStorageMeasureAsync();

	Task<DownloadSourceEvalDto> DownloadSourceEvaluateEuAsync(string? zapretRootPath);

	Task<ZapretApplyResultDto> ZapretApplyWhitelistAsync(string zapretRootPath);

	Task<ZapretDetectDto> ZapretDetectAsync(string? zapretRootPath);

	Task<RendererEnsureResultDto> RendererEnsureInstalledAsync();

	Task<RendererProbeDto> RendererProbeAsync();

	Task<RendererTestRenderDto> RendererTestRenderAsync();

	Task<RendererEnsureResultDto> RendererForceReinstallAsync();

	Task<JreEnsureResultDto> JreEnsureInstalledAsync();

	Task<PcDiagReportDto> PcDiagReportAsync();

	Task<CoreReduxStatusDto> CoreReduxStatusAsync();

	Task<CoreReduxStatusDto> CoreReduxSetEnabledAsync(bool enabled);

	Task<PcDiagApplyResultDto> PcDiagApplyAsync(string findingId);

	Task<PcDiagApplyResultDto> PcDiagRevertAsync(string findingId);

	Task<List<PcDiagJournalEntryDto>> PcDiagJournalAsync();

	Task<List<PcDiagTweakDto>> PcDiagTweaksAsync();

	Task<NetDiagInfoDto> NetDiagInfoAsync();

	Task<List<NetDiagPingDto>> NetDiagPingAsync();

	Task<NetDiagSpeedDto> NetDiagSpeedAsync();

	Task<PcDiagAiResultDto> PcDiagAiAsync(string userId, string? question, List<PcDiagAiMsgDto>? history);

	Task<AssistantChatResultDto> AssistantChatAsync(string editor, string editorTitle, string message, List<PcDiagAiMsgDto>? history, string? docJson, string fieldsText, string? lang);

	Task<GraphicsCapabilitiesDto> GraphicsGetCapabilitiesAsync();

	Task<ReshadeStatusDto> ReshadeGetStatusAsync();

	Task<GraphicsInstallResultDto> ReshadeInstallAsync(string? preset);

	Task<InjectResultDto> ReshadeUninstallAsync();

	Task<InjectResultDto> ReshadeOpenFolderAsync();

	Task<ReshadeStatusDto> ReshadeSetOverlayKeyAsync(int vk, bool ctrl, bool shift, bool alt);

	Task<Dlss5StatusDto> Dlss5GetStatusAsync();

	Task<GraphicsInstallResultDto> Dlss5InstallAsync(string? nrDllPath);

	Task<GraphicsInstallAllResultDto> GraphicsInstallAllAsync();

	Task<GraphicsInstallAllResultDto> GraphicsUninstallAllAsync();

	Task<InjectResultDto> Dlss5UninstallAsync();

	Task<string?> Dlss5BrowseForDllAsync();

	Task<SmoothMotionStatusDto> SmoothMotionGetStatusAsync();

	Task<SmoothMotionStatusDto> SmoothMotionSetAsync(bool enabled);

	Task<List<GunSoundGunDto>> GunSoundGunsAsync();

	Task<List<GunSoundVariantDto>> GunSoundVariantsAsync();

	Task<List<string?>> GunImagesCacheAsync(List<string> urls);

	Task<GunSoundStatusDto> GunSoundStatusAsync();

	Task<GunSoundPreviewUrlDto> GunSoundPreviewUrlAsync(string weaponKey, string mode, GunSoundRefDto? soundRef, int burst = 0, string? tail = null, string? listen = null, GunSoundEditDto? edit = null);

	Task<GunSoundPreviewUrlDto> GunSoundMixPreviewUrlAsync(string weaponKey, string mode, GunSoundSelectionEntryDto entry, int burst = 0, string? tail = null, string? listen = null);

	Task<GunSoundLayersDto> GunSoundLayersAsync(string weaponKey, string mode);

	Task<InjectResultDto> GunSoundApplyAsync(Dictionary<string, GunSoundSelectionEntryDto> selection, string? packId, string? packName);

	Task<InjectResultDto> GunSoundRemoveAsync();

	Task<List<GunSoundSlotDto>> GunSoundSlotsAsync(string weaponKey);

	Task<InjectResultDto> GunSoundSfxApplyAsync(Dictionary<string, GunSoundRefDto> waves, bool autoFix, string? packId, string? packName);

	Task<InjectResultDto> GunSoundSfxRemoveAsync();

	Task<HitSoundStatusDto> HitSoundsStatusAsync();

	Task<HitSoundStockDto> HitSoundsStockAsync(string part, int burst);

	Task<InjectResultDto> HitSoundsApplyAsync(List<HitSoundPartInputDto> parts, string? design);

	Task<InjectResultDto> HitSoundsRemoveAsync();

	Task<List<GunSoundUserSoundDto>> GunSoundMySoundsAsync();

	Task<GunSoundUserSoundDto> GunSoundMySoundSaveAsync(GunSoundMySoundSaveInputDto input);

	Task<bool> GunSoundMySoundDeleteAsync(string id);

	Task<GunSoundDraftDto?> GunSoundDraftGetAsync();

	Task<bool> GunSoundDraftSaveAsync(GunSoundDraftDto draft);

	Task<List<GunSoundPackDto>> GunSoundPacksAsync();

	Task<List<GunSoundPackDto>> GunSoundPacksMineAsync();

	Task<GunSoundPackDto> GunSoundPackSaveAsync(GunSoundPackSaveInputDto input);

	Task<GunSoundPackDto> GunSoundPackPublishAsync(string id);

	Task<GunSoundPackDto> GunSoundPackUnpublishAsync(string id);

	Task<bool> GunSoundPackDeleteAsync(string id);

	Task<GunSoundPackLikeResultDto> GunSoundPackLikeAsync(string id, bool like);

	Task<List<string>> GunSoundPackLikedIdsAsync();

	Task<bool> GunSoundPackReportAsync(string id, string reason);

	Task<InjectResultDto> GunSoundPackInstallAsync(string id);
}
