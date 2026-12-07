using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;

namespace MiamiGraphics.Installer.Services;

public sealed class FragmentingHttpHandler : DelegatingHandler
{
	public FragmentingHttpHandler()
		: this(3, 0)
	{
	}

	public FragmentingHttpHandler(int fragmentCount, int interFragmentDelayMs)
		: base(BuildInner(fragmentCount, interFragmentDelayMs))
	{
	}

	private static SocketsHttpHandler BuildInner(int fragmentCount, int interFragmentDelayMs)
	{
		return new SocketsHttpHandler
		{
			PooledConnectionLifetime = TimeSpan.FromMinutes(2.0),
			PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60.0),
			EnableMultipleHttp2Connections = false,
			ConnectCallback = async (SocketsHttpConnectionContext ctx, CancellationToken ct) =>
			{
				Socket socket = new Socket(SocketType.Stream, ProtocolType.Tcp)
				{
					NoDelay = true
				};
				try
				{
					await socket.ConnectAsync(ctx.DnsEndPoint, ct).ConfigureAwait(continueOnCapturedContext: false);
					return new FragmentingNetworkStream(new NetworkStream(socket, ownsSocket: true), fragmentCount, interFragmentDelayMs, ctx.DnsEndPoint.Host);
				}
				catch
				{
					socket.Dispose();
					throw;
				}
			}
		};
	}
}
