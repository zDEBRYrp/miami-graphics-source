using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IWaterEditorBridge
{
	Task<WaterEdStateDto> WaterEdGetAsync();

	Task<List<ClimbScenePlaceDto>> WaterEdPlacesAsync();

	Task<WaterEdSceneDto> WaterEdPlaceSceneAsync(string spotId);

	Task<InjectResultDto> WaterEdApplyAsync(WaterEdProjectDto project, string? name);

	Task<InjectResultDto> WaterEdRemoveAsync();

	Task<InjectResultDto> WaterEdVanillaAsync();
}
