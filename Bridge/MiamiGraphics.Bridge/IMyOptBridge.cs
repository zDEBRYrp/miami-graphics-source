using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IMyOptBridge
{
	Task<MyOptListDto> OptMyListAsync();

	Task<MyOptRecipeDto> OptMySaveAsync(MyOptRecipeDto recipe);

	Task<bool> OptMyDeleteAsync(string id);

	Task<MyOptScanDto> OptMyScanAsync(MyOptBaseDto? @base);

	Task<InjectResultDto> OptMyInstallAsync(string id);

	Task<InjectResultDto> OptMyRemoveAsync();
}
