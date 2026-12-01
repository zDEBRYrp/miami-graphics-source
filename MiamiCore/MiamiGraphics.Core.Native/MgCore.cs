using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Native;

public sealed class MgCore
{
	public const uint Abi = 2u;

	public const int Ok = 0;

	public const int ECancelled = 7;

	public const int EPanic = 100;

	public const int ETimeout = 101;

	public const int EBadAbi = 102;

	public const int ENoJob = 103;

	public const int EFeedClosed = 104;

	public const int EWorkerDied = 110;

	public const int EWorkerUnavailable = 111;

	public const uint FeedVerified = 1u;

	private static readonly JsonSerializerOptions ArgsJson = new JsonSerializerOptions
	{
		PropertyNamingPolicy = null,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly IMgCoreBackend _backend;

	internal IMgCoreBackend Backend => _backend;

	public string Version => _backend.Version;

	public string Path => _backend.Path;

	public bool OutOfProcess => _backend.OutOfProcess;

	public bool SupportsFeed => _backend.SupportsFeed;

	internal MgCore(IMgCoreBackend backend)
	{
		_backend = backend;
	}

	public static string Sha256Of(string path)
	{
		using FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
	}

	public static MgCoreLoadResult TryLoad(string path, string? expectedSha256, string? expectedVersion = null, uint requestedAbi = 2u, bool honorEnvSwitch = true)
	{
		return MgCoreNative.TryLoad(path, expectedSha256, expectedVersion, requestedAbi, honorEnvSwitch);
	}

	public string LastError()
	{
		return _backend.LastError();
	}

	internal static string ArgsToJson(object? args)
	{
		if (args != null)
		{
			if (!(args is string result))
			{
				if (args is JsonElement jsonElement)
				{
					return jsonElement.GetRawText();
				}
				return JsonSerializer.Serialize(args, ArgsJson);
			}
			return result;
		}
		return "{}";
	}

	internal bool CancelJob(ulong id)
	{
		return _backend.Cancel(id);
	}

	public int Feed(ulong job, ulong offset, ReadOnlySpan<byte> data)
	{
		return _backend.Feed(job, offset, data);
	}

	public int FeedEnd(ulong job, uint flags)
	{
		return _backend.FeedEnd(job, flags);
	}

	public MgCoreJob Start(string op, object? args = null, IProgress<MgCoreProgress>? progress = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(op, "op");
		return _backend.Start(this, op, ArgsToJson(args), progress);
	}

	public async Task<MgCoreResult> RunAsync(string op, object? args = null, IProgress<MgCoreProgress>? progress = null, CancellationToken cancellationToken = default(CancellationToken))
	{
		cancellationToken.ThrowIfCancellationRequested();
		MgCoreJob mgCoreJob = Start(op, args, progress);
		using (cancellationToken.Register((object? j) =>
		{
			((MgCoreJob)j).Cancel();
		}, mgCoreJob))
		{
			MgCoreResult mgCoreResult = await mgCoreJob.Completion.ConfigureAwait(continueOnCapturedContext: false);
			if (!mgCoreResult.Ok && mgCoreResult.Code == 7 && cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(op + ": отменено", cancellationToken);
			}
			return mgCoreResult;
		}
	}

	public MgCoreResult Run(string op, object? args = null)
	{
		return Start(op, args).Completion.GetAwaiter().GetResult();
	}
}
