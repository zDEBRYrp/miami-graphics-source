using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Admin;

public interface IAdminGunpackQueueService
{
	Task<List<GunpackQueueItem>> ListAsync();

	Task<GunpackQueueItem> EnqueueAndStartAsync(GunpackQueueItem item, Action<GunpackQueueItem>? emit, CancellationToken ct);

	Task RemoveAsync(string tempId);

	void Cancel();

	Task<int> ReconcileOrphansAsync();
}
