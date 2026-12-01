using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MiamiGraphics.Core.Services.ReduxShots;

public static class Mp4Writer
{
	private static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");

	private static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");

	private static readonly Guid MF_MT_AVG_BITRATE = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");

	private static readonly Guid MF_MT_INTERLACE_MODE = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");

	private static readonly Guid MF_MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");

	private static readonly Guid MF_MT_FRAME_RATE = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");

	private static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");

	private static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");

	private static readonly Guid MF_MT_MPEG2_PROFILE = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");

	private static readonly Guid MF_SINK_WRITER_DISABLE_THROTTLING = new Guid("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");

	private static readonly Guid MFMediaType_Video = new Guid("73646976-0000-0010-8000-00aa00389b71");

	private static readonly Guid MFVideoFormat_H264 = new Guid("34363248-0000-0010-8000-00aa00389b71");

	private static readonly Guid MFVideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00aa00389b71");

	private static readonly Guid CODECAPI_AVEncCommonRateControlMode = new Guid("1c0608e9-370c-4710-8a58-cb6181c42423");

	private static readonly Guid CODECAPI_AVEncCommonQuality = new Guid("fcbf57a3-7ea5-4b0c-9644-69b40c39c391");

	private static readonly Guid CODECAPI_AVEncCommonQualityVsSpeed = new Guid("98332df8-03cd-476b-89fa-3f9e442dec9f");

	public static void Encode(string path, int w, int h, int fps, int frames, Func<int, byte[]> frame, uint quality = 95u)
	{
		if (w % 2 != 0 || h % 2 != 0)
		{
			throw new ArgumentException("размер кадра H.264 - чётный");
		}
		Exception fail = null;
		Thread thread = new Thread(() =>
		{
			try
			{
				EncodeOnThread(path, w, h, fps, frames, frame, quality);
			}
			catch (Exception ex)
			{
				fail = ex;
			}
		});
		thread.IsBackground = true;
		thread.Name = "mp4-writer";
		thread.Start();
		thread.Join();
		if (fail != null)
		{
			throw fail;
		}
		FastStart(path);
	}

	public static void FastStart(string path)
	{
		byte[] array = File.ReadAllBytes(path);
		List<(string, int, int)> list = new List<(string, int, int)>();
		long num;
		for (int i = 0; i + 8 <= array.Length; i += (int)num)
		{
			num = BE32(array, i);
			switch (num)
			{
			case 1L:
				num = (long)BE64(array, i + 8);
				break;
			case 0L:
				num = array.Length - i;
				break;
			}
			if (num < 8 || i + num > array.Length)
			{
				return;
			}
			list.Add((Encoding.ASCII.GetString(array, i + 4, 4), i, (int)num));
		}
		int num2 = list.FindIndex(((string Type, int Off, int Size) x) => x.Type == "moov");
		int num3 = list.FindIndex(((string Type, int Off, int Size) x) => x.Type == "mdat");
		if (num2 < 0 || num3 < 0 || num2 < num3)
		{
			return;
		}
		byte[] array2 = array.AsSpan(list[num2].Item2, list[num2].Item3).ToArray();
		ShiftChunkOffsets(array2, 8, array2.Length, array2.Length);
		using MemoryStream memoryStream = new MemoryStream(array.Length);
		for (int num4 = 0; num4 < list.Count; num4++)
		{
			if (num4 != num2)
			{
				if (num4 == num3)
				{
					memoryStream.Write(array2);
				}
				memoryStream.Write(array, list[num4].Item2, list[num4].Item3);
			}
		}
		File.WriteAllBytes(path, memoryStream.ToArray());
	}

