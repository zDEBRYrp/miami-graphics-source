using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;

namespace MiamiGraphics.Shell.Services;

public sealed class FragmentingHttpHandler : DelegatingHandler
{
	public FragmentingHttpHandler()
		: this(3, 0)
	{
	}

	public FragmentingHttpHandler(int fragmentCount, int interFragmentDelayMs)
		: base(BuildInner(fragmentCount, interFragmentDelayMs, decompress: false))
	{
	}

	public FragmentingHttpHandler(bool decompress)
		: base(BuildInner(3, 0, decompress))
	{
	}

	private FragmentingHttpHandler(SocketsHttpHandler inner)
		: base(inner)
	{
	}

	public static FragmentingHttpHandler WithConnectionLimit(int maxConnectionsPerServer)
	{
		return new FragmentingHttpHandler(BuildInner(3, 0, decompress: false, Math.Max(1, maxConnectionsPerServer)));
	}

	private static SocketsHttpHandler BuildInner(int fragmentCount, int interFragmentDelayMs, bool decompress, int maxConnectionsPerServer = int.MaxValue)
	{
		return new SocketsHttpHandler
		{
			AutomaticDecompression = (decompress ? (DecompressionMethods.GZip | DecompressionMethods.Brotli) : DecompressionMethods.None),
			MaxConnectionsPerServer = maxConnectionsPerServer,
			UseProxy = false,
			Proxy = null,
			PooledConnectionLifetime = TimeSpan.FromMinutes(2.0),
			PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60.0),
			EnableMultipleHttp2Connections = false,
			ConnectTimeout = TimeSpan.FromSeconds(8.0),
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
