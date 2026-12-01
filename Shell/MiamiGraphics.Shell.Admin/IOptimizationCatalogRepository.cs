using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services;

namespace MiamiGraphics.Shell.Admin;

public interface IOptimizationCatalogRepository
{
	Task<OptimizationCatalog> GetAsync(CancellationToken ct = default(CancellationToken));
}
