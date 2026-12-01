using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

internal sealed class SendProbeContent : HttpContent
{
	private readonly HttpContent _inner;

	private readonly Action _onFirstWrite;

	private int _fired;

	public SendProbeContent(HttpContent inner, Action onFirstWrite)
	{
		_inner = inner;
		_onFirstWrite = onFirstWrite;
		foreach (KeyValuePair<string, IEnumerable<string>> header in inner.Headers)
		{
			Headers.TryAddWithoutValidation(header.Key, header.Value);
		}
	}

	protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
	{
		Fire();
		return _inner.CopyToAsync(stream);
	}

	protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
	{
		Fire();
		return _inner.CopyToAsync(stream, ct);
	}

	protected override bool TryComputeLength(out long length)
	{
		long? contentLength = _inner.Headers.ContentLength;
		length = contentLength.GetValueOrDefault();
		return contentLength.HasValue;
	}

	private void Fire()
	{
		if (Interlocked.Exchange(ref _fired, 1) == 0)
		{
			_onFirstWrite();
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_inner.Dispose();
		}
		base.Dispose(disposing);
	}
}
