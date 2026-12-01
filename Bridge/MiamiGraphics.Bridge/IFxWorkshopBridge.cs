using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IFxWorkshopBridge
{
	Task<FxWorkshopStateDto> FxWorkshopStateAsync(bool light);

	Task<IReadOnlyList<FxWeaponInfoDto>> FxWorkshopWeaponsAsync();

	Task<FxLivePackDto?> FxWorkshopLivePackAsync(int quality);

	Task<FxPlanDto> FxWorkshopPlanAsync(string docJson);

	Task<FxApplyResultDto> FxWorkshopApplyAsync(string docJson);

	Task<FxApplyResultDto> FxWorkshopRemoveAsync(IReadOnlyList<string> parts);

	Task<FxApplyResultDto> FxWorkshopHealAsync();

	Task<IReadOnlyList<FxWorkMetaDto>> FxWorksListAsync();

	Task<string?> FxWorkLoadAsync(string id);

	Task<FxWorkMetaDto> FxWorkSaveAsync(string id, string docJson);

	Task FxWorkDeleteAsync(string id);

	Task<FxKillSignImageDto> FxKillSignImportAsync(string dataUrl);

	Task<FxKillSignImageDto?> FxKillSignGetAsync(string id);

	Task<FxKillDonorDto?> FxKillDonorAsync(string reduxId, string? versionId);

	Task<FxKillImportDto> FxKillImportAsync(string source, IReadOnlyList<(string Name, string Text)> files);

	Task<FxHitsDonorDto> FxHitsDonorAsync(string reduxId, string? versionId);

	Task<FxHitsTextureDto> FxHitsTextureAsync(string shape, int count, string? texture);

	Task<FxHitsTextureDto> FxHitsPictureAsync(string dataUrl);

	Task<FxKillSignSheetDto> FxKillSignSheetImportAsync(string dataUrl, int cellW, int cellH, int cols, IReadOnlyList<int> timeline, int fps);

	Task<ReticleAmmoStateDto> ReticleAmmoStateAsync(bool light = false);

	Task<FxApplyResultDto> ReticleAmmoApplyAsync(string? partJson);

	Task<FxFirePackDto?> FxFirePackAsync(int quality, string? donorReduxId, string? donorVersionId);

	Task<FxMuzzlePackDto?> FxMuzzlePackAsync(int quality);

	Task<FireWorkResultDto> FireWorkPublishAsync(string docJson, string name);

	Task<FireWorkResultDto> FireWorkUnpublishAsync();

	Task<List<FirePlayerWorkDto>> FirePlayersListAsync();

	Task<bool> FirePlayerTakenAsync(string id);
}
