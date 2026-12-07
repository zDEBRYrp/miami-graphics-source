using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public sealed class HubLease : IAsyncDisposable
{
	public static readonly HubLease NoOp = new HubLease(null, null);

	private readonly string? _hub;

	private readonly string? _cid;

	private readonly CancellationTokenSource? _cts;

	private HubLease(string? hub, string? cid)
	{
		_hub = hub;
		_cid = cid;
		if (hub != null && cid != null)
		{
			_cts = new CancellationTokenSource();
			HeartbeatLoop(_cts.Token);
		}
	}

	internal static HubLease Active(string hub, string cid)
	{
		return new HubLease(hub, cid);
	}

	private async Task HeartbeatLoop(CancellationToken ct)
	{
		_ = 1;
		try
		{
			using HttpClient h = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(5.0));
			while (!ct.IsCancellationRequested)
			{
				await Task.Delay(5000, ct).ConfigureAwait(continueOnCapturedContext: false);
				try
				{
					using (await h.GetAsync(_hub + "/route/heartbeat?cid=" + _cid, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
					}
				}
				catch
				{
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
	}

	public async ValueTask DisposeAsync()
	{
		_cts?.Cancel();
		if (_hub == null || _cid == null)
		{
			return;
		}
		try
		{
			using HttpClient h = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(5.0));
			await h.GetAsync(_hub + "/route/release?cid=" + _cid).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
	}
}