	private static void ShiftChunkOffsets(byte[] b, int off, int end, int delta)
	{
		while (off + 8 <= end)
		{
			int num = (int)BE32(b, off);
			if (num < 8 || off + num > end)
			{
				break;
			}
			string text = Encoding.ASCII.GetString(b, off + 4, 4);
			bool flag;
			switch (text)
			{
			case "trak":
			case "mdia":
			case "minf":
			case "stbl":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				ShiftChunkOffsets(b, off + 8, off + num, delta);
			}
			else if (text == "stco")
			{
				uint num2 = BE32(b, off + 12);
				for (int i = 0; i < num2; i++)
				{
					int num3 = off + 16 + i * 4;
					uint num4 = BE32(b, num3) + (uint)delta;
					b[num3] = (byte)(num4 >> 24);
					b[num3 + 1] = (byte)(num4 >> 16);
					b[num3 + 2] = (byte)(num4 >> 8);
					b[num3 + 3] = (byte)num4;
				}
			}
			else if (text == "co64")
			{
				uint num5 = BE32(b, off + 12);
				for (int j = 0; j < num5; j++)
				{
					int num6 = off + 16 + j * 8;
					ulong num7 = BE64(b, num6) + (ulong)delta;
					for (int k = 0; k < 8; k++)
					{
						b[num6 + k] = (byte)(num7 >> 56 - 8 * k);
					}
				}
			}
			off += num;
		}
	}

	private static uint BE32(byte[] b, int o)
	{
		return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
	}

	private static ulong BE64(byte[] b, int o)
	{
		return ((ulong)BE32(b, o) << 32) | BE32(b, o + 4);
	}

