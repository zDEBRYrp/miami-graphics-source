using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public sealed class DohResolvingHttpHandler : DelegatingHandler
{
	public static class Providers
	{
		public const string Cloudflare = "https://cloudflare-dns.com/dns-query?name={0}&type=A";

		public const string Quad9 = "https://dns.quad9.net:5053/dns-query?name={0}&type=A";

		public const string NextDns = "https://anycast.dns.nextdns.io/dns-query?name={0}&type=A";

		public const string Google = "https://dns.google/resolve?name={0}&type=A";

		public const string AdGuard = "https://dns.adguard-dns.com/resolve?name={0}&type=A";
	}

	private static readonly HttpClient DohClient = new HttpClient(new FragmentingHttpHandler(), disposeHandler: false)
	{
		Timeout = TimeSpan.FromSeconds(5.0)
	};

	public DohResolvingHttpHandler()
		: this(new string[3] { "https://cloudflare-dns.com/dns-query?name={0}&type=A", "https://dns.quad9.net:5053/dns-query?name={0}&type=A", "https://anycast.dns.nextdns.io/dns-query?name={0}&type=A" })
	{
	}

	public DohResolvingHttpHandler(string[] dohEndpointTemplates)
		: base(BuildInner(dohEndpointTemplates ?? throw new ArgumentNullException("dohEndpointTemplates")))
	{
	}

	private static SocketsHttpHandler BuildInner(string[] endpoints)
	{
		return new SocketsHttpHandler
		{
			PooledConnectionLifetime = TimeSpan.FromMinutes(2.0),
			PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60.0),
			EnableMultipleHttp2Connections = false,
			ConnectCallback = async (SocketsHttpConnectionContext ctx, CancellationToken ct) =>
			{
				string host = ctx.DnsEndPoint.Host;
				int port = ctx.DnsEndPoint.Port;
				IPAddress address;
				try
				{
					address = await ResolveViaDoH(host, endpoints, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception)
				{
					throw;
				}
				Socket socket = new Socket(SocketType.Stream, ProtocolType.Tcp)
				{
					NoDelay = true
				};
				try
				{
					await socket.ConnectAsync(address, port, ct).ConfigureAwait(continueOnCapturedContext: false);
					return new NetworkStream(socket, ownsSocket: true);
				}
				catch
				{
					socket.Dispose();
					throw;
				}
			}
		};
	}

	private static async Task<IPAddress> ResolveViaDoH(string host, string[] endpoints, CancellationToken ct)
	{
		Exception ex = null;
		for (int i = 0; i < endpoints.Length; i++)
		{
			string requestUri = string.Format(endpoints[i], Uri.EscapeDataString(host));
			try
			{
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, requestUri);
				req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-json"));
				req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
				using HttpResponseMessage resp = await DohClient.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
				resp.EnsureSuccessStatusCode();
				using JsonDocument jsonDocument = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
				if (!jsonDocument.RootElement.TryGetProperty("Answer", out var value))
				{
					throw new InvalidOperationException("no Answer section");
				}
				foreach (JsonElement item in value.EnumerateArray())
				{
					if (item.TryGetProperty("type", out var value2) && value2.GetInt32() == 1 && IPAddress.TryParse(item.GetProperty("data").GetString(), out IPAddress address) && address.AddressFamily == AddressFamily.InterNetwork)
					{
						return address;
					}
				}
				throw new InvalidOperationException("no A record in Answer section");
			}
			catch (Exception ex2)
			{
				ex = ex2;
			}
		}
		throw new InvalidOperationException("DoH resolve failed for " + host + ": " + ex?.Message);
	}
}
