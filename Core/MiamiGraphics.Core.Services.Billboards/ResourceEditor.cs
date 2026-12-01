using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class ResourceEditor
{
	private readonly record struct ShaderSlot(uint Hash, int DataType, int Offset);

	private const uint Rsc7Magic = 927159122u;

	private const long SystemBase = 1342177280L;

	private const long GraphicsBase = 1610612736L;

	private const int BigData = 8388608;

	private readonly byte[] _original;

	private readonly byte[] _header;

	private readonly byte[] _data;

	private readonly List<ResTexture> _textures;

	private readonly List<List<ShaderSlot>> _shaders;

	public string FileName { get; }

	public IReadOnlyList<ResTexture> Textures => _textures;

	public bool Changed { get; private set; }

	public int ShaderCount => _shaders.Count;

	public int DataLength => _data.Length;

	private ResourceEditor(string fileName, byte[] original, byte[] header, byte[] data, List<ResTexture> textures, List<List<ShaderSlot>> shaders)
	{
		FileName = fileName;
		_original = original;
		_header = header;
		_data = data;
		_textures = textures;
		_shaders = shaders;
	}

	public static ResourceEditor Open(byte[] rsc7, string fileName)
	{
		if (rsc7 == null || rsc7.Length <= 16 || BinaryPrimitives.ReadUInt32LittleEndian(rsc7) != 927159122)
		{
			throw new InvalidDataException(fileName + ": не ресурс RSC7.");
		}
		string text = Path.GetExtension(fileName).ToLowerInvariant();
		bool flag;
		switch (text)
		{
		case ".ytd":
		case ".ydr":
		case ".ydd":
		case ".yft":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			throw new InvalidDataException(fileName + ": правка на месте понимает только .ytd, .ydr, .ydd и .yft.");
		}
		byte[] array = rsc7.AsSpan(0, 16).ToArray();
		byte[] array2;
		try
		{
			array2 = Inflate(rsc7, 16);
		}
		catch (Exception ex)
		{
			throw new InvalidDataException(fileName + ": данные ресурса не разжимаются (" + ex.Message + ").", ex);
		}
		byte[] data = array.ToArray();
		RpfResourceFileEntry rpfResourceFileEntry = RpfFile.CreateResourceFileEntry(ref data, 0u);
		rpfResourceFileEntry.Name = Path.GetFileName(fileName);
		rpfResourceFileEntry.NameLower = rpfResourceFileEntry.Name.ToLowerInvariant();
		int systemSize = rpfResourceFileEntry.SystemSize;
		int graphicsSize = rpfResourceFileEntry.GraphicsSize;
		if (systemSize < 0 || graphicsSize < 0 || (long)systemSize + (long)graphicsSize > array2.Length)
		{
			throw new InvalidDataException($"{fileName}: страницы заголовка ({systemSize}+{graphicsSize}) больше данных ({array2.Length}).");
		}
		List<Texture> list = new List<Texture>();
		List<List<ShaderSlot>> list2 = new List<List<ShaderSlot>>();
		try
		{
			switch (text)
			{
			case ".ytd":
			{
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(array2, rpfResourceFileEntry);
				if (ytdFile.TextureDict == null)
				{
					throw new InvalidDataException("словарь текстур не прочитан");
				}
				Texture[] array10 = ytdFile.TextureDict.Textures?.data_items;
				if (array10 != null)
				{
					list.AddRange(array10.Where((Texture t) => t != null));
				}
				break;
			}
			case ".ydr":
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(array2, rpfResourceFileEntry);
				if (ydrFile.Drawable == null)
				{
					throw new InvalidDataException("модель не прочитана");
				}
				ShaderGroup shaderGroup = ydrFile.Drawable.ShaderGroup;
				Texture[] array5 = shaderGroup?.TextureDictionary?.Textures?.data_items;
				if (array5 != null)
				{
					list.AddRange(array5.Where((Texture t) => t != null));
				}
				ShaderFX[] array6 = shaderGroup?.Shaders?.data_items;
				if (array6 != null)
				{
					ShaderFX[] array7 = array6;
					foreach (ShaderFX shader in array7)
					{
						list2.Add(SlotsOf(shader, array2, systemSize));
					}
				}
				break;
			}
			case ".yft":
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(array2, rpfResourceFileEntry);
				if (yftFile.Fragment == null)
				{
					throw new InvalidDataException("фрагмент не прочитан");
				}
				DrawableBase[] array8 = new DrawableBase[2]
				{
					yftFile.Fragment.Drawable,
					yftFile.Fragment.DrawableCloth
				};
				for (int i = 0; i < array8.Length; i++)
				{
					Texture[] array9 = array8[i]?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
					if (array9 != null)
					{
						list.AddRange(array9.Where((Texture t) => t != null));
					}
				}
				break;
			}
			default:
			{
				YddFile yddFile = new YddFile();
				yddFile.Load(array2, rpfResourceFileEntry);
				Drawable[] array3 = yddFile.DrawableDict?.Drawables?.data_items ?? throw new InvalidDataException("словарь моделей не прочитан");
				for (int i = 0; i < array3.Length; i++)
				{
					Texture[] array4 = array3[i]?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
					if (array4 != null)
					{
						list.AddRange(array4.Where((Texture t) => t != null));
					}
				}
				break;
			}
			}
		}
		catch (InvalidDataException ex2)
		{
			throw new InvalidDataException(fileName + ": " + ex2.Message + ".", ex2);
		}
		catch (Exception ex3)
		{
			throw new InvalidDataException(fileName + ": ресурс не разобрался (" + ex3.Message + ").", ex3);
		}
		SortedDictionary<int, ResTexture> sortedDictionary = new SortedDictionary<int, ResTexture>();
		foreach (Texture item in list)
		{
			byte[] array11 = item.Data?.FullData;
			if (array11 != null && array11.Length != 0)
			{
				long num = DataOffsetOf(item.DataPointer, systemSize);
				if (num < 0 || num + array11.Length > array2.Length)
				{
					throw new InvalidDataException($"{fileName}: текстура {item.Name} указывает за пределы данных (0x{item.DataPointer:X}).");
				}
				if (!array2.AsSpan((int)num, array11.Length).SequenceEqual(array11))
				{
					throw new InvalidDataException($"{fileName}: байты текстуры {item.Name} не совпали со сверкой по месту 0x{item.DataPointer:X}.");
				}
				if (!sortedDictionary.ContainsKey((int)num))
				{
					sortedDictionary[(int)num] = Describe(item, (int)num, array11.Length, array2.Length);
				}
			}
		}
		List<ResTexture> list3 = sortedDictionary.Values.ToList();
		for (int num2 = 0; num2 < list3.Count; num2++)
		{
			ResTexture resTexture = list3[num2];
			resTexture.Writable = ((num2 + 1 < list3.Count) ? Math.Min(resTexture.Bytes, list3[num2 + 1].DataOffset - resTexture.DataOffset) : resTexture.Bytes);
		}
		return new ResourceEditor(fileName, rsc7, array, array2, list3, list2);
	}

	private static long DataOffsetOf(ulong pointer, int systemSize)
	{
		if ((pointer & 0x50000000) == 1342177280)
		{
			return (long)pointer & -1342177281L;
		}
		if ((pointer & 0x60000000) == 1610612736)
		{
			return (long)systemSize + (long)(pointer & 0xFFFFFFFF9FFFFFFFuL);
		}
		return -1L;
	}

	private static ResTexture Describe(Texture t, int offset, int bytes, int dataLength)
	{
		uint format = (uint)t.Format;
		ResTexFormat resTexFormat = t.Format switch
		{
			TextureFormat.D3DFMT_DXT1 => ResTexFormat.Dxt1, 
			TextureFormat.D3DFMT_DXT3 => ResTexFormat.Dxt3, 
			TextureFormat.D3DFMT_DXT5 => ResTexFormat.Dxt5, 
			TextureFormat.D3DFMT_A8R8G8B8 => ResTexFormat.A8R8G8B8, 
			TextureFormat.D3DFMT_A8B8G8R8 => ResTexFormat.A8B8G8R8, 
			_ => ResTexFormat.Other, 
		};
		int width = t.Width;
		int height = t.Height;
		int num = Math.Max(1, (int)t.Levels);
		int[] array = Array.Empty<int>();
		int[] array2 = Array.Empty<int>();
		if (resTexFormat != ResTexFormat.Other && width > 0 && height > 0)
		{
			array = new int[num];
			array2 = new int[num];
			int num2 = 0;
			for (int i = 0; i < num; i++)
			{
				int w = Math.Max(1, width >> i);
				int h = Math.Max(1, height >> i);
				array[i] = num2;
				array2[i] = BlockCodec.LevelBytes(resTexFormat, w, h);
				num2 += array2[i];
			}
			if (num2 > bytes && (long)offset + (long)num2 <= dataLength)
			{
				bytes = num2;
			}
			else if (num2 != bytes)
			{
				resTexFormat = ResTexFormat.Other;
				array = Array.Empty<int>();
				array2 = Array.Empty<int>();
			}
		}
		return new ResTexture
		{
			Name = (t.Name ?? ""),
			Format = resTexFormat,
			RawFormat = format,
			Width = width,
			Height = height,
			Levels = num,
			DataOffset = offset,
			Bytes = bytes,
			LevelOffsets = array,
			LevelBytes = array2
		};
	}

	private static List<ShaderSlot> SlotsOf(ShaderFX shader, byte[] data, int systemSize)
	{
		List<ShaderSlot> list = new List<ShaderSlot>();
		ShaderParametersBlock shaderParametersBlock = shader?.ParametersList;
		ShaderParameter[] array = shaderParametersBlock?.Parameters;
		if (array != null)
		{
			MetaName[] hashes = shaderParametersBlock.Hashes;
			if (hashes != null)
			{
				for (int i = 0; i < array.Length && i < hashes.Length; i++)
				{
					ShaderParameter shaderParameter = array[i];
					if (shaderParameter != null && shaderParameter.DataType != 0)
					{
						long num = DataOffsetOf(shaderParameter.DataPointer, systemSize);
						if (num >= 0 && num + 16L * (long)shaderParameter.DataType <= data.Length && (shaderParameter.DataType != 1 || !(shaderParameter.Data is Vector4 vector) || BitConverter.SingleToInt32Bits(vector.X) == BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan((int)num, 4))))
						{
							list.Add(new ShaderSlot((uint)hashes[i], shaderParameter.DataType, (int)num));
						}
					}
				}
				return list;
			}
		}
		return list;
	}

	public ResTexture? Find(string name)
	{
		return _textures.FirstOrDefault((ResTexture t) => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
	}

	public IReadOnlyList<ResTexture> FindAll(string name)
	{
		return _textures.Where((ResTexture t) => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
	}

	private void Own(ResTexture t)
	{
		if (t == null || !_textures.Contains(t))
		{
			throw new ArgumentException(FileName + ": текстура не из этого ресурса.", "t");
		}
	}

	public byte[] ReadPayload(ResTexture t)
	{
		Own(t);
		return _data.AsSpan(t.DataOffset, t.Bytes).ToArray();
	}

	public (byte[] Rgba, int Width, int Height) DecodeLevel(ResTexture t, int level)
	{
		Own(t);
		if (t.Format == ResTexFormat.Other)
		{
			throw new NotSupportedException($"{FileName}: текстура {t.Name} формата 0x{t.RawFormat:X} не читается.");
		}
		if (level < 0 || level >= t.Levels)
		{
			throw new ArgumentOutOfRangeException("level");
		}
		int num = Math.Max(1, t.Width >> level);
		int num2 = Math.Max(1, t.Height >> level);
		byte[] data = _data.AsSpan(t.DataOffset + t.LevelOffsets[level], t.LevelBytes[level]).ToArray();
		return (Rgba: BlockCodec.Decode(t.Format, data, num, num2), Width: num, Height: num2);
	}

	public void PatchTexture(ResTexture t, byte[] payload)
	{
		Own(t);
		if (payload == null || payload.Length != t.Bytes)
		{
			throw new InvalidOperationException($"{FileName}: текстура {t.Name}: {payload?.Length ?? 0} байт вместо {t.Bytes}.");
		}
		int num = ((t.LevelBytes.Length != 0) ? t.LevelBytes[0] : t.Bytes);
		if (t.Writable < num)
		{
			throw new InvalidOperationException(FileName + ": текстура " + t.Name + " перекрыта соседней уже на первом уровне.");
		}
		if (t.Writable < t.Bytes && !payload.AsSpan(t.Writable).SequenceEqual(_data.AsSpan(t.DataOffset + t.Writable, t.Bytes - t.Writable)) && !FlatColour(t, payload))
		{
			throw new InvalidOperationException(FileName + ": текстура " + t.Name + " делит байты с соседней, на месте туда можно только ровный цвет.");
		}
		Buffer.BlockCopy(payload, 0, _data, t.DataOffset, t.Writable);
		Changed = true;
	}

	private static bool FlatColour(ResTexture t, byte[] payload)
	{
		if (t.LevelBytes.Length == 0)
		{
			return false;
		}
		int num = t.LevelBytes[0];
		for (int i = 0; i < t.LevelBytes.Length; i++)
		{
			int num2 = t.LevelOffsets[i];
			for (int j = 0; j < t.LevelBytes[i]; j++)
			{
				if (payload[num2 + j] != payload[j % num])
				{
					return false;
				}
			}
		}
		return true;
	}

	private ShaderSlot? Slot(int shaderIndex, string paramName)
	{
		if (shaderIndex < 0 || shaderIndex >= _shaders.Count || string.IsNullOrEmpty(paramName))
		{
			return null;
		}
		uint num = JenkHash.GenHash(paramName.ToLowerInvariant());
		foreach (ShaderSlot item in _shaders[shaderIndex])
		{
			if (item.Hash == num)
			{
				return item;
			}
		}
		return null;
	}

	public float? GetShaderVectorX(int shaderIndex, string paramName)
	{
		ShaderSlot? shaderSlot = Slot(shaderIndex, paramName);
		if (shaderSlot.HasValue)
		{
			ShaderSlot valueOrDefault = shaderSlot.GetValueOrDefault();
			if (valueOrDefault.DataType == 1)
			{
				return BinaryPrimitives.ReadSingleLittleEndian(_data.AsSpan(valueOrDefault.Offset, 4));
			}
		}
		return null;
	}

	public bool SetShaderVectorX(int shaderIndex, string paramName, float x)
	{
		ShaderSlot? shaderSlot = Slot(shaderIndex, paramName);
		if (shaderSlot.HasValue)
		{
			ShaderSlot valueOrDefault = shaderSlot.GetValueOrDefault();
			if (valueOrDefault.DataType == 1)
			{
				BinaryPrimitives.WriteSingleLittleEndian(_data.AsSpan(valueOrDefault.Offset, 4), x);
				Changed = true;
				return true;
			}
		}
		return false;
	}

	public byte[] Finish()
	{
		if (!Changed)
		{
			return _original;
		}
		return Deflate(_header, _data);
	}

	internal static byte[] Inflate(byte[] rsc7, int offset)
	{
		using MemoryStream stream = new MemoryStream(rsc7, offset, rsc7.Length - offset, writable: false);
		using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream(Math.Max(1024, (rsc7.Length - offset) * 3));
		deflateStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	internal static byte[] Deflate(byte[] header, byte[] data)
	{
		CompressionLevel compressionLevel = ((data.Length <= 8388608) ? CompressionLevel.SmallestSize : CompressionLevel.Optimal);
		using MemoryStream memoryStream = new MemoryStream(data.Length / 3 + 64);
		memoryStream.Write(header, 0, 16);
		using (DeflateStream deflateStream = new DeflateStream(memoryStream, compressionLevel, leaveOpen: true))
		{
			deflateStream.Write(data, 0, data.Length);
		}
		return memoryStream.ToArray();
	}
}
