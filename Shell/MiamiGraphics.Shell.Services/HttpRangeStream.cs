using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

internal sealed class HttpRangeStream : Stream
{
	private const int Block = 65536;

	private readonly HttpClient _http;

	private readonly string _url;

	private readonly long _length;

	private readonly Dictionary<long, byte[]> _blocks = new Dictionary<long, byte[]>();

	private readonly CancellationToken _ct;

	private long _pos;

	public override bool CanRead => true;

	public override bool CanSeek => true;

	public override bool CanWrite => false;

	public override long Length => _length;

	public override long Position
	{
		get
		{
			return _pos;
		}
		set
		{
			_pos = value;
		}
	}

	private HttpRangeStream(HttpClient http, string url, long length, CancellationToken ct)
	{
		_http = http;
		_url = url;
		_length = length;
		_ct = ct;
	}

	public static async Task<HttpRangeStream> OpenAsync(HttpClient http, string url, CancellationToken ct)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.Range = new RangeHeaderValue(0L, 0L);
		using HttpResponseMessage httpResponseMessage = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (httpResponseMessage.StatusCode != HttpStatusCode.PartialContent)
		{
			throw new IOException($"{url}: range requests not supported (HTTP {(int)httpResponseMessage.StatusCode})");
		}
		long length = httpResponseMessage.Content.Headers.ContentRange?.Length ?? throw new IOException(url + ": server did not report the file length");
		return new HttpRangeStream(http, url, length, ct);
	}

	private byte[] GetBlock(long index)
	{
		if (_blocks.TryGetValue(index, out byte[] value))
		{
			return value;
		}
		long num = index * 65536;
		long num2 = Math.Min(_length, num + 65536) - 1;
		using HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, _url);
		httpRequestMessage.Headers.Range = new RangeHeaderValue(num, num2);
		using HttpResponseMessage httpResponseMessage = _http.SendAsync(httpRequestMessage, HttpCompletionOption.ResponseContentRead, _ct).GetAwaiter().GetResult();
		if (httpResponseMessage.StatusCode != HttpStatusCode.PartialContent)
		{
			throw new IOException($"{_url}: range {num}-{num2} not served (HTTP {(int)httpResponseMessage.StatusCode})");
		}
		byte[] result = httpResponseMessage.Content.ReadAsByteArrayAsync(_ct).GetAwaiter().GetResult();
		if (result.Length != num2 - num + 1)
		{
			throw new IOException($"{_url}: range {num}-{num2} came back with {result.Length} bytes");
		}
		_blocks[index] = result;
		return result;
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		if (_pos >= _length || count <= 0)
		{
			return 0;
		}
		int num = 0;
		while (count > 0 && _pos < _length)
		{
			byte[] block = GetBlock(_pos / 65536);
			int num2 = (int)(_pos % 65536);
			int num3 = Math.Min(count, block.Length - num2);
			Buffer.BlockCopy(block, num2, buffer, offset, num3);
			_pos += num3;
			offset += num3;
			count -= num3;
			num += num3;
		}
		return num;
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		_pos = origin switch
		{
			SeekOrigin.Begin => offset, 
			SeekOrigin.Current => _pos + offset, 
			_ => _length + offset, 
		};
		return _pos;
	}

	public override void Flush()
	{
	}

	public override void SetLength(long value)
	{
		throw new NotSupportedException();
	}

	public override void Write(byte[] buffer, int offset, int count)
	{
		throw new NotSupportedException();
	}
}
