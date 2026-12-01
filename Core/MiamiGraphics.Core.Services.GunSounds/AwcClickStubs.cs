using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class AwcClickStubs
{
	public static readonly IReadOnlySet<string> SfxArchives = new HashSet<string>(new string[2] { "RESIDENT.rpf", "WEAPONS_PLAYER.rpf" }, StringComparer.OrdinalIgnoreCase);

	public const double MaxStubMs = 6.0;

	public const int MinClickPeak = 8192;

	public static bool LooksLikeWavHeader(ReadOnlySpan<byte> pcm)
	{
		if (pcm.Length >= 16 && pcm[1] == 73 && pcm[3] == 70 && pcm[9] == 65 && pcm[11] == 69 && pcm[13] == 109)
		{
			return pcm[15] == 32;
		}
		return false;
	}

	public static bool IsClickStub(AwcStream s, AwcStream? stock, bool haveStockBank)
	{
		AwcFormatChunk formatChunk = s.FormatChunk;
		if (formatChunk == null || s.StreamFormat != null || formatChunk.Samples == 0 || formatChunk.SamplesPerSecond < 8000)
		{
			return false;
		}
		if (formatChunk.Codec != AwcCodecType.PCM && formatChunk.Codec != AwcCodecType.ADPCM)
		{
			return false;
		}
		if (formatChunk.LoopPoint >= 0)
		{
			return false;
		}
		if ((double)formatChunk.Samples * 1000.0 / (double)(int)formatChunk.SamplesPerSecond > 6.0)
		{
			return false;
		}
		byte[] array = s.GetPcmData() ?? Array.Empty<byte>();
		int num = 0;
		for (int i = 0; i + 1 < array.Length; i += 2)
		{
			num = Math.Max(num, Math.Abs((int)BitConverter.ToInt16(array, i)));
		}
		if (num < 8192)
		{
			return false;
		}
		byte[] array2 = s.DataChunk?.Data;
		byte[] array3 = stock?.DataChunk?.Data;
		if (array2 != null && array3 != null && array2.AsSpan().SequenceEqual(array3))
		{
			return false;
		}
		if (!haveStockBank || stock == null)
		{
			return LooksLikeWavHeader(array);
		}
		return true;
	}

	public static byte[]? Mute(byte[] packAwc, byte[]? stockAwc, string name, out List<uint> muted)
	{
		if (SoundWearShadow.Off("weapons.sound_mute"))
		{
			return MuteInner(packAwc, stockAwc, name, out muted);
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		byte[] array;
		using (SoundWearShadow.Quiet())
		{
			array = MuteInner(packAwc, stockAwc, name, out muted);
		}
		SoundWearShadow.SoundMute(name, packAwc, stockAwc, array, muted, stopwatch.ElapsedMilliseconds);
		return array;
	}

	private static byte[]? MuteInner(byte[] packAwc, byte[]? stockAwc, string name, out List<uint> muted)
	{
		muted = new List<uint>();
		AwcFile awcFile;
		try
		{
			awcFile = AwcWaveReplacer.Load(packAwc, name);
		}
		catch
		{
			return null;
		}
		if (awcFile.MultiChannelFlag || awcFile.Streams == null)
		{
			return null;
		}
		AwcFile awcFile2 = null;
		if (stockAwc != null)
		{
			try
			{
				awcFile2 = AwcWaveReplacer.Load(stockAwc, name);
			}
			catch
			{
				awcFile2 = null;
			}
		}
		Dictionary<uint, WavPcm> dictionary = new Dictionary<uint, WavPcm>();
		AwcStream[] streams = awcFile.Streams;
		foreach (AwcStream awcStream in streams)
		{
			uint num = awcStream.StreamInfo?.Id ?? 0;
			if (num != 0)
			{
				AwcStream stock = ((awcFile2 == null) ? null : AwcWaveReplacer.FindStream(awcFile2, num));
				if (IsClickStub(awcStream, stock, awcFile2 != null))
				{
					AwcFormatChunk formatChunk = awcStream.FormatChunk;
					dictionary[num] = new WavPcm(formatChunk.SamplesPerSecond, new short[formatChunk.Samples]);
				}
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		byte[] result = AwcWaveReplacer.Replace(packAwc, dictionary, out AwcReplaceReport report, name);
		muted.AddRange(report.Replaced.Select((AwcReplacedWave r) => r.StreamId));
		return result;
	}

	public static int FixSfxArchive(string packRpf, string? stockRpf, string outRpf, Action<string>? log = null)
	{
		if (!string.Equals(Path.GetFileName(packRpf), Path.GetFileName(outRpf), StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("Имя копии должно совпадать с именем архива в игре (NG-ключ)", "outRpf");
		}
		GunSoundKeys.Ensure();
		List<string> list = new List<string>();
		using (RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(packRpf))
		{
			foreach (var item2 in GunSoundArchives.List(rageArchiveWrapper.Root))
			{
				string item = item2.path;
				if (item.EndsWith(".awc", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(item);
				}
			}
		}
		bool flag = stockRpf != null && File.Exists(stockRpf);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		int num = 0;
		foreach (string item3 in list)
		{
			byte[] array = GunSoundArchives.TryRead(new GunSoundArchiveRef(packRpf, Path.GetFileName(packRpf), item3));
			if (array == null)
			{
				continue;
			}
			byte[] stockAwc = (flag ? GunSoundArchives.TryRead(new GunSoundArchiveRef(stockRpf, Path.GetFileName(stockRpf), item3)) : null);
			byte[] array2 = Mute(array, stockAwc, item3, out List<uint> muted);
			if (array2 != null)
			{
				dictionary[item3] = array2;
				num += muted.Count;
				log?.Invoke($"{Path.GetFileName(packRpf)}/{item3}: щелчков вместо тишины {muted.Count} - " + string.Join(", ", from m in muted.Take(8)
					select $"0x{m:X8}") + ((muted.Count > 8) ? ", …" : ""));
			}
		}
		if (dictionary.Count == 0)
		{
			return 0;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outRpf)));
		File.Copy(packRpf, outRpf, overwrite: true);
		using (RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(outRpf))
		{
			foreach (var (text2, array4) in dictionary)
			{
				IArchiveBinaryFile obj = (GunSoundArchives.File(rageArchiveWrapper2.Root, text2) as IArchiveBinaryFile) ?? throw new InvalidDataException(Path.GetFileName(outRpf) + ": нет записи " + text2);
				obj.Import(new MemoryStream(array4));
				obj.IsCompressed = false;
				obj.IsEncrypted = false;
				obj.UncompressedSize = (uint)array4.Length;
			}
			rageArchiveWrapper2.Flush();
		}
		if (!PatchCustomizationSupport.FixLiveArchiveChecksums(outRpf, Array.Empty<string>()))
		{
			throw new InvalidOperationException(Path.GetFileName(outRpf) + ": архив не запечатан после чистки щелчков");
		}
		return num;
	}
}
