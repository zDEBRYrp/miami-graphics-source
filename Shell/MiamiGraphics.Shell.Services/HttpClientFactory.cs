using System;
using System.Net.Http;

namespace MiamiGraphics.Shell.Services;

public static class HttpClientFactory
{
	public static HttpClient CreateFragmenting(TimeSpan? timeout = null)
	{
		HttpClient httpClient = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true);
		if (timeout.HasValue)
		{
			httpClient.Timeout = timeout.Value;
		}
		return httpClient;
	}
}
