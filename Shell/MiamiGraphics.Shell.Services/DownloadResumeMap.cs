using System;
using System.IO;
using System.Text;

namespace MiamiGraphics.Shell.Services;

internal sealed class DownloadResumeMap
{
	public const int BlockBytes = 8388608;

	private const string Magic = "MGPART01";

	private static readonly TimeSpan PersistEvery = TimeSpan.FromSeconds(2.0);

	private readonly bool[] _done;

	private readonly string _sidecarPath;

	private readonly bool _persist;

	private readonly object _gate = new object();

	private long _lastPersistTicks;

	private bool _dirty;

	public long Total { get; }

	public int BlockCount => _done.Length;

	private DownloadResumeMap(string sidecarPath, long total, bool[] done, bool persist)
	{
		_sidecarPath = sidecarPath;
		Total = total;
		_done = done;
		_persist = persist;
	}

	public static string SidecarFor(string destPath)
	{
		return destPath + ".mgpart";
	}

	public static DownloadResumeMap OpenOrCreate(string destPath, long total, bool allowResume, out bool resumed)
	{
		resumed = false;
		string text = SidecarFor(destPath);
		int num = (int)((total > 0) ? ((total + 8388608 - 1) / 8388608) : 0);
		if (allowResume && total > 0)
		{
			bool[] array = TryLoad(text, total, num);
			if (array != null)
			{
				long num2 = -1L;
				try
				{
					num2 = new FileInfo(destPath).Length;
				}
				catch
				{
				}
				if (num2 == total)
				{
					int num3 = 0;
					bool[] array2 = array;
					for (int i = 0; i < array2.Length; i++)
					{
						if (array2[i])
						{
							num3++;
						}
					}
					if (num3 > 0)
					{
						resumed = true;
						DownloadLog.Write("chunk", $"докачка: на диске уже {(long)num3 * 8388608L / 1048576} МБ из {total / 1048576} МБ, продолжаю с этого места");
					}
					return new DownloadResumeMap(text, total, array, persist: true);
				}
			}
		}
		TryDelete(text);
		return new DownloadResumeMap(text, total, new bool[Math.Max(num, 0)], allowResume);
	}

	private static bool[]? TryLoad(string sidecar, long total, int blockCount)
	{
		try
		{
			if (!File.Exists(sidecar))
			{
				return null;
			}
			using FileStream input = File.OpenRead(sidecar);
			using BinaryReader binaryReader = new BinaryReader(input, Encoding.ASCII);
			if (!string.Equals(new string(binaryReader.ReadChars("MGPART01".Length)), "MGPART01", StringComparison.Ordinal))
			{
				return null;
			}
			if (binaryReader.ReadInt64() != total)
			{
				return null;
			}
			if (binaryReader.ReadInt32() != 8388608)
			{
				return null;
			}
			if (binaryReader.ReadInt32() != blockCount)
			{
				return null;
			}
			byte[] array = binaryReader.ReadBytes((blockCount + 7) / 8);
			if (array.Length != (blockCount + 7) / 8)
			{
				return null;
			}
			bool[] array2 = new bool[blockCount];
			for (int i = 0; i < blockCount; i++)
			{
				array2[i] = (array[i >> 3] & (1 << (i & 7))) != 0;
			}
			return array2;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public bool IsDone(int block)
	{
		lock (_gate)
		{
			return block >= 0 && block < _done.Length && _done[block];
		}
	}

	public void MarkDone(int block)
	{
		bool flag;
		lock (_gate)
		{
			if (block < 0 || block >= _done.Length || _done[block])
			{
				return;
			}
			_done[block] = true;
			_dirty = true;
			long tickCount = Environment.TickCount64;
			flag = (double)(tickCount - _lastPersistTicks) >= PersistEvery.TotalMilliseconds;
			if (flag)
			{
				_lastPersistTicks = tickCount;
			}
		}
		if (flag)
		{
			Flush();
		}
	}

	public long DoneBytes()
	{
		lock (_gate)
		{
			long num = 0L;
			for (int i = 0; i < _done.Length; i++)
			{
				if (_done[i])
				{
					long num2 = (long)i * 8388608L;
					num += Math.Min(8388608L, Total - num2);
				}
			}
			return num;
		}
	}

	public void Flush()
	{
		if (!_persist)
		{
			return;
		}
		int num;
		byte[] array;
		lock (_gate)
		{
			if (!_dirty)
			{
				return;
			}
			_dirty = false;
			num = _done.Length;
			array = new byte[(num + 7) / 8];
			for (int i = 0; i < num; i++)
			{
				if (_done[i])
				{
					array[i >> 3] |= (byte)(1 << (i & 7));
				}
			}
		}
		try
		{
			string text = _sidecarPath + ".tmp";
			Directory.CreateDirectory(Path.GetDirectoryName(_sidecarPath));
			using (FileStream output = File.Create(text))
			{
				using BinaryWriter binaryWriter = new BinaryWriter(output, Encoding.ASCII);
				binaryWriter.Write("MGPART01".ToCharArray());
				binaryWriter.Write(Total);
				binaryWriter.Write(8388608);
				binaryWriter.Write(num);
				binaryWriter.Write(array);
			}
			File.Move(text, _sidecarPath, overwrite: true);
		}
		catch (Exception)
		{
		}
	}

	public void Discard()
	{
		lock (_gate)
		{
			_dirty = false;
		}
		TryDelete(_sidecarPath);
	}

	public static void DiscardFor(string destPath)
	{
		TryDelete(SidecarFor(destPath));
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
		try
		{
			if (File.Exists(path + ".tmp"))
			{
				File.Delete(path + ".tmp");
			}
		}
		catch
		{
		}
	}
}
