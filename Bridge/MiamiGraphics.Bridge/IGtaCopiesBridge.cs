using System.Threading.Tasks;

namespace MiamiGraphics.Bridge;

public interface IGtaCopiesBridge
{
	Task<GtaCopiesDto> GetGtaCopiesAsync();
}
