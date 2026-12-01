using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public interface IRemoteStorage
{
	Task<string> UploadAsync(string localPath, string remoteKey, IProgress<int>? progress, CancellationToken ct);

	Task<string> UploadHashedAsync(string localPath, string remoteKey, IProgress<int>? progress, CancellationToken ct);

	Task DeleteAsync(string remoteKey, CancellationToken ct);

	Task<int> DeletePrefixAsync(string prefix, CancellationToken ct);

	Task<int> DeletePrefixExceptAsync(string prefix, IReadOnlyList<string> preservePrefixes, CancellationToken ct);

	Task<List<string>> ListKeysAsync(string prefix, CancellationToken ct);

	Task<bool> EnsureCorsAsync(CancellationToken ct);

	Task DownloadAsync(string? bucket, string remoteKey, string localPath, IProgress<int>? progress, CancellationToken ct);
}
