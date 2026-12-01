using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IWorldLookBridge
{
	Task<WorldLookStateDto> WorldLookStateAsync(string kind);

	Task<WorldLookModelDto> WorldLookModelAsync(string kind, string target);

	Task<WorldLookResultDto> WorldLookInstallAsync(WorldLookInstallRequestDto req);

	Task<WorldLookResultDto> WorldLookRemoveAsync(string kind);
}
