using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace MiamiGraphics.Core.Elevation;

public static class BrokerProtocol
{
	public const int MaxFrameBytes = 65536;

	public const string PipePrefix = "MiamiGraphics.Elevated.";

	public const string ModeFlag = "--elevated-broker";

	public const string ParentPrefix = "--parent=";

	public const string PipeArgPrefix = "--pipe=";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		MaxDepth = 4
	};

	public static string NewPipeName(int parentPid)
	{
		return "MiamiGraphics.Elevated." + parentPid.ToString(CultureInfo.InvariantCulture) + "." + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
	}

	public static bool IsValidPipeName(string? name)
	{
		if (string.IsNullOrEmpty(name) || name.Length > 128 || !name.StartsWith("MiamiGraphics.Elevated.", StringComparison.Ordinal))
		{
			return false;
		}
		ReadOnlySpan<char> readOnlySpan = name.AsSpan("MiamiGraphics.Elevated.".Length);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			char c = readOnlySpan[i];
			if (!char.IsAsciiDigit(c) && (c < 'a' || c > 'f') && c != '.')
			{
				return false;
			}
		}
		return true;
	}

	public static void WriteRequest(Stream s, BrokerRequest r)
	{
		WriteFrame(s, JsonSerializer.SerializeToUtf8Bytes(r, Json));
	}

	public static void WriteResponse(Stream s, BrokerResponse r)
	{
		WriteFrame(s, JsonSerializer.SerializeToUtf8Bytes(r, Json));
	}

	public static BrokerRequest? ReadRequest(Stream s)
	{
		byte[] array = ReadFrame(s);
		if (array == null)
		{
			return null;
		}
		return JsonSerializer.Deserialize<BrokerRequest>(array, Json) ?? throw new InvalidDataException("пустой запрос");
	}

	public static BrokerResponse ReadResponse(Stream s)
	{
		return JsonSerializer.Deserialize<BrokerResponse>(ReadFrame(s) ?? throw new EndOfStreamException("помощник закрыл канал"), Json) ?? throw new InvalidDataException("пустой ответ");
	}

	public static void WriteFrame(Stream s, byte[] body)
	{
		if (body.Length > 65536)
		{
			throw new InvalidDataException($"кадр {body.Length} байт больше потолка {65536}");
		}
		Span<byte> destination = stackalloc byte[4];
		BinaryPrimitives.WriteInt32LittleEndian(destination, body.Length);
		byte[] array = new byte[4 + body.Length];
		destination.CopyTo(array);
		body.CopyTo(array, 4);
		s.Write(array, 0, array.Length);
		s.Flush();
	}

	public static byte[]? ReadFrame(Stream s)
	{
		byte[] array = new byte[4];
		int num = ReadFull(s, array);
		if (num == 0)
		{
			return null;
		}
		if (num < 4)
		{
			throw new EndOfStreamException("обрыв в заголовке кадра");
		}
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(array);
		if (num2 < 0 || num2 > 65536)
		{
			throw new InvalidDataException($"длина кадра {num2} вне 0..{65536}");
		}
		byte[] array2 = new byte[num2];
		if (ReadFull(s, array2) < num2)
		{
			throw new EndOfStreamException("обрыв в теле кадра");
		}
		return array2;
	}

	private static int ReadFull(Stream s, byte[] buf)
	{
		int i;
		int num;
		for (i = 0; i < buf.Length; i += num)
		{
			num = s.Read(buf, i, buf.Length - i);
			if (num <= 0)
			{
				break;
			}
		}
		return i;
	}

	internal static string Describe(BrokerRequest r)
	{
		return r.Op + ((r.Arg == null) ? "" : ("(" + ((r.Arg.Length > 64) ? (r.Arg.Substring(0, 64) + "…") : r.Arg) + ")"));
	}
}
