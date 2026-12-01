using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class RpfTocPeek
{
	private sealed class ZeroTailStream : Stream
	{
		private readonly byte[] _head;

		private readonly long _length;

		private long _position;

		public override bool CanRead => true;

		public override bool CanSeek => true;

		public override bool CanWrite => false;

		public override long Length => _length;

		public override long Position
		{
			get
			{
				return _position;
			}
			set
			{
				_position = value;
			}
		}

		public ZeroTailStream(byte[] head, long length)
		{
			_head = head;
			_length = length;
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			int num = (int)Math.Max(0L, Math.Min(count, _length - _position));
			for (int i = 0; i < num; i++)
			{
				long num2 = _position + i;
				buffer[offset + i] = (byte)((num2 < _head.Length) ? _head[num2] : 0);
			}
			_position += num;
			return num;
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			_position = origin switch
			{
				SeekOrigin.Begin => offset, 
				SeekOrigin.Current => _position + offset, 
				_ => _length + offset, 
			};
			return _position;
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

	private const uint Ident = 1380992567u;

	public static long TocLength(ReadOnlySpan<byte> head)
	{
		if (head.Length < 16 || BinaryPrimitives.ReadUInt32LittleEndian(head) != 1380992567)
		{
			return -1L;
		}
		return 16 + 16L * (long)BinaryPrimitives.ReadUInt32LittleEndian(head.Slice(4)) + BinaryPrimitives.ReadUInt32LittleEndian(head.Slice(8));
	}

	public static bool? RootHasFile(byte[] head, string archiveName, long archiveLength, string fileName)
	{
		long num = TocLength(head);
		if (num < 0 || head.Length < num || archiveLength < num)
		{
			return null;
		}
		try
		{
			using ZeroTailStream fileStream = new ZeroTailStream(head, archiveLength);
			using RageArchive7 rageArchive = new RageArchive7(fileStream, leaveOpen: true);
			byte[] ngKey = null;
			byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
			if (pC_NG_KEYS != null && pC_NG_KEYS.Length > 0)
			{
				ngKey = pC_NG_KEYS[(uint)((int)GTA5Hash.CalculateHash(archiveName) + (int)archiveLength + 61) % 101u];
			}
			rageArchive.ReadHeader(GTA5Constants.PC_AES_KEY, ngKey);
			return rageArchive.Root.Files.Any((IRageArchiveEntry7 f) => string.Equals(f.Name, fileName, StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return null;
		}
	}
}
