using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public interface IAdminConfigService
{
	Task<AdminConfig> GetAsync();

	Task SaveAsync(AdminConfig config);
}
