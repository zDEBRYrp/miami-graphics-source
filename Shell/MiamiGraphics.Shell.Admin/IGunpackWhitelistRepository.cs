using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Admin;

public interface IGunpackWhitelistRepository
{
	Task<List<GunpackWhitelistEntry>> ListAsync();
}
