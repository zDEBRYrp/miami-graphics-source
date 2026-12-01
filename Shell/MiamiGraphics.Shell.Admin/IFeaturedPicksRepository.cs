using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Admin;

public interface IFeaturedPicksRepository
{
	Task<List<FeaturedPick>> ListAsync();

	Task UpsertAsync(int slotIndex, string reduxId, string kind = "redux");

	Task DeleteAsync(int slotIndex);
}
