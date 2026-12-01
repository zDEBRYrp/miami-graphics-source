using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Native;

public static class MgNative
{
	private struct EncodeDesc
	{
		public unsafe byte* Pixels;

		public nuint PixelsLen;

		public uint Width;

		public uint Height;

		public uint Stride;

		public uint Order;

		public uint Format;

		public uint Quality;

		public uint Mips;

		public uint MipFlags;

		public float AlphaRef;

		public uint Work;
	}

	private struct DecodeDesc
	{
		public unsafe byte* Data;

		public nuint DataLen;

		public uint Width;

		public uint Height;

		public uint Format;

		public uint Order;

		public uint Work;

		public uint Reserved;
	}

	private struct ZipJob
	{
		public unsafe byte* Src;

		public nuint SrcLen;

		public unsafe byte* Dst;

		public nuint DstCap;

		public nuint Written;

		public int Status;

		public uint Reserved;
	}

	private struct Api
	{
		public uint Size;

		public uint AbiVersion;

		public unsafe byte* Version;

		public unsafe delegate* unmanaged<byte*, nuint, nuint> LastError;

		public unsafe delegate* unmanaged<uint, uint, uint, uint, nuint> TexBytes;

		public unsafe delegate* unmanaged<EncodeDesc*, byte*, nuint, nuint*, int> TexEncode;

		public unsafe delegate* unmanaged<DecodeDesc*, byte*, nuint, int> TexDecode;

		public unsafe delegate* unmanaged<nuint, nuint> DeflateBound;

		public unsafe delegate* unmanaged<int, byte*, nuint, byte*, nuint, nuint*, int> Deflate;

		public unsafe delegate* unmanaged<byte*, nuint, byte*, nuint, nuint*, int> Inflate;

		public unsafe delegate* unmanaged<int, ZipJob*, nuint, uint, int> DeflateMany;

		public unsafe delegate* unmanaged<ZipJob*, nuint, uint, int> InflateMany;
	}

	private const uint Abi = 1u;

	private const uint BackgroundBit = 65536u;

	private const int Ok = 0;

	private const int EArg = 1;

	private const int EFormat = 2;

	private const int ESpace = 3;

	private const int EData = 4;

	private static readonly Lazy<(nint api, string? version, string? why)> _lib = new Lazy<(nint, string, string)>(Load, LazyThreadSafetyMode.ExecutionAndPublication);

	private unsafe static Api* A => (Api*)_lib.Value.api;

	public static bool Available => _lib.Value.api != IntPtr.Zero;

	public static string? Version => _lib.Value.version;

	public static string? Unavailable => _lib.Value.why;

	private unsafe static (nint, string?, string?) Load()
	{
		if (Environment.GetEnvironmentVariable("MG_NATIVE") == "0")
		{
			return Fail("выключена (MG_NATIVE=0)");
		}
		string environmentVariable = Environment.GetEnvironmentVariable("MG_NATIVE_DLL");
		string text = ((environmentVariable != null && environmentVariable.Length > 0) ? environmentVariable : Path.Combine(AppContext.BaseDirectory, "mg_native.dll"));
		if (!File.Exists(text))
		{
			return Fail("нет " + text);
		}
		if (!NativeLibrary.TryLoad(text, out var handle))
		{
			return Fail("не загрузилась " + text);
		}
		if (!NativeLibrary.TryGetExport(handle, "mg_native_api", out var address))
		{
			return Fail("нет mg_native_api");
		}
		Api* ptr = ((delegate* unmanaged<uint, Api*>)address)(1u);
		if (ptr == null)
		{
			return Fail($"другая версия ABI (лаунчер ждёт {1u})");
		}
		if (ptr->Size < (uint)sizeof(Api))
		{
			return Fail($"таблица {ptr->Size} байт меньше {sizeof(Api)}");
		}
		string text2 = Marshal.PtrToStringUTF8((nint)ptr->Version);
		Console.WriteLine("[mg_native] " + text2 + ": " + text);
		return ((nint)ptr, text2, null);
		static (nint, string?, string?) Fail(string why)
		{
			Console.WriteLine("[mg_native] недоступна: " + why + " - кодеки на C#");
			return (IntPtr.Zero, null, why);
		}
	}

	private static uint Work()
	{
		if (!BackgroundWork.Active)
		{
			return 0u;
		}
		return 65538u;
	}

	private unsafe static string LastError()
	{
		Span<byte> span = stackalloc byte[1024];
		fixed (byte* ptr = span)
		{
			int length = (int)Math.Min(A->LastError(ptr, (nuint)span.Length), (ulong)span.Length);
			return Encoding.UTF8.GetString(span.Slice(0, length));
		}
	}

	private static Exception Error(int code, string what)
	{
		if (code != 4)
		{
			return new MgNativeException(code, $"mg_native {what} (код {code}): {LastError()}");
		}
		return new InvalidDataException("mg_native " + what + ": " + LastError());
	}

	public unsafe static int ChainBytes(BcFormat format, int width, int height, int mips)
	{
		if (!Available || width <= 0 || height <= 0 || mips <= 0)
		{
			return 0;
		}
		checked
		{
			return (int)A->TexBytes(unchecked((uint)format), (uint)width, (uint)height, (uint)mips);
		}
	}

	public static int MaxLevels(int width, int height)
	{
		return 32 - BitOperations.LeadingZeroCount((uint)Math.Max(width, height));
	}

