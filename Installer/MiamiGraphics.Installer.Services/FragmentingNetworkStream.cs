using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Installer.Services;

internal sealed class FragmentingNetworkStream : Stream
{
	private readonly Stream _inner;

	private readonly int _fragmentCount;

	private readonly int _interFragmentDelayMs;

	private readonly byte[]? _sniHostBytes;

	private int _writeCount;

	public override bool CanRead => _inner.CanRead;

	public override bool CanWrite => _inner.CanWrite;

	public override bool CanSeek => false;

	public override long Length
	{
		get
		{
			throw new NotSupportedException();
		}
	}

	public override long Position
	{
		get
		{
			throw new NotSupportedException();
		}
		set
		{
			throw new NotSupportedException();
		}
	}

	public FragmentingNetworkStream(Stream inner, int fragmentCount = 3, int interFragmentDelayMs = 0, string? sniHost = null)
	{
		_inner = inner;
		_fragmentCount = Math.Max(1, fragmentCount);
		_interFragmentDelayMs = Math.Max(0, interFragmentDelayMs);
		_sniHostBytes = (string.IsNullOrEmpty(sniHost) ? null : Encoding.ASCII.GetBytes(sniHost));
	}

	public override void Write(byte[] buffer, int offset, int count)
	{
		WriteAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
	}

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct)
	{
		return WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
	}

	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default(CancellationToken))
	{
		if (Interlocked.Increment(ref _writeCount) != 1 || buffer.Length <= 64 || _fragmentCount <= 1)
		{
			await _inner.WriteAsync(buffer, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		else
		{
			await FragmentedWriteAsync(buffer, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private async ValueTask FragmentedWriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct)
	{
		SortedSet<int> sortedSet = new SortedSet<int>();
		for (int i = 1; i < _fragmentCount; i++)
		{
			int num = i * (buffer.Length / _fragmentCount);
			if (num > 0 && num < buffer.Length)
			{
				sortedSet.Add(num);
			}
		}
		int num2 = FindSniSplitPoint(buffer.Span);
		if (num2 > 0 && num2 < buffer.Length)
		{
			sortedSet.Add(num2);
		}
		if (sortedSet.Count == 0)
		{
			sortedSet.Add(buffer.Length / 2);
		}
		int num3 = 0;
		foreach (int cut in sortedSet)
		{
			await _inner.WriteAsync(buffer.Slice(num3, cut - num3), ct).ConfigureAwait(continueOnCapturedContext: false);
			await _inner.FlushAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			if (_interFragmentDelayMs > 0)
			{
				await Task.Delay(_interFragmentDelayMs, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			num3 = cut;
		}
		await _inner.WriteAsync(buffer.Slice(num3, buffer.Length - num3), ct).ConfigureAwait(continueOnCapturedContext: false);
		await _inner.FlushAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private int FindSniSplitPoint(ReadOnlySpan<byte> hello)
	{
		byte[] sniHostBytes = _sniHostBytes;
		if (sniHostBytes == null || sniHostBytes.Length < 4 || hello.Length < sniHostBytes.Length)
		{
			return -1;
		}
		int num = hello.IndexOf(sniHostBytes);
		if (num < 0)
		{
			return -1;
		}
		return num + sniHostBytes.Length / 2;
	}

	public override void Flush()
	{
		_inner.Flush();
	}

	public override Task FlushAsync(CancellationToken ct)
	{
		return _inner.FlushAsync(ct);
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		return _inner.Read(buffer, offset, count);
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
	{
		return _inner.ReadAsync(buffer, offset, count, ct);
	}

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default(CancellationToken))
	{
		return _inner.ReadAsync(buffer, ct);
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		throw new NotSupportedException();
	}

	public override void SetLength(long value)
	{
		throw new NotSupportedException();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_inner.Dispose();
		}
		base.Dispose(disposing);
	}

	public override async ValueTask DisposeAsync()
	{
		await _inner.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
		await base.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
	}
}
