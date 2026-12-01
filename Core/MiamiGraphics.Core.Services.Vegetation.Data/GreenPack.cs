using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

public sealed class GreenPack : IDisposable
{
	private sealed record Entry(string Name, string Format, int Width, int Height, int Levels, bool Green, int Size, long Offset, int Length, string Sha256);

	public const int SupportedVersion = 1;

	private static readonly byte[] Magic = "MGVP"u8.ToArray();

	private readonly SafeFileHandle _handle;

	private readonly long _base;

	private readonly Entry[] _images;

	private readonly Dictionary<string, Entry> _stubs;

	private bool _disposed;

	public string Path { get; }

	public int Version { get; }

	public string Source { get; }

	public int Count => _images.Length;

	public IReadOnlyCollection<string> StubNames => _stubs.Keys;

	private GreenPack(string path, SafeFileHandle handle, int version, string source, long @base, Entry[] images, Dictionary<string, Entry> stubs)
	{
		Path = path;
		_handle = handle;
		Version = version;
		Source = source;
		_base = @base;
		_images = images;
		_stubs = stubs;
	}

	public static GreenPack OpenDir(string dir)
	{
		return Open(VegetationData.GreenPath(dir));
	}

	public static GreenPack Open(string path)
	{
		SafeFileHandle safeFileHandle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.None, 0L);
		try
		{
			long length = RandomAccess.GetLength(safeFileHandle);
			byte[] array = new byte[12];
			if (length < array.Length || RandomAccess.Read(safeFileHandle, array, 0L) != array.Length || !array.AsSpan(0, 4).SequenceEqual(Magic))
			{
				throw new InvalidDataException("Склад зелени повреждён: нет метки MGVP.");
			}
			int num = BitConverter.ToInt32(array, 4);
			if (num != 1)
			{
				throw new InvalidDataException($"Склад зелени версии {num}, лаунчер знает {1}.");
			}
			int num2 = BitConverter.ToInt32(array, 8);
			if (num2 <= 0 || 12L + (long)num2 > length)
			{
				throw new InvalidDataException("Склад зелени повреждён: индекс.");
			}
			byte[] array2 = new byte[num2];
			if (RandomAccess.Read(safeFileHandle, array2, 12L) != num2)
			{
				throw new InvalidDataException("Склад зелени повреждён: индекс.");
			}
			long num3 = 12L + (long)num2;
			using JsonDocument jsonDocument = JsonDocument.Parse(array2);
			JsonElement rootElement = jsonDocument.RootElement;
			string source = (rootElement.TryGetProperty("source", out var value) ? (value.GetString() ?? "") : "");
			List<Entry> list = new List<Entry>();
			int num4 = 0;
			foreach (JsonElement item in rootElement.GetProperty("images").EnumerateArray())
			{
				Entry entry = new Entry($"img-{num4++}", item.GetProperty("format").GetString() ?? "", item.GetProperty("width").GetInt32(), item.GetProperty("height").GetInt32(), item.GetProperty("levels").GetInt32(), item.GetProperty("green").GetBoolean(), item.GetProperty("size").GetInt32(), item.GetProperty("offset").GetInt64(), item.GetProperty("length").GetInt32(), item.GetProperty("sha256").GetString() ?? "");
				Validate(entry, num3, length);
				if (entry.Size != MipBytes(entry.Format, entry.Width, entry.Height, entry.Levels))
				{
					throw new InvalidDataException($"Склад зелени: {entry.Name} {entry.Size} байт не совпадает с цепочкой mip.");
				}
				list.Add(entry);
			}
			Dictionary<string, Entry> dictionary = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
			if (rootElement.TryGetProperty("stubs", out var value2))
			{
				foreach (JsonElement item2 in value2.EnumerateArray())
				{
					Entry entry2 = new Entry(item2.GetProperty("name").GetString() ?? "", "", 0, 0, 0, Green: false, item2.GetProperty("size").GetInt32(), item2.GetProperty("offset").GetInt64(), item2.GetProperty("length").GetInt32(), item2.GetProperty("sha256").GetString() ?? "");
					Validate(entry2, num3, length);
					dictionary[entry2.Name] = entry2;
				}
			}
			return new GreenPack(path, safeFileHandle, num, source, num3, list.ToArray(), dictionary);
		}
		catch
		{
			safeFileHandle.Dispose();
			throw;
		}
	}

	public VegImageInfo Info(int index)
	{
		Entry entry = EntryAt(index);
		return new VegImageInfo(index, entry.Format, entry.Width, entry.Height, entry.Levels, entry.Green);
	}

	public GreenImage Image(int index)
	{
		Entry entry = EntryAt(index);
		byte[] payload = ReadBlob(entry);
		return new GreenImage
		{
			Index = index,
			Format = entry.Format,
			Width = entry.Width,
			Height = entry.Height,
			Levels = entry.Levels,
			Green = entry.Green,
			Sha256 = entry.Sha256,
			Payload = payload
		};
	}

	public byte[]? Stub(string name)
	{
		if (!_stubs.TryGetValue(name, out Entry value))
		{
			return null;
		}
		return ReadBlob(value);
	}

	public static int BlockBytes(string format, int width, int height)
	{
		int num = Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4);
		switch (format)
		{
		case "DXT1":
		case "ATI1":
			return num * 8;
		case "DXT3":
		case "DXT5":
		case "ATI2":
		case "BC7":
			return num * 16;
		default:
			throw new NotSupportedException("Склад зелени: формат " + format + ".");
		}
	}

	public static int MipBytes(string format, int width, int height, int levels)
	{
		int num = 0;
		for (int i = 0; i < levels; i++)
		{
			num += BlockBytes(format, Math.Max(1, width >> i), Math.Max(1, height >> i));
		}
		return num;
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_handle.Dispose();
		}
	}

	private Entry EntryAt(int index)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if ((uint)index >= (uint)_images.Length)
		{
			throw new ArgumentOutOfRangeException("index", index, $"в складе {_images.Length} картинок");
		}
		return _images[index];
	}

	private byte[] ReadBlob(Entry e)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		byte[] array = new byte[e.Length];
		if (RandomAccess.Read(_handle, array, _base + e.Offset) != e.Length)
		{
			throw new InvalidDataException("Склад зелени обрезан: " + e.Name + ".");
		}
		byte[] array2 = new byte[e.Size];
		using (DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress))
		{
			int i;
			int num;
			for (i = 0; i < array2.Length; i += num)
			{
				num = deflateStream.Read(array2, i, array2.Length - i);
				if (num == 0)
				{
					break;
				}
			}
			if (i != array2.Length || deflateStream.ReadByte() != -1)
			{
				throw new InvalidDataException("Склад зелени: " + e.Name + " не того размера.");
			}
		}
		if (!string.Equals(Convert.ToHexString(SHA256.HashData(array2)).ToLowerInvariant(), e.Sha256, StringComparison.Ordinal))
		{
			throw new InvalidDataException("Склад зелени: " + e.Name + " повреждён (sha256).");
		}
		return array2;
	}

	private static void Validate(Entry e, long @base, long fileLength)
	{
		if (e.Offset < 0 || e.Length <= 0 || e.Size <= 0 || @base + e.Offset + e.Length > fileLength || e.Sha256.Length != 64)
		{
			throw new InvalidDataException("Склад зелени повреждён: запись " + e.Name + ".");
		}
	}

	public override string ToString()
	{
		return $"{(global::System.IO.Path.GetFileName(Path))}: {Count} картинок, {_stubs.Count} пустышек";
	}
}
