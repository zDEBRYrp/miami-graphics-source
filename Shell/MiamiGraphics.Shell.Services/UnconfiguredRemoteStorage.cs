using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public sealed class UnconfiguredRemoteStorage : IRemoteStorage
{
	private const string NotConfigured = "R2 credentials are not configured. Open Admin → Settings.";

	private static InvalidOperationException UploadFailed()
	{
		return new InvalidOperationException("R2 upload failed: R2 credentials are not configured. Open Admin → Settings.", new InvalidOperationException("R2 credentials are not configured. Open Admin → Settings."));
	}

	public Task<string> UploadAsync(string localPath, string remoteKey, IProgress<int>? progress, CancellationToken ct)
	{
		return Task.FromException<string>(UploadFailed());
	}

	public async Task<string> UploadHashedAsync(string localPath, string remoteKey, IProgress<int>? progress, CancellationToken ct)
	{
		using (File.OpenRead(localPath))
		{
		}
		await Task.CompletedTask;
		throw UploadFailed();
	}

	public Task DeleteAsync(string remoteKey, CancellationToken ct)
	{
		return Task.CompletedTask;
	}

	public Task<int> DeletePrefixAsync(string prefix, CancellationToken ct)
	{
		return Task.FromResult(0);
	}

	public Task<int> DeletePrefixExceptAsync(string prefix, IReadOnlyList<string> preservePrefixes, CancellationToken ct)
	{
		return Task.FromResult(0);
	}

	public Task<List<string>> ListKeysAsync(string prefix, CancellationToken ct)
	{
		return Task.FromResult(new List<string>());
	}

	public Task<bool> EnsureCorsAsync(CancellationToken ct)
	{
		return Task.FromResult(result: false);
	}

	public Task DownloadAsync(string? bucket, string remoteKey, string localPath, IProgress<int>? progress, CancellationToken ct)
	{
		return Task.FromException(new InvalidOperationException("R2 credentials are not configured. Open Admin → Settings."));
	}
}
