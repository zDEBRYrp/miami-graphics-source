using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IArmorEditorBridge
{
	Task<ArmorEdStateDto> ArmorEdStateAsync();

	Task<ArmorEdBodyResultDto> ArmorEdBodyAsync(string gender, string? outfit = null);

	Task<ArmorEdOpenResultDto> ArmorEdOpenAsync(string kind, string? id, string? path);

	Task<string?> ArmorEdPickFileAsync();

	Task<ArmorEdOutfitResultDto> ArmorEdOutfitAsync(string gender, string kind, int id, string folder, string ydd, string ytd, int? with = null);

	Task<List<ArmorWorkSummaryDto>> ArmorWorksListAsync();

	Task<ArmorWorkDto> ArmorWorkCreateAsync(string sourceKey, string? name);

	Task<ArmorWorkDto?> ArmorWorkGetAsync(string id);

	Task<ArmorWorkDto> ArmorWorkUpdateAsync(string id, ArmorWorkPatchDto patch);

	Task<ArmorWorkDto> ArmorWorkSetTextureAsync(string id, string gender, int index, string png, ArmorEditPayloadDto? edit);

	Task<ArmorWorkDto> ArmorWorkResetTextureAsync(string id, string gender, int? index);

	Task<bool> ArmorWorkSetCoverAsync(string id, string webp);

	Task<ArmorWorkDto> ArmorWorkDuplicateAsync(string id);

	Task<bool> ArmorWorkDeleteAsync(string id);

	Task<InjectResultDto> ArmorWorkInstallAsync(string id, bool confirmWipe);

	Task<ArmorShareResultDto> ArmorWorkPublishAsync(string id);

	Task<List<ArmorCommunityItemDto>> ArmorCommunityListAsync();

	Task<ArmorWorkDto> ArmorCommunityTakeAsync(string id);

	Task<InjectResultDto> ArmorCommunityInstallAsync(string id, bool confirmWipe);

	Task<ArmorShareResultDto> ArmorCommunityRemoveAsync(string id);

	Task<List<ArmorTypeStateDto>> ArmorTypesStateAsync();

	Task<InjectResultDto> ArmorTypeInstallAsync(string workId, string type, bool confirmWipe);

	Task<InjectResultDto> ArmorTypeRollbackAsync(string type);

	Task<ArmorCharmImageDto> ArmorWorkCharmImageAsync(string id, string png);

	Task<ArmorWorkDto> ArmorWorkSetCharmsAsync(string id, string gender, IReadOnlyList<ArmorWorkCharmDto> charms);
}
