using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IInteriorsBridge
{
	Task<List<InteriorListItemDto>> InteriorsListAsync();

	Task<InteriorSceneDto> InteriorPrepareAsync(string id);

	Task<string?> InteriorDraftGetAsync(string id);

	Task<bool> InteriorDraftSaveAsync(string id, string design);

	Task<bool> InteriorDraftDeleteAsync(string id);

	Task<InteriorApplyResultDto> InteriorApplyAsync(string id, string design, string? name);

	Task<InjectResultDto> InteriorRemoveAsync(string id);

	Task<InjectResultDto> InteriorVanillaAsync(string id);
}
