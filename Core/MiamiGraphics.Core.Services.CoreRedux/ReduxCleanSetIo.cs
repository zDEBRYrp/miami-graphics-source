using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class ReduxCleanSetIo
{
	public required Func<Task<string?>> Rules { get; set; }

	public required Func<string, string, CancellationToken, Task> FetchSmall { get; set; }

	public required Func<string, string, CancellationToken, Task> FetchPatch { get; set; }

	public required Func<CancellationToken, Task<string>> SourceManifest { get; set; }

	public required Func<string, string, string, Task<ReduxCleanVerify>> Verify { get; set; }

	public Action<string>? Stage { get; set; }

	public Action<string>? Sub { get; set; }

	public Action? OnCacheHit { get; set; }

	public Action<string>? Log { get; set; }
}
