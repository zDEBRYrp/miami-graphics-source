using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Text.Json;

namespace MiamiGraphics.Core.Native;

internal sealed class MgCoreWire
{
	public const int MaxHeader = 16777216;

	public const int MaxBlob = 1073741824;

	private readonly Stream _in;

	private readonly Stream _out;

	private readonly object _writeGate = new object();

	private readonly byte[] _head = new byte[8];

	public MgCoreWire(Stream input, Stream output)
	{
		_in = input;
		_out = output;
	}

	public void Send(Action<Utf8JsonWriter> header, ReadOnlySpan<byte> blob = default(ReadOnlySpan<byte>))
	{
		ArrayBufferWriter<byte> arrayBufferWriter = new ArrayBufferWriter<byte>(256);
		using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(arrayBufferWriter))
		{
			utf8JsonWriter.WriteStartObject();
			header(utf8JsonWriter);
			utf8JsonWriter.WriteEndObject();
		}
		byte[] array = new byte[8 + arrayBufferWriter.WrittenCount + blob.Length];
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(0, 4), arrayBufferWriter.WrittenCount);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4, 4), blob.Length);
		arrayBufferWriter.WrittenSpan.CopyTo(array.AsSpan(8));
		blob.CopyTo(array.AsSpan(8 + arrayBufferWriter.WrittenCount));
		lock (_writeGate)
		{
			_out.Write(array, 0, array.Length);
			_out.Flush();
		}
	}

	public MgCoreFrame? Receive()
	{
		int num;
		for (int i = 0; i < 8; i += num)
		{
			num = _in.Read(_head, i, 8 - i);
			if (num <= 0)
			{
				if (i == 0)
				{
					return null;
				}
				throw new EndOfStreamException("канал исполнителя закрылся посреди кадра");
			}
		}
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(_head.AsSpan(0, 4));
		int num3 = BinaryPrimitives.ReadInt32LittleEndian(_head.AsSpan(4, 4));
		if (num2 <= 0 || num2 > 16777216 || num3 < 0 || num3 > 1073741824)
		{
			throw new InvalidDataException($"битый кадр исполнителя: заголовок {num2}, данные {num3}");
		}
		byte[] array = new byte[num2];
		_in.ReadExactly(array);
		byte[] array2 = ((num3 == 0) ? Array.Empty<byte>() : new byte[num3]);
		if (num3 > 0)
		{
			_in.ReadExactly(array2);
		}
		JsonDocument jsonDocument = JsonDocument.Parse(array);
		if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
		{
			jsonDocument.Dispose();
			throw new InvalidDataException("заголовок кадра исполнителя - не объект");
		}
		return new MgCoreFrame(jsonDocument, array2);
	}
}
