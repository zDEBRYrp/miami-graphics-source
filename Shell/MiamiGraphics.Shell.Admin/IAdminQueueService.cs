using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Admin;

public interface IAdminQueueService
{
	Task<List<QueueItem>> ListAsync();

	Task<QueueItem> AddAsync(QueueItem item);

	Task RemoveAsync(string tempId);

	Task RunAsync(IProgress<QueueItem>? progress, CancellationToken ct);

	void Cancel();

	Task<int> ReconcileOrphansAsync();

	Task<int> RebuildComponentsIndexAsync();

	Task<int> RecalculatePatchSizesAsync(CancellationToken ct);
}
