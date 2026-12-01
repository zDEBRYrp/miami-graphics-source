using System;
using System.IO;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed class WindowStream : Stream
{
	private readonly Stream _base;

	private readonly long _offset;

	private readonly long _length;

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
			if (value < 0)
			{
				throw new ArgumentOutOfRangeException("value");
			}
			_pos = value;
		}
	}

	public WindowStream(Stream baseStream, long offset, long length)
	{
		_base = baseStream;
		_offset = offset;
		_length = length;
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		long num = _length - _pos;
		if (num <= 0)
		{
			return 0;
		}
		if (count > num)
		{
			count = (int)num;
		}
		_base.Position = _offset + _pos;
		int num2 = _base.Read(buffer, offset, count);
		_pos += num2;
		return num2;
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		return Position = origin switch
		{
			SeekOrigin.Begin => offset, 
			SeekOrigin.Current => _pos + offset, 
			_ => _length + offset, 
		};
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

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_base.Dispose();
		}
		base.Dispose(disposing);
	}
}
