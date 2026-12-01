using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class ReduxCleanSetIo
{
	public required Func<Task<string?>> Rules { get; init; }

	public required Func<string, string, CancellationToken, Task> FetchSmall { get; init; }

	public required Func<string, string, CancellationToken, Task> FetchPatch { get; init; }

	public required Func<CancellationToken, Task<string>> SourceManifest { get; init; }

	public required Func<string, string, string, Task<ReduxCleanVerify>> Verify { get; init; }

	public Action<string>? Stage { get; init; }

	public Action<string>? Sub { get; init; }

	public Action? OnCacheHit { get; init; }

	public Action<string>? Log { get; init; }
}
