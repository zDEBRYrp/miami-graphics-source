using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public sealed class ResourceTextures
{
	private readonly List<TexRef> _textures;

	private readonly List<(string Name, string Reason)> _skipped;

	public Rsc7Resource Resource { get; }

	public string FileName { get; }

	public IReadOnlyList<TexRef> Textures => _textures;

	public IReadOnlyList<(string Name, string Reason)> Skipped => _skipped;

	public bool Changed { get; private set; }

	private ResourceTextures(Rsc7Resource res, string fileName, List<TexRef> textures, List<(string, string)> skipped)
	{
		Resource = res;
		FileName = fileName;
		_textures = textures;
		_skipped = skipped;
		foreach (TexRef texture in _textures)
		{
			texture.Owner = this;
		}
	}

	public static ResourceTextures Open(byte[] rsc7, string fileName)
	{
		return Open(Rsc7Resource.Open(rsc7), fileName);
	}

	public static ResourceTextures Open(Rsc7Resource res, string fileName)
	{
		string text = Path.GetExtension(fileName ?? "").TrimStart('.').ToLowerInvariant();
		(List<KeyValuePair<long, IResourceBlock>> Pool, List<long> Bounds) tuple = ReadPool(res, text, fileName ?? "");
		List<KeyValuePair<long, IResourceBlock>> item = tuple.Pool;
		List<long> item2 = tuple.Bounds;
		List<(string, string)> list = new List<(string, string)>();
		Dictionary<long, TexRef> dictionary = new Dictionary<long, TexRef>();
		foreach (var (pointer, resourceBlock2) in item)
		{
			if (!(resourceBlock2 is Texture { DataPointer: not 0uL, Name: var text2 } texture))
			{
				continue;
			}
			if (text2 == null)
			{
				text2 = "";
			}
			string text3 = text2;
			if (texture.Width == 0 || texture.Height == 0 || texture.Levels == 0)
			{
				list.Add((text3, "пустой размер"));
				continue;
			}
			TexFormat texFormat = TextureCodec.FormatOf((uint)texture.Format);
			if (texFormat == TexFormat.Unknown)
			{
				list.Add((text3, $"формат 0x{(uint)texture.Format:X}"));
				continue;
			}
			int num2 = (TextureCodec.IsBlock(texFormat) ? (Math.Max(1, (texture.Width + 3) / 4) * TextureCodec.BlockBytes(texFormat)) : 0);
			int num3 = (TextureCodec.IsBlock(texFormat) ? (num2 / 4) : (texture.Width * TextureCodec.PixelBytes(texFormat)));
			if (texture.Stride != 0 && texture.Stride != num3 && texture.Stride != num2)
			{
				list.Add((text3, $"stride {texture.Stride}, ждали {num3}"));
				continue;
			}
			long num4 = res.Offset(texture.DataPointer);
			if (num4 < 0)
			{
				list.Add((text3, "указатель данных вне ресурса"));
				continue;
			}
			LevelSpan[] array = TextureCodec.Spans(texFormat, texture.Width, texture.Height, texture.Levels);
			int num5 = array.Sum((LevelSpan s) => s.Bytes);
			if (num4 + num5 > res.Data.Length)
			{
				list.Add((text3, "байты за краем ресурса"));
			}
			else if (!dictionary.ContainsKey(num4))
			{
				dictionary[num4] = new TexRef
				{
					Name = text3,
					Format = texFormat,
					FormatCode = (uint)texture.Format,
					Width = texture.Width,
					Height = texture.Height,
					Levels = texture.Levels,
					Stride = texture.Stride,
					StructAt = res.Offset((ulong)pointer),
					DataAt = num4,
					Bytes = num5,
					Writable = num5,
					Spans = array
				};
			}
		}
		List<TexRef> textures = dictionary.Values.OrderBy((TexRef t) => t.DataAt).ToList();
		AssignOwnership(textures, item2, res.Data.Length, text != "ytd");
		return new ResourceTextures(res, fileName ?? "", textures, list);
	}

	internal static void AssignOwnership(IReadOnlyList<TexRef> textures, IReadOnlyCollection<long> boundaries, long dataLength, bool capUntracked)
	{
		long[] array = (from b in boundaries.Distinct()
			orderby b
			select b).ToArray();
		foreach (TexRef texture in textures)
		{
			int num = Array.BinarySearch(array, texture.DataAt + 1);
			if (num < 0)
			{
				num = ~num;
			}
			long num2;
			if (num < array.Length)
			{
				num2 = array[num] - texture.DataAt;
			}
			else
			{
				num2 = dataLength - texture.DataAt;
				if (capUntracked)
				{
					num2 = Math.Min(num2, CodeWalkerAllocation(texture));
				}
			}
			texture.Writable = (int)Math.Max(0L, Math.Min(texture.Bytes, num2));
		}
	}

	internal static long CodeWalkerAllocation(TexRef t)
	{
		if (t.Stride <= 0)
		{
			return t.Bytes;
		}
		long num = 0L;
		long num2 = (long)t.Stride * (long)t.Height;
		for (int i = 0; i < t.Levels; i++)
		{
			num += num2;
			num2 /= 4;
		}
		return (num + 15) & -16;
	}

	private static (List<KeyValuePair<long, IResourceBlock>> Pool, List<long> Bounds) ReadPool(Rsc7Resource res, string ext, string fileName)
	{
		bool flag;
		switch (ext)
		{
		case "ytd":
		case "ydr":
		case "ydd":
		case "yft":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return (Pool: new List<KeyValuePair<long, IResourceBlock>>(), Bounds: new List<long>());
		}
		ResourceDataReader resourceDataReader = new ResourceDataReader(res.Entry(fileName), res.Data)
		{
			IsGen9 = false
		};
		try
		{
			switch (ext)
			{
			case "ytd":
				resourceDataReader.ReadBlock<TextureDictionary>(Array.Empty<object>());
				break;
			case "ydr":
				resourceDataReader.ReadBlock<Drawable>(Array.Empty<object>());
				break;
			case "ydd":
				resourceDataReader.ReadBlock<DrawableDictionary>(Array.Empty<object>());
				break;
			case "yft":
				resourceDataReader.ReadBlock<FragType>(Array.Empty<object>());
				break;
			}
		}
		catch (Exception ex)
		{
			throw new InvalidDataException($"{fileName}: ресурс не читается ({ex.GetType().Name}: {ex.Message}).", ex);
		}
		List<KeyValuePair<long, IResourceBlock>> list = resourceDataReader.blockPool.ToList();
		List<long> bounds = new List<long>(list.Count + resourceDataReader.arrayPool.Count);
		foreach (var (pointer, resourceBlock2) in list)
		{
			Add(pointer);
			if (resourceBlock2 is Texture { DataPointer: not 0uL } texture)
			{
				Add((long)texture.DataPointer);
			}
		}
		foreach (long key in resourceDataReader.arrayPool.Keys)
		{
			Add(key);
		}
		return (Pool: list, Bounds: bounds);
		void Add(long pointer2)
		{
			long num2 = res.Offset((ulong)pointer2);
			if (num2 >= 0)
			{
				bounds.Add(num2);
			}
		}
	}

	public IEnumerable<TexRef> FindAll(string name)
	{
		return _textures.Where((TexRef t) => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
	}

	public TexRef? Find(string name)
	{
		return FindAll(name).FirstOrDefault();
	}

	public ReadOnlySpan<byte> Payload(TexRef t)
	{
		return Resource.Data.AsSpan((int)t.DataAt, t.Bytes);
	}

	public byte[] PayloadCopy(TexRef t)
	{
		return Payload(t).ToArray();
	}

	public int Patch(string name, ReadOnlySpan<byte> payload)
	{
		int num = 0;
		foreach (TexRef item in FindAll(name).ToList())
		{
			Patch(item, payload);
			num++;
		}
		if (num == 0)
		{
			throw new InvalidOperationException(FileName + ": нет текстуры " + name + ".");
		}
		return num;
	}

	public void Patch(TexRef t, ReadOnlySpan<byte> payload)
	{
		if (t.Owner != this)
		{
			throw new ArgumentException("Текстура из другого ресурса.", "t");
		}
		if (payload.Length != t.Bytes)
		{
			throw new InvalidOperationException($"{FileName}: текстура {t.Name}: {payload.Length} байт вместо {t.Bytes}.");
		}
		if (t.Writable < t.Spans[0].Bytes)
		{
			throw new InvalidOperationException(FileName + ": текстура " + t.Name + " перекрыта соседней уже на первом уровне.");
		}
		Span<byte> destination = Resource.Data.AsSpan((int)t.DataAt, t.Bytes);
		if (t.Writable < t.Bytes && !payload.Slice(t.Writable).SequenceEqual(destination.Slice(t.Writable)) && !IsFlat(payload, t.Spans))
		{
			throw new InvalidOperationException(FileName + ": текстура " + t.Name + " делит байты с соседней, на месте можно только ровный цвет.");
		}
		if (!payload.Slice(0, t.Writable).SequenceEqual(destination.Slice(0, t.Writable)))
		{
			payload.Slice(0, t.Writable).CopyTo(destination);
			Changed = true;
		}
	}

	private static bool IsFlat(ReadOnlySpan<byte> payload, IReadOnlyList<LevelSpan> spans)
	{
		int bytes = spans[0].Bytes;
		foreach (LevelSpan span in spans)
		{
			for (int i = 0; i < span.Bytes; i++)
			{
				if (payload[span.Offset + i] != payload[i % bytes])
				{
					return false;
				}
			}
		}
		return true;
	}

	public byte[] Finish(int level = 6)
	{
		return Resource.Finish(level);
	}
}
