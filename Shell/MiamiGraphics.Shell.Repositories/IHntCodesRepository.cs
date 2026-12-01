using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;

namespace MiamiGraphics.Shell.Repositories;

public interface IHntCodesRepository
{
	Task<HntCode> ExportAsync(string userId, JsonElement payload, CancellationToken ct = default(CancellationToken));

	Task<HntCode> ImportAsync(string code, CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<HntCode>> ListMyAsync(string userId, CancellationToken ct = default(CancellationToken));

	Task<HntCode> DeleteAsync(string code, string userId, CancellationToken ct = default(CancellationToken));
}