	private unsafe static void EncodeOnThread(string path, int w, int h, int fps, int frames, Func<int, byte[]> frame, uint quality)
	{
		int num = CoInitializeEx(IntPtr.Zero, 0u);
		Check(MFStartup(131184u, 0u), "MFStartup");
		nint attributes = 0;
		nint writer = 0;
		nint type = 0;
		nint type2 = 0;
		nint attributes2 = 0;
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			Check(MFCreateAttributes(out attributes, 4u), "MFCreateAttributes");
			SetU32(attributes, MF_SINK_WRITER_DISABLE_THROTTLING, 1u);
			Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out writer), "MFCreateSinkWriterFromURL");
			Check(MFCreateMediaType(out type), "MFCreateMediaType");
			SetGuid(type, MF_MT_MAJOR_TYPE, MFMediaType_Video);
			SetGuid(type, MF_MT_SUBTYPE, MFVideoFormat_H264);
			SetU32(type, MF_MT_AVG_BITRATE, 12000000u);
			SetU32(type, MF_MT_INTERLACE_MODE, 2u);
			SetU32(type, MF_MT_MPEG2_PROFILE, 100u);
			SetU64(type, MF_MT_FRAME_SIZE, (ulong)(((long)w << 32) | (uint)h));
			SetU64(type, MF_MT_FRAME_RATE, (ulong)(((long)fps << 32) | 1));
			SetU64(type, MF_MT_PIXEL_ASPECT_RATIO, 4294967297uL);
			uint num2 = default;
			Check(((delegate* unmanaged[Stdcall]<nint, nint, uint*, int>)Slot(writer, 3))(writer, type, &num2), "AddStream");
			Check(MFCreateMediaType(out type2), "MFCreateMediaType");
			SetGuid(type2, MF_MT_MAJOR_TYPE, MFMediaType_Video);
			SetGuid(type2, MF_MT_SUBTYPE, MFVideoFormat_RGB32);
			SetU32(type2, MF_MT_INTERLACE_MODE, 2u);
			SetU32(type2, MF_MT_DEFAULT_STRIDE, (uint)(w * 4));
			SetU64(type2, MF_MT_FRAME_SIZE, (ulong)(((long)w << 32) | (uint)h));
			SetU64(type2, MF_MT_FRAME_RATE, (ulong)(((long)fps << 32) | 1));
			SetU64(type2, MF_MT_PIXEL_ASPECT_RATIO, 4294967297uL);
			Check(MFCreateAttributes(out attributes2, 3u), "MFCreateAttributes");
			SetU32(attributes2, CODECAPI_AVEncCommonRateControlMode, 3u);
			SetU32(attributes2, CODECAPI_AVEncCommonQuality, quality);
			SetU32(attributes2, CODECAPI_AVEncCommonQualityVsSpeed, 100u);
			Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)Slot(writer, 4))(writer, num2, type2, attributes2), "SetInputMediaType");
			Check(Fn0(writer, 5), "BeginWriting");
			int num3 = w * h * 4;
			long num4 = 10000000L / (long)fps;
			byte* ptr = default;
			uint num5 = default;
			uint num6 = default;
			for (int i = 0; i < frames; i++)
			{
				byte[] array = frame(i);
				if (array.Length != num3)
				{
					throw new ArgumentException($"кадр {i}: {array.Length} байт вместо {num3}");
				}
				nint buffer = 0;
				nint sample = 0;
				try
				{
					Check(MFCreateMemoryBuffer((uint)num3, out buffer), "MFCreateMemoryBuffer");
					Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Slot(buffer, 3))(buffer, &ptr, &num5, &num6), "Lock");
					fixed (byte* ptr2 = array)
					{
						for (int j = 0; j < num3; j += 4)
						{
							ptr[j] = ptr2[j + 2];
							ptr[j + 1] = ptr2[j + 1];
							ptr[j + 2] = ptr2[j];
							ptr[j + 3] = byte.MaxValue;
						}
					}
					Check(Fn0(buffer, 4), "Unlock");
					Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(buffer, 6))(buffer, (uint)num3), "SetCurrentLength");
					Check(MFCreateSample(out sample), "MFCreateSample");
					Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(sample, 42))(sample, buffer), "AddBuffer");
					Check(((delegate* unmanaged[Stdcall]<nint, long, int>)Slot(sample, 36))(sample, (long)i * 10000000L / fps), "SetSampleTime");
					Check(((delegate* unmanaged[Stdcall]<nint, long, int>)Slot(sample, 38))(sample, num4), "SetSampleDuration");
					Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, int>)Slot(writer, 6))(writer, num2, sample), "WriteSample");
				}
				finally
				{
					Release(sample);
					Release(buffer);
				}
			}
			Check(Fn0(writer, 11), "Finalize");
		}
		finally
		{
			Release(attributes2);
			Release(type2);
			Release(type);
			Release(writer);
			Release(attributes);
			MFShutdown();
			if (num >= 0)
			{
				CoUninitialize();
			}
		}
	}

	private unsafe static void* Slot(nint obj, int i)
	{
		return *(void**)((nint)(*(IntPtr*)obj) + (nint)i * (nint)sizeof(void*));
	}

	private unsafe static int Fn0(nint o, int i)
	{
		return ((delegate* unmanaged[Stdcall]<nint, int>)Slot(o, i))(o);
	}

	private unsafe static void Release(nint p)
	{
		if (p != 0)
		{
			((delegate* unmanaged[Stdcall]<nint, uint>)Slot(p, 2))(p);
		}
	}

	private unsafe static void SetU32(nint a, Guid key, uint v)
	{
		Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Slot(a, 21))(a, &key, v), "SetUINT32");
	}

	private unsafe static void SetU64(nint a, Guid key, ulong v)
	{
		Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)Slot(a, 22))(a, &key, v), "SetUINT64");
	}

	private unsafe static void SetGuid(nint a, Guid key, Guid v)
	{
		Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Slot(a, 24))(a, &key, &v), "SetGUID");
	}

	private static void Check(int hr, string what)
	{
		if (hr < 0)
		{
			throw new COMException($"Media Foundation: {what} 0x{hr:X8}", hr);
		}
	}

	[DllImport("ole32.dll")]
	private static extern int CoInitializeEx(nint reserved, uint coInit);

	[DllImport("ole32.dll")]
	private static extern void CoUninitialize();

	[DllImport("mfplat.dll")]
	private static extern int MFStartup(uint version, uint flags);

	[DllImport("mfplat.dll")]
	private static extern int MFShutdown();

	[DllImport("mfplat.dll")]
	private static extern int MFCreateAttributes(out nint attributes, uint initialSize);

	[DllImport("mfplat.dll")]
	private static extern int MFCreateMediaType(out nint type);

	[DllImport("mfplat.dll")]
	private static extern int MFCreateSample(out nint sample);

	[DllImport("mfplat.dll")]
	private static extern int MFCreateMemoryBuffer(uint maxLength, out nint buffer);

	[DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
	private static extern int MFCreateSinkWriterFromURL(string url, nint byteStream, nint attributes, out nint writer);
}