	public unsafe static byte[]? TryEncode(ReadOnlySpan<byte> pixels, int width, int height, BcFormat format, int mips = 1, BcQuality quality = BcQuality.Normal, MipFilter filter = MipFilter.Box, float alphaRef = 0.5f, bool rgba = false, int stride = 0)
	{
		if (!Available || format == BcFormat.Bc2)
		{
			return null;
		}
		int num = ChainBytes(format, width, height, mips);
		if (num <= 0)
		{
			return null;
		}
		byte[] array = GC.AllocateUninitializedArray<byte>(num);
		fixed (byte* pixels2 = pixels)
		{
			fixed (byte* ptr = array)
			{
				EncodeDesc encodeDesc = new EncodeDesc
				{
					Pixels = pixels2,
					PixelsLen = (nuint)pixels.Length,
					Width = (uint)width,
					Height = (uint)height,
					Stride = (uint)stride,
					Order = (rgba ? 1u : 0u),
					Format = (uint)format,
					Quality = (uint)quality,
					Mips = (uint)mips,
					MipFlags = (uint)filter,
					AlphaRef = alphaRef,
					Work = Work()
				};
				nuint num3 = default;
				int num2 = A->TexEncode(&encodeDesc, ptr, (nuint)array.Length, &num3);
				switch (num2)
				{
				case 2:
					return null;
				default:
					throw Error(num2, $"кодирование BC{(uint)format} {width}x{height}");
				case 0:
					if ((int)num3 != array.Length)
					{
						return array[..(int)num3];
					}
					return array;
				}
			}
		}
	}

	public unsafe static bool TryDecode(BcFormat format, ReadOnlySpan<byte> data, int width, int height, Span<byte> pixels, bool rgba = false)
	{
		if (!Available)
		{
			return false;
		}
		if (pixels.Length < (long)width * (long)height * 4)
		{
			throw new ArgumentException($"пикселей {pixels.Length} байт на {width}x{height}");
		}
		fixed (byte* data2 = data)
		{
			fixed (byte* ptr = pixels)
			{
				DecodeDesc decodeDesc = new DecodeDesc
				{
					Data = data2,
					DataLen = (nuint)data.Length,
					Width = (uint)width,
					Height = (uint)height,
					Format = (uint)format,
					Order = (rgba ? 1u : 0u),
					Work = Work()
				};
				int num = A->TexDecode(&decodeDesc, ptr, (nuint)pixels.Length);
				return num switch
				{
					2 => false, 
					0 => true, 
					_ => throw Error(num, $"декодирование BC{(uint)format} {width}x{height}"), 
				};
			}
		}
	}

	public static byte[]? TryDecode(BcFormat format, ReadOnlySpan<byte> data, int width, int height, bool rgba = false)
	{
		if (!Available)
		{
			return null;
		}
		byte[] array = GC.AllocateUninitializedArray<byte>(checked(width * height * 4));
		if (!TryDecode(format, data, width, height, array, rgba))
		{
			return null;
		}
		return array;
	}

	public unsafe static byte[]? TryDeflate(ReadOnlySpan<byte> src, int level)
	{
		if (!Available)
		{
			return null;
		}
		byte[] array = GC.AllocateUninitializedArray<byte>(checked((int)A->DeflateBound((nuint)src.Length)));
		fixed (byte* ptr = src)
		{
			fixed (byte* ptr2 = array)
			{
				nuint num2 = default;
				int num = A->Deflate(level, ptr, (nuint)src.Length, ptr2, (nuint)array.Length, &num2);
				if (num != 0)
				{
					throw Error(num, $"сжатие {src.Length} байт");
				}
				return array[..(int)num2];
			}
		}
	}

	public unsafe static bool TryInflate(ReadOnlySpan<byte> src, Span<byte> dst)
	{
		if (!Available)
		{
			return false;
		}
		fixed (byte* ptr = src)
		{
			fixed (byte* ptr2 = dst)
			{
				nuint num2 = default;
				int num = A->Inflate(ptr, (nuint)src.Length, ptr2, (nuint)dst.Length, &num2);
				if (num != 0)
				{
					throw Error(num, $"распаковка в {dst.Length} байт");
				}
				return true;
			}
		}
	}

	public unsafe static byte[][]? TryDeflateMany(IReadOnlyList<byte[]> sources, int level)
	{
		if (!Available)
		{
			return null;
		}
		int count = sources.Count;
		byte[][] array = new byte[count][];
		List<GCHandle> list = new List<GCHandle>(count * 2);
		ZipJob[] array2 = new ZipJob[count];
		try
		{
			for (int i = 0; i < count; i++)
			{
				array[i] = GC.AllocateUninitializedArray<byte>(checked((int)A->DeflateBound((nuint)sources[i].Length)), pinned: true);
				GCHandle item = GCHandle.Alloc(sources[i], GCHandleType.Pinned);
				list.Add(item);
				array2[i] = new ZipJob
				{
					Src = (byte*)item.AddrOfPinnedObject(),
					SrcLen = (nuint)sources[i].Length,
					Dst = (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(array[i], 0),
					DstCap = (nuint)array[i].Length
				};
			}
			fixed (ZipJob* ptr = array2)
			{
				int num = A->DeflateMany(level, ptr, (nuint)count, Work());
				if (num != 0)
				{
					throw Error(num, $"сжатие пачки из {count}");
				}
			}
			for (int j = 0; j < count; j++)
			{
				array[j] = array[j][..(int)array2[j].Written];
			}
			return array;
		}
		finally
		{
			foreach (GCHandle item2 in list)
			{
				item2.Free();
			}
		}
	}
}
