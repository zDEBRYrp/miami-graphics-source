using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Admin;

public interface IGtaPresetsRepository
{
	Task<List<GtaPresetItem>> ListAsync(GtaPresetFilter? filter = null);

	Task<GtaPresetItem?> GetByIdAsync(string id);

	Task<GtaPresetItem?> FindByXmlSha256Async(string sha256);

	Task AddAsync(GtaPresetItem item);

	Task UpdateAsync(string id, Action<GtaPresetItem> update);

	Task DeleteAsync(string id);

	Task<long> IncrementDownloadsAsync(string id);
}
