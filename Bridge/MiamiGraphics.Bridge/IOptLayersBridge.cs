using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IOptLayersBridge
{
	Task<OptLayersListDto> OptLayersListAsync();

	Task<OptLayerResultDto> OptLayerEstimateAsync(string id);

	Task<OptLayerResultDto> OptLayerInstallAsync(string id);

	Task<OptLayerResultDto> OptLayerRemoveAsync(string id);
}
