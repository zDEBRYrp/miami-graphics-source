using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class WavPcm
{
	private readonly record struct Parsed(WavInfo Info, int DataOffset);

	public const int MinSampleRate = 8000;

	public const int MaxSampleRate = 192000;

	public int SampleRate { get; }

	public short[] Samples { get; }

	public int SampleCount => Samples.Length;

	public double DurationSeconds => (double)Samples.Length / (double)SampleRate;

	public int DurationMs => (int)Math.Round(DurationSeconds * 1000.0);

	public bool IsEmpty => Samples.Length == 0;

	public double PeakDb
	{
		get
		{
			int num = 0;
			short[] samples = Samples;
			foreach (short num2 in samples)
			{
				int num3 = ((num2 == short.MinValue) ? 32768 : Math.Abs(num2));
				if (num3 > num)
				{
					num = num3;
				}
			}
			if (num != 0)
			{
				return 20.0 * Math.Log10((double)num / 32768.0);
			}
			return double.NegativeInfinity;
		}
	}

	public double RmsDb
	{
		get
		{
			if (Samples.Length == 0)
			{
				return double.NegativeInfinity;
			}
			double num = 0.0;
			short[] samples = Samples;
			for (int i = 0; i < samples.Length; i++)
			{
				double num2 = (double)samples[i] / 32768.0;
				num += num2 * num2;
			}
			double num3 = Math.Sqrt(num / (double)Samples.Length);
			if (!(num3 <= 0.0))
			{
				return 20.0 * Math.Log10(num3);
			}
			return double.NegativeInfinity;
		}
	}

	public WavPcm(int sampleRate, short[] samples)
	{
		if (sampleRate < 1000 || sampleRate > 192000)
		{
			throw new ArgumentOutOfRangeException("sampleRate", sampleRate, "Частота дискретизации вне 1000..192000 Гц");
		}
		SampleRate = sampleRate;
		Samples = samples ?? Array.Empty<short>();
	}

	public static WavPcm ReadFile(string path, bool convert = false)
	{
		return Read(File.ReadAllBytes(path), convert);
	}

	public static int Duration(byte[] wav)
	{
		return ReadInfo(wav).DurationMs;
	}

	public static WavInfo ReadInfo(byte[] data)
	{
		return Parse(data).Info;
	}

	public static WavPcm Read(byte[] data, bool convert = false)
	{
		Parsed parsed = Parse(data);
		WavInfo info = parsed.Info;
		Span<byte> span = data.AsSpan(parsed.DataOffset, (int)parsed.Info.DataBytes);
		if (info.FormatTag != 1 && info.FormatTag != 3)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.unsupportedFormat", ("format", FormatName(info.FormatTag))));
		}
		if (!convert)
		{
			if (info.FormatTag != 1)
			{
				throw new WavPcmFormatException(Loc.T("error.wav.floatNeedPcm16", ("bits", info.BitsPerSample)));
			}
			if (info.BitsPerSample != 16)
			{
				throw new WavPcmFormatException(Loc.T("error.wav.bitsNeedPcm16", ("bits", info.BitsPerSample)));
			}
			if (info.Channels != 1)
			{
				throw new WavPcmFormatException(Loc.T("error.wav.channelsNeedMono", ("channels", ChannelsName(info.Channels))));
			}
			short[] array = new short[span.Length / 2];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(i * 2, 2));
			}
			return new WavPcm(info.SampleRate, array);
		}
		int num = info.BitsPerSample / 8;
		bool flag = info.FormatTag == 1;
		if (flag)
		{
			bool flag2 = (uint)(num - 1) <= 3u;
			flag = !flag2;
		}
		if (flag)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.pcmBitsUnsupported", ("bits", info.BitsPerSample)));
		}
		flag = info.FormatTag == 3;
		if (flag)
		{
			bool flag2 = ((num == 4 || num == 8) ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.floatBitsUnsupported", ("bits", info.BitsPerSample)));
		}
		int num2 = num * info.Channels;
		int num3 = span.Length / num2;
		short[] array2 = new short[num3];
		for (int j = 0; j < num3; j++)
		{
			double num4 = 0.0;
			for (int k = 0; k < info.Channels; k++)
			{
				Span<byte> span2 = span.Slice(j * num2 + k * num, num);
				double num5 = num4;
				double num6;
				if (info.FormatTag != 3)
				{
					num6 = num switch
					{
						1 => (double)(span2[0] - 128) / 128.0, 
						2 => (double)BinaryPrimitives.ReadInt16LittleEndian(span2) / 32768.0, 
						3 => (double)(span2[0] | (span2[1] << 8) | ((sbyte)span2[2] << 16)) / 8388608.0, 
						_ => (double)BinaryPrimitives.ReadInt32LittleEndian(span2) / 2147483648.0, 
					};
				}
				else
				{
					num6 = ((num == 4) ? ((double)BinaryPrimitives.ReadSingleLittleEndian(span2)) : BinaryPrimitives.ReadDoubleLittleEndian(span2));
				}
				num4 = num5 + num6;
			}
			array2[j] = ToShort(num4 / (double)info.Channels);
		}
		return new WavPcm(info.SampleRate, array2);
	}

	private static Parsed Parse(byte[] data)
	{
		if (data == null || data.Length < 12)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.tooShort"));
		}
		string text = Encoding.ASCII.GetString(data, 0, 4);
		if (text == "RF64")
		{
			throw new WavPcmFormatException(Loc.T("error.wav.rf64"));
		}
		if (text != "RIFF" || Encoding.ASCII.GetString(data, 8, 4) != "WAVE")
		{
			throw new WavPcmFormatException(Loc.T("error.wav.noRiff"));
		}
		int num = 12;
		int num2 = -1;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = -1;
		long num8 = 0L;
		while (num + 8 <= data.Length)
		{
			string text2 = Encoding.ASCII.GetString(data, num, 4);
			long num9 = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(num + 4, 4));
			int num10 = num + 8;
			if (text2 == "fmt ")
			{
				if (num9 < 16 || num10 + 16 > data.Length)
				{
					throw new WavPcmFormatException(Loc.T("error.wav.badFmt"));
				}
				Span<byte> span = data.AsSpan(num10);
				num2 = BinaryPrimitives.ReadUInt16LittleEndian(span);
				ref Span<byte> reference = ref span;
				num3 = BinaryPrimitives.ReadUInt16LittleEndian(reference.Slice(2, reference.Length - 2));
				reference = ref span;
				num4 = BinaryPrimitives.ReadInt32LittleEndian(reference.Slice(4, reference.Length - 4));
				reference = ref span;
				num6 = BinaryPrimitives.ReadUInt16LittleEndian(reference.Slice(12, reference.Length - 12));
				reference = ref span;
				num5 = BinaryPrimitives.ReadUInt16LittleEndian(reference.Slice(14, reference.Length - 14));
				if (num2 == 65534)
				{
					if (num9 < 40 || num10 + 40 > data.Length)
					{
						throw new WavPcmFormatException(Loc.T("error.wav.badFmtExtensible"));
					}
					reference = ref span;
					num2 = BinaryPrimitives.ReadUInt16LittleEndian(reference.Slice(24, reference.Length - 24));
				}
			}
			else if (text2 == "data")
			{
				num7 = num10;
				num8 = ((num9 == 0L || num9 == uint.MaxValue || num10 + num9 > data.Length) ? (data.Length - num10) : num9);
				if (num2 >= 0)
				{
					break;
				}
			}
			long num11 = num10 + num9 + (num9 & 1);
			if (num11 > data.Length)
			{
				break;
			}
			num = (int)num11;
		}
		if (num2 < 0)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.noFmt"));
		}
		if (num7 < 0)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.noData"));
		}
		if (num3 < 1)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.zeroChannels"));
		}
		if (num4 < 8000 || num4 > 192000)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.rateOutOfRange", ("rate", num4), ("min", 8000), ("max", 192000)));
		}
		if (num5 <= 0 || num5 % 8 != 0)
		{
			throw new WavPcmFormatException(Loc.T("error.wav.bitsUnsupported", ("bits", num5)));
		}
		int num12 = Math.Max(1, (num6 > 0) ? num6 : (num5 / 8 * num3));
		num8 -= num8 % num12;
		int durationMs = (int)Math.Round((double)num8 / (double)num12 * 1000.0 / (double)num4);
		return new Parsed(new WavInfo(num2, num3, num4, num5, num8, durationMs), num7);
	}

	private static string FormatName(int tag)
	{
		switch (tag)
		{
		case 1:
			return "PCM";
		case 2:
			return "MS ADPCM";
		case 3:
			return "float";
		case 6:
			return "A-law";
		case 7:
			return "μ-law";
		case 17:
			return "IMA ADPCM";
		case 85:
			return "MP3";
		case 255:
		case 5648:
			return "AAC";
		default:
			return Loc.T("misc.wav.formatCode", ("code", $"0x{tag:X4}"));
		}
	}

	private static string ChannelsName(int ch)
	{
		if (ch != 2)
		{
			return Loc.T("misc.wav.channels", ("count", ch));
		}
		return Loc.T("misc.wav.stereo");
	}

	public static short[] Downmix(short[] interleaved, int channels)
	{
		if (channels < 1)
		{
			throw new ArgumentOutOfRangeException("channels");
		}
		if (channels == 1)
		{
			return (short[])interleaved.Clone();
		}
		int num = interleaved.Length / channels;
		short[] array = new short[num];
		for (int i = 0; i < num; i++)
		{
			int num2 = 0;
			for (int j = 0; j < channels; j++)
			{
				num2 += interleaved[i * channels + j];
			}
			array[i] = (short)Math.Clamp((int)Math.Round((double)num2 / (double)channels, MidpointRounding.AwayFromZero), -32768, 32767);
		}
		return array;
	}

	public byte[] ToBytes()
	{
		int num = Samples.Length * 2;
		byte[] array = new byte[44 + num];
		Span<byte> destination = array.AsSpan();
		Encoding.ASCII.GetBytes("RIFF").CopyTo(destination);
		ref Span<byte> reference = ref destination;
		BinaryPrimitives.WriteInt32LittleEndian(reference.Slice(4, reference.Length - 4), 36 + num);
		byte[] bytes = Encoding.ASCII.GetBytes("WAVE");
		reference = ref destination;
		bytes.CopyTo(reference.Slice(8, reference.Length - 8));
		byte[] bytes2 = Encoding.ASCII.GetBytes("fmt ");
		reference = ref destination;
		bytes2.CopyTo(reference.Slice(12, reference.Length - 12));
		reference = ref destination;
		BinaryPrimitives.WriteInt32LittleEndian(reference.Slice(16, reference.Length - 16), 16);
		reference = ref destination;
		BinaryPrimitives.WriteInt16LittleEndian(reference.Slice(20, reference.Length - 20), 1);
		reference = ref destination;
		BinaryPrimitives.WriteInt16LittleEndian(reference.Slice(22, reference.Length - 22), 1);
		reference = ref destination;
		BinaryPrimitives.WriteInt32LittleEndian(reference.Slice(24, reference.Length - 24), SampleRate);
		reference = ref destination;
		BinaryPrimitives.WriteInt32LittleEndian(reference.Slice(28, reference.Length - 28), SampleRate * 2);
		reference = ref destination;
		BinaryPrimitives.WriteInt16LittleEndian(reference.Slice(32, reference.Length - 32), 2);
		reference = ref destination;
		BinaryPrimitives.WriteInt16LittleEndian(reference.Slice(34, reference.Length - 34), 16);
		byte[] bytes3 = Encoding.ASCII.GetBytes("data");
		reference = ref destination;
		bytes3.CopyTo(reference.Slice(36, reference.Length - 36));
		reference = ref destination;
		BinaryPrimitives.WriteInt32LittleEndian(reference.Slice(40, reference.Length - 40), num);
		for (int i = 0; i < Samples.Length; i++)
		{
			reference = ref destination;
			int num2 = 44 + i * 2;
			BinaryPrimitives.WriteInt16LittleEndian(reference.Slice(num2, reference.Length - num2), Samples[i]);
		}
		return array;
	}

	public void WriteFile(string path)
	{
		File.WriteAllBytes(path, ToBytes());
	}

	public byte[] ToPcmBytes()
	{
		byte[] array = new byte[Samples.Length * 2];
		for (int i = 0; i < Samples.Length; i++)
		{
			BinaryPrimitives.WriteInt16LittleEndian(array.AsSpan(i * 2), Samples[i]);
		}
		return array;
	}

	public static WavPcm FromPcmBytes(int sampleRate, ReadOnlySpan<byte> pcm)
	{
		short[] array = new short[pcm.Length / 2];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(i * 2, 2));
		}
		return new WavPcm(sampleRate, array);
	}

	public static WavPcm FromFloat(int sampleRate, float[] samples)
	{
		short[] array = new short[samples.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = ToShort(samples[i]);
		}
		return new WavPcm(sampleRate, array);
	}

	public float[] ToFloat()
	{
		float[] array = new float[Samples.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (float)Samples[i] / 32768f;
		}
		return array;
	}

	private static short ToShort(double x)
	{
		return (short)Math.Clamp(Math.Round(x * 32768.0, MidpointRounding.AwayFromZero), -32768.0, 32767.0);
	}

	public WavPcm Resample(int targetRate)
	{
		if (targetRate < 8000 || targetRate > 192000)
		{
			throw new ArgumentOutOfRangeException("targetRate", targetRate, "Частота вне 8000..192000 Гц");
		}
		if (targetRate == SampleRate)
		{
			return new WavPcm(SampleRate, (short[])Samples.Clone());
		}
		return FromFloat(targetRate, ResampleFloat(ToFloat(), SampleRate, targetRate));
	}

	public static float[] ResampleFloat(float[] src, int srcRate, int dstRate)
	{
		if (srcRate <= 0 || dstRate <= 0)
		{
			throw new ArgumentOutOfRangeException("srcRate");
		}
		if (src.Length == 0)
		{
			return Array.Empty<float>();
		}
		if (srcRate == dstRate)
		{
			return (float[])src.Clone();
		}
		double num = (double)dstRate / (double)srcRate;
		double num2 = Math.Min(1.0, num) * 0.97;
		int num3 = (int)Math.Ceiling(24.0 / num2);
		long num4 = (long)Math.Floor((double)src.Length * num);
		if (num4 <= 0)
		{
			return Array.Empty<float>();
		}
		float[] array = new float[num4];
		double num5 = (double)srcRate / (double)dstRate;
		for (long num6 = 0L; num6 < num4; num6++)
		{
			double num7 = (double)num6 * num5;
			long num8 = (long)Math.Floor(num7);
			double num9 = 0.0;
			double num10 = 0.0;
			for (long num11 = num8 - num3 + 1; num11 <= num8 + num3; num11++)
			{
				double num12 = num7 - (double)num11;
				double num13 = Math.Abs(num12);
				if (!(num13 >= (double)num3))
				{
					double num14 = Math.PI * num2 * num12;
					double num15 = ((num13 < 1E-09) ? 1.0 : (Math.Sin(num14) / num14));
					double num16 = (num12 / (double)num3 + 1.0) * 0.5;
					double num17 = 0.42 - 0.5 * Math.Cos(Math.PI * 2.0 * num16) + 0.08 * Math.Cos(Math.PI * 4.0 * num16);
					double num18 = num2 * num15 * num17;
					num10 += num18;
					if (num11 >= 0 && num11 < src.Length)
					{
						num9 += (double)src[num11] * num18;
					}
				}
			}
			array[num6] = (float)((num10 > 1E-12) ? (num9 / num10) : 0.0);
		}
		return array;
	}

	public WavPcm TrimSilence(double thresholdDb = -60.0, double fadeMs = 5.0)
	{
		double num = 32768.0 * Math.Pow(10.0, thresholdDb / 20.0);
		int num2 = -1;
		int num3 = -1;
		for (int i = 0; i < Samples.Length; i++)
		{
			if ((double)Math.Abs((int)Samples[i]) >= num)
			{
				num2 = i;
				break;
			}
		}
		if (num2 < 0)
		{
			return new WavPcm(SampleRate, Array.Empty<short>());
		}
		for (int num4 = Samples.Length - 1; num4 >= 0; num4--)
		{
			if ((double)Math.Abs((int)Samples[num4]) >= num)
			{
				num3 = num4;
				break;
			}
		}
		int num5 = Math.Min(num2, SampleRate / 1000);
		int num6 = num2 - num5;
		short[] array = Samples.AsSpan(num6, num3 + 1 - num6).ToArray();
		for (int j = 0; j < num5; j++)
		{
			array[j] = (short)Math.Round((double)array[j] * (((double)j + 1.0) / ((double)num5 + 1.0)));
		}
		int num7 = Math.Min(array.Length, (int)Math.Round((double)SampleRate * fadeMs / 1000.0));
		for (int k = 0; k < num7; k++)
		{
			int num8 = array.Length - num7 + k;
			double num9 = 0.5 * (1.0 + Math.Cos(Math.PI * ((double)k + 1.0) / (double)num7));
			array[num8] = (short)Math.Round((double)array[num8] * num9);
		}
		return new WavPcm(SampleRate, array);
	}

	public WavPcm NormalizePeak(double peakDb = -1.5)
	{
		int num = 0;
		short[] samples = Samples;
		foreach (short num2 in samples)
		{
			int num3 = ((num2 == short.MinValue) ? 32768 : Math.Abs(num2));
			if (num3 > num)
			{
				num = num3;
			}
		}
		if (num == 0)
		{
			return new WavPcm(SampleRate, (short[])Samples.Clone());
		}
		double num4 = 32767.0 * Math.Pow(10.0, peakDb / 20.0) / (double)num;
		short[] array = new short[Samples.Length];
		for (int j = 0; j < array.Length; j++)
		{
			array[j] = (short)Math.Clamp(Math.Round((double)Samples[j] * num4, MidpointRounding.AwayFromZero), -32768.0, 32767.0);
		}
		return new WavPcm(SampleRate, array);
	}

	public WavPcm Truncate(int maxMs, double fadeMs = 5.0)
	{
		int num = (int)Math.Round((double)(SampleRate * maxMs) / 1000.0);
		if (Samples.Length <= num)
		{
			return new WavPcm(SampleRate, (short[])Samples.Clone());
		}
		short[] array = Samples.AsSpan(0, num).ToArray();
		int num2 = Math.Min(array.Length, (int)Math.Round((double)SampleRate * fadeMs / 1000.0));
		for (int i = 0; i < num2; i++)
		{
			int num3 = array.Length - num2 + i;
			double num4 = 0.5 * (1.0 + Math.Cos(Math.PI * ((double)i + 1.0) / (double)num2));
			array[num3] = (short)Math.Round((double)array[num3] * num4);
		}
		return new WavPcm(SampleRate, array);
	}
}
