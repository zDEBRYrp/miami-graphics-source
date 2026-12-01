using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;

namespace MiamiGraphics.Shell.Repositories;

public interface IInstallHistoryRepository
{
	Task<IReadOnlyList<InstallHistoryEntry>> ListAsync(string userId, CancellationToken ct = default(CancellationToken));

	Task<InstallHistoryEntry> RecordAsync(string userId, string reduxId, string name, string author, string? previewUrl, CancellationToken ct = default(CancellationToken));
}
