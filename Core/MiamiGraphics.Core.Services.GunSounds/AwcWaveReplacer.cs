using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class AwcWaveReplacer
{
	public const int AdpcmBlockBytes = 2048;

	public const int AdpcmSamplesPerBlock = 4088;

	private const int PeakWindow = 4096;

	private const int MaxRaisedRate = 48000;

	private static readonly int[] StepTable = new int[89]
	{
		7, 8, 9, 10, 11, 12, 13, 14, 16, 17,
		19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
		50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
		130, 143, 157, 173, 190, 209, 230, 253, 279, 307,
		337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
		876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
		2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
		5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899,
		15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
	};

	private static readonly int[] IndexTable = new int[16]
	{
		-1, -1, -1, -1, 2, 4, 6, 8, -1, -1,
		-1, -1, 2, 4, 6, 8
	};

	public static int TargetRate(int streamRate, int waveRate, int maxRate = 0)
	{
		int num = ((streamRate > 0) ? streamRate : waveRate);
		if (num < 8000)
		{
			num = Math.Clamp(waveRate, 8000, 48000);
		}
		if (maxRate > 0 && num > maxRate)
		{
			num = maxRate;
		}
		return num;
	}

	public static AwcFile Load(byte[] awcBytes, string name = "bank.awc")
	{
		AwcFile awcFile = new AwcFile();
		awcFile.Load((byte[])awcBytes.Clone(), new RpfBinaryFileEntry
		{
			Name = name
		});
		if (!string.IsNullOrEmpty(awcFile.ErrorMessage) || awcFile.Streams == null)
		{
			throw new InvalidDataException(Loc.T("error.gunSounds.awcUnparsed", ("name", name), ("reason", awcFile.ErrorMessage ?? Loc.T("error.gunSounds.awcNoStreams"))));
		}
		return awcFile;
	}

	public static AwcStream? FindStream(AwcFile awc, uint streamId)
	{
		streamId &= 536870911u;
		if (awc.StreamDict != null && awc.StreamDict.TryGetValue(streamId, out var value))
		{
			return value;
		}
		return awc.Streams?.FirstOrDefault((AwcStream x) => (x.StreamInfo?.Id ?? 0) == streamId);
	}

	public static WavPcm? ReadWave(AwcFile awc, uint streamId)
	{
		AwcStream awcStream = FindStream(awc, streamId);
		if (awcStream == null || awcStream.StreamFormat != null || awcStream.FormatChunk == null)
		{
			return null;
		}
		byte[] array = awcStream.GetPcmData() ?? Array.Empty<byte>();
		int num = Math.Min(awcStream.SampleCount, array.Length / 2);
		return WavPcm.FromPcmBytes((awcStream.SamplesPerSecond > 0) ? awcStream.SamplesPerSecond : 32000, array.AsSpan(0, num * 2));
	}

	public static byte[] Replace(byte[] awcBytes, IReadOnlyDictionary<uint, WavPcm> waves, out AwcReplaceReport report, string name = "bank.awc", int maxRate = 0, IReadOnlyCollection<uint>? drop = null)
	{
		if (SoundWearShadow.Off("weapons.sound_replace"))
		{
			return ReplaceInner(awcBytes, waves, out report, name, maxRate, drop);
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			byte[] array = ReplaceInner(awcBytes, waves, out report, name, maxRate, drop);
			SoundWearShadow.SoundReplace(name, awcBytes, waves, maxRate, drop, array, report, null, stopwatch.ElapsedMilliseconds);
			return array;
		}
		catch (Exception ex)
		{
			SoundWearShadow.SoundReplace(name, awcBytes, waves, maxRate, drop, null, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static byte[] ReplaceInner(byte[] awcBytes, IReadOnlyDictionary<uint, WavPcm> waves, out AwcReplaceReport report, string name, int maxRate, IReadOnlyCollection<uint>? drop)
	{
		report = new AwcReplaceReport
		{
			BytesBefore = awcBytes.Length
		};
		AwcFile awcFile = Load(awcBytes, name);
		if (awcFile.MultiChannelFlag)
		{
			throw new NotSupportedException(Loc.T("error.gunSounds.awcMultiChannel", ("name", name)));
		}
		HashSet<uint> dropped = new HashSet<uint>((drop ?? Array.Empty<uint>()).Select((uint d) => d & 0x1FFFFFFF));
		if (dropped.Count > 0)
		{
			if (waves.Keys.Any((uint k) => dropped.Contains(k & 0x1FFFFFFF)))
			{
				throw new ArgumentException("Волна одновременно заменяется и убирается из банка.", "drop");
			}
			awcFile.Streams = awcFile.Streams.Where((AwcStream x) => !dropped.Contains(x.StreamInfo?.Id ?? 0)).ToArray();
			awcFile.BuildStreamDict();
		}
		foreach (var (num2, wavPcm2) in waves)
		{
			uint num3 = num2 & 0x1FFFFFFF;
			AwcStream awcStream = FindStream(awcFile, num3);
			if (awcStream == null)
			{
				report.Missing.Add(num3);
				continue;
			}
			AwcFormatChunk awcFormatChunk = awcStream.FormatChunk ?? throw new InvalidDataException(Loc.T("error.gunSounds.awcNoFormat", ("name", name), ("wave", $"0x{num3:X8}")));
			WavPcm wavPcm3 = ReadWave(awcFile, num3);
			int num4 = TargetRate(awcFormatChunk.SamplesPerSecond, wavPcm2.SampleRate, maxRate);
			awcFormatChunk.SamplesPerSecond = (ushort)num4;
			short[] samples = ((wavPcm2.SampleRate == num4) ? wavPcm2 : wavPcm2.Resample(num4)).Samples;
			byte[] array;
			if (awcFormatChunk.Codec == AwcCodecType.ADPCM)
			{
				samples = PadTo(samples, 8);
				array = EncodeAdpcm(samples);
			}
			else
			{
				if (awcFormatChunk.Codec != AwcCodecType.PCM)
				{
					throw new NotSupportedException(Loc.T("error.gunSounds.awcCodec", ("name", name), ("wave", $"0x{num3:X8}"), ("codec", awcFormatChunk.Codec)));
				}
				samples = PadTo(samples, 2);
				array = new byte[samples.Length * 2];
				Buffer.BlockCopy(samples, 0, array, 0, array.Length);
			}
			if (awcStream.DataChunk == null)
			{
				AwcDataChunk awcDataChunk = (AwcDataChunk)AwcStream.CreateChunk(new AwcChunkInfo
				{
					Type = AwcChunkType.data
				});
				awcStream.Chunks = (awcStream.Chunks ?? Array.Empty<AwcChunk>()).Append(awcDataChunk).ToArray();
				awcStream.DataChunk = awcDataChunk;
			}
			awcStream.DataChunk.Data = array;
			int samples2 = (int)awcFormatChunk.Samples;
			awcFormatChunk.Samples = (uint)samples.Length;
			FixLoopAndPlay(awcFormatChunk, samples2, samples.Length);
			RebuildPeaks(awcStream, samples);
			report.Replaced.Add(new AwcReplacedWave(num3, awcFormatChunk.Codec.ToString(), num4, samples2, samples.Length, new WavPcm(num4, samples).PeakDb, wavPcm3?.PeakDb ?? double.NegativeInfinity));
		}
		awcFile.BuildChunkIndices();
		awcFile.BuildStreamInfos();
		awcFile.BuildStreamDict();
		byte[] array2 = awcFile.Save();
		report.BytesAfter = array2.Length;
		Verify(array2, waves.Keys.Select((uint k) => k & 0x1FFFFFFF).Except(report.Missing).ToList(), awcBytes, name, dropped);
		return array2;
	}

	public static (int Header, int Metadata, int Data) Measure(AwcFile awc)
	{
		int num = awc.Streams?.Length ?? 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		AwcStream[] array = awc.Streams ?? Array.Empty<AwcStream>();
		for (int i = 0; i < array.Length; i++)
		{
			AwcChunk[] array2 = array[i].Chunks ?? Array.Empty<AwcChunk>();
			foreach (AwcChunk awcChunk in array2)
			{
				num2++;
				if (awcChunk is AwcDataChunk awcDataChunk)
				{
					num4 += awcDataChunk.Data?.Length ?? 0;
				}
				else
				{
					num3 += awcChunk.ChunkSize;
				}
			}
		}
		return (Header: 16 + num * ((awc.ChunkIndicesFlag ? 2 : 0) + 4) + num2 * 8, Metadata: num3, Data: num4);
	}

	public static void Verify(byte[] result, IReadOnlyCollection<uint> replaced, byte[] original, string name = "bank.awc", IReadOnlySet<uint>? dropped = null)
	{
		AwcFile awcFile = Load(original, name);
		AwcFile awcFile2 = Load(result, name);
		if (dropped == null)
		{
			dropped = new HashSet<uint>();
		}
		int num = awcFile.Streams?.Count((AwcStream x) => !dropped.Contains(x.StreamInfo.Id)) ?? 0;
		if (num != (awcFile2.Streams?.Length ?? 0))
		{
			throw new InvalidDataException(Loc.T("error.gunSounds.awcStreamCountChanged", ("name", name), ("before", num), ("after", awcFile2.Streams?.Length)));
		}
		if (awcFile.Flags != awcFile2.Flags || awcFile.WholeFileEncrypted != awcFile2.WholeFileEncrypted)
		{
			throw new InvalidDataException(Loc.T("error.gunSounds.awcFlagsChanged", ("name", name)));
		}
		HashSet<uint> hashSet = new HashSet<uint>(replaced);
		AwcStream[] streams = awcFile.Streams;
		foreach (AwcStream awcStream in streams)
		{
			uint id = awcStream.StreamInfo.Id;
			if (dropped.Contains(id))
			{
				if (FindStream(awcFile2, id) != null)
				{
					throw new InvalidDataException($"{name}: поток 0x{id:X8} должен был уйти из банка.");
				}
				continue;
			}
			AwcStream awcStream2 = FindStream(awcFile2, id) ?? throw new InvalidDataException(Loc.T("error.gunSounds.awcWaveLost", ("name", name), ("wave", $"0x{id:X8}")));
			if (hashSet.Contains(id))
			{
				WavPcm wavPcm = ReadWave(awcFile2, id) ?? throw new InvalidDataException(Loc.T("error.gunSounds.awcNewWaveUnreadable", ("name", name), ("wave", $"0x{id:X8}")));
				if (wavPcm.SampleCount != awcStream2.SampleCount)
				{
					throw new InvalidDataException(Loc.T("error.gunSounds.awcWaveLength", ("name", name), ("wave", $"0x{id:X8}"), ("samples", wavPcm.SampleCount), ("format", awcStream2.SampleCount)));
				}
			}
			else
			{
				byte[] array = awcStream.DataChunk?.Data;
				byte[] array2 = awcStream2.DataChunk?.Data;
				if (array != null && (array2 == null || !array.AsSpan().SequenceEqual(array2)))
				{
					throw new InvalidDataException(Loc.T("error.gunSounds.awcOtherWaveChanged", ("name", name), ("wave", $"0x{id:X8}")));
				}
			}
		}
	}

	private static short[] PadTo(short[] s, int multiple)
	{
		int num = ((s.Length == 0) ? multiple : ((s.Length + multiple - 1) / multiple * multiple));
		if (num == s.Length)
		{
			return s;
		}
		short[] array = new short[num];
		Array.Copy(s, array, s.Length);
		return array;
	}

	private static void FixLoopAndPlay(AwcFormatChunk fc, int oldSamples, int newSamples)
	{
		if (fc.LoopPoint >= 0)
		{
			fc.LoopPoint = 0;
		}
		fc.LoopBegin = 0;
		fc.LoopEnd = 0;
		fc.PlayBegin = 0;
		if (fc.PlayEnd != 0 && oldSamples > 0)
		{
			fc.PlayEnd = 0;
		}
	}

	private static void RebuildPeaks(AwcStream s, short[] samples)
	{
		AwcFormatChunk formatChunk = s.FormatChunk;
		if (!formatChunk.Peak.HasValue)
		{
			return;
		}
		formatChunk.PeakVal = Peak(0);
		int num = Math.Max(0, (samples.Length - 4096) / 4096);
		ushort[] array = new ushort[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = Peak(i + 1);
		}
		if (num > 0)
		{
			if (s.PeakChunk == null)
			{
				AwcPeakChunk awcPeakChunk = (AwcPeakChunk)AwcStream.CreateChunk(new AwcChunkInfo
				{
					Type = AwcChunkType.peak
				});
				s.Chunks = new AwcChunk[1] { awcPeakChunk }.Concat(s.Chunks ?? Array.Empty<AwcChunk>()).ToArray();
				s.PeakChunk = awcPeakChunk;
			}
			s.PeakChunk.Data = array;
		}
		else if (s.PeakChunk != null)
		{
			s.Chunks = (s.Chunks ?? Array.Empty<AwcChunk>()).Where((AwcChunk c) => c != s.PeakChunk).ToArray();
			s.PeakChunk = null;
		}
		ushort Peak(int window)
		{
			int num2 = window * 4096;
			int num3 = Math.Min(samples.Length, num2 + 4096);
			int num4 = 0;
			for (int j = num2; j < num3; j++)
			{
				num4 = Math.Max(num4, Math.Min(Math.Abs((int)samples[j]) * 2, 65535));
			}
			return (ushort)num4;
		}
	}

	public static byte[] EncodeAdpcm(short[] samples)
	{
		int num = (samples.Length + 4088 - 1) / 4088;
		int num2 = samples.Length - (num - 1) * 4088;
		byte[] array = new byte[(((num != 0) ? ((num - 1) * 2048 + 4 + (num2 + 1) / 2) : 0) + 3) & -4];
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int stepIndex = 0;
		for (int i = 0; i < num; i++)
		{
			int num6 = Math.Min(4088, samples.Length - num4);
			num5 = samples[num4];
			array[num3] = (byte)stepIndex;
			array[num3 + 1] = 0;
			array[num3 + 2] = (byte)(num5 & 0xFF);
			array[num3 + 3] = (byte)((num5 >> 8) & 0xFF);
			num3 += 4;
			for (int j = 0; j < num6; j += 2)
			{
				int num7 = Nibble(samples[num4 + j], ref num5, ref stepIndex);
				int num8 = ((j + 1 < num6) ? Nibble(samples[num4 + j + 1], ref num5, ref stepIndex) : 0);
				array[num3++] = (byte)(num7 | (num8 << 4));
			}
			num4 += num6;
		}
		return array;
	}

	private static int Nibble(short sample, ref int predictor, ref int stepIndex)
	{
		int num = StepTable[stepIndex];
		int num2 = sample - predictor;
		int num3 = 0;
		if (num2 < 0)
		{
			num3 = 8;
			num2 = -num2;
		}
		int num4 = Math.Min(7, (num2 << 2) / num);
		num3 |= num4;
		int num5 = ((num4 << 1) + 1) * num >> 3;
		predictor += (((num3 & 8) != 0) ? (-num5) : num5);
		predictor = Math.Clamp(predictor, -32768, 32767);
		stepIndex = Math.Clamp(stepIndex + IndexTable[num3], 0, 88);
		return num3;
	}
}
