using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class VideoAudioReader
{
	public sealed record MonoAudio(float[] Samples, int SampleRate)
	{
		public double DurationSeconds
		{
			get
			{
				if (SampleRate <= 0)
				{
					return 0.0;
				}
				return (double)Samples.Length / (double)SampleRate;
			}
		}
	}

	private const uint FirstAudio = 4294967293u;

	private const uint AllStreams = 4294967294u;

	private const uint EndOfStream = 2u;

	private static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");

	private static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");

	private static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

	private static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");

	private static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");

	private static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");

	private static readonly Guid MFAudioFormat_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");

	public static MonoAudio ReadMono(string path, int maxSeconds = 1800)
	{
		if (!File.Exists(path))
		{
			throw new FileNotFoundException("нет файла видео", path);
		}
		MonoAudio res = null;
		Exception fail = null;
		Thread thread = new Thread(() =>
		{
			try
			{
				res = ReadOnThread(Path.GetFullPath(path), maxSeconds);
			}
			catch (Exception ex)
			{
				fail = ex;
			}
		});
		thread.IsBackground = true;
		thread.Name = "video-audio-reader";
		thread.Start();
		thread.Join();
		if (fail != null)
		{
			throw fail;
		}
		return res;
	}

	private unsafe static MonoAudio ReadOnThread(string path, int maxSeconds)
	{
		int num = CoInitializeEx(IntPtr.Zero, 0u);
		Check(MFStartup(131184u, 0u), "MFStartup");
		nint reader = 0;
		nint type = 0;
		nint num2 = 0;
		try
		{
			Check(MFCreateSourceReaderFromURL(path, IntPtr.Zero, out reader), "MFCreateSourceReaderFromURL");
			Check(((delegate* unmanaged[Stdcall]<nint, uint, int, int>)Slot(reader, 4))(reader, 4294967294u, 0), "SetStreamSelection");
			Check(((delegate* unmanaged[Stdcall]<nint, uint, int, int>)Slot(reader, 4))(reader, 4294967293u, 1), "SetStreamSelection");
			Check(MFCreateMediaType(out type), "MFCreateMediaType");
			SetGuid(type, MF_MT_MAJOR_TYPE, MFMediaType_Audio);
			SetGuid(type, MF_MT_SUBTYPE, MFAudioFormat_PCM);
			SetU32(type, MF_MT_AUDIO_BITS_PER_SAMPLE, 16u);
			Check(((delegate* unmanaged[Stdcall]<nint, uint, uint*, nint, int>)Slot(reader, 7))(reader, 4294967293u, null, type), "SetCurrentMediaType (в файле нет звуковой дорожки или её кодек не открывается)");
			nint num3 = default;
			Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(reader, 6))(reader, 4294967293u, &num3), "GetCurrentMediaType");
			num2 = num3;
			int num4 = (int)Math.Max(1u, GetU32(num2, MF_MT_AUDIO_NUM_CHANNELS));
			int u = (int)GetU32(num2, MF_MT_AUDIO_SAMPLES_PER_SECOND);
			if (u < 8000 || u > 192000)
			{
				throw new InvalidDataException($"частота звука {u} Гц");
			}
			long num5 = (long)u * (long)Math.Max(1, maxSeconds);
			float[] array = new float[Math.Min(num5, (long)u * 600L)];
			long num6 = 0L;
			uint num8 = default;
			uint num9 = default;
			long num10 = default;
			byte* ptr = default;
			uint num12 = default;
			uint num13 = default;
			while (num6 < num5)
			{
				nint num7 = 0;
				Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint*, uint*, long*, nint*, int>)Slot(reader, 9))(reader, 4294967293u, 0u, &num8, &num9, &num10, &num7), "ReadSample");
				if ((num9 & 2) != 0)
				{
					Release(num7);
					break;
				}
				if (num7 == 0)
				{
					continue;
				}
				nint num11 = 0;
				try
				{
					Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(num7, 41))(num7, &num11), "ConvertToContiguousBuffer");
					Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Slot(num11, 3))(num11, &ptr, &num12, &num13), "Lock");
					try
					{
						int num14 = (int)(num13 / (uint)(2 * num4));
						if (num6 + num14 > array.Length)
						{
							long num15 = Math.Min(num5, Math.Max(array.LongLength * 2, num6 + num14));
							Array.Resize(ref array, (int)num15);
						}
						short* ptr2 = (short*)ptr;
						int num16 = (int)Math.Min(num14, num5 - num6);
						float num17 = 1f / (32768f * (float)num4);
						for (int i = 0; i < num16; i++)
						{
							int num18 = 0;
							for (int j = 0; j < num4; j++)
							{
								num18 += ptr2[i * num4 + j];
							}
							array[num6 + i] = (float)num18 * num17;
						}
						num6 += num16;
					}
					finally
					{
						Fn0(num11, 4);
					}
				}
				finally
				{
					Release(num11);
					Release(num7);
				}
			}
			if (num6 < array.Length)
			{
				Array.Resize(ref array, (int)num6);
			}
			return new MonoAudio(array, u);
		}
		finally
		{
			Release(num2);
			Release(type);
			Release(reader);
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

	private unsafe static uint GetU32(nint a, Guid key)
	{
		uint result = 0u;
		Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)Slot(a, 7))(a, &key, &result), "GetUINT32");
		return result;
	}

	private unsafe static void SetU32(nint a, Guid key, uint v)
	{
		Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Slot(a, 21))(a, &key, v), "SetUINT32");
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
	private static extern int MFCreateMediaType(out nint type);

	[DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
	private static extern int MFCreateSourceReaderFromURL(string url, nint attributes, out nint reader);
}
