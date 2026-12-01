using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IHudElementsBridge
{
	Task<HudTargetHpStateDto> HudTargetHpStateAsync();

	Task<FxApplyResultDto> HudTargetHpApplyAsync(string? partJson);

	Task<HudKillMarkStateDto> HudKillMarkStateAsync();

	Task<FxApplyResultDto> HudKillMarkApplyAsync(string? designJson, string? pngDataUrl);
}
