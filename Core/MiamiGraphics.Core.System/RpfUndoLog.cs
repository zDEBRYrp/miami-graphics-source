#define TRACE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using MiamiGraphics.Core.HotSwap;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.System;

public sealed class RpfUndoLog : IDisposable
{
	private sealed class JournaledStream : Stream
	{
		private readonly RpfUndoLog _log;

		private readonly FileStream _inner;

		public override bool CanRead => _inner.CanRead;

		public override bool CanSeek => _inner.CanSeek;

		public override bool CanWrite => _inner.CanWrite;

		public override long Length => _inner.Length;

		public override long Position
		{
			get
			{
				return _inner.Position;
			}
			set
			{
				_inner.Position = value;
			}
		}

		public JournaledStream(RpfUndoLog log, FileStream inner)
		{
			_log = log;
			_inner = inner;
		}

		public override void Flush()
		{
			_inner.Flush();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			return _inner.Read(buffer, offset, count);
		}

		public override int Read(Span<byte> buffer)
		{
			return _inner.Read(buffer);
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			return _inner.Seek(offset, origin);
		}

		public override void SetLength(long value)
		{
			_log.BeforeSetLength(_inner, value);
			_inner.SetLength(value);
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			_log.BeforeWrite(_inner, _inner.Position, buffer.AsSpan(offset, count));
			_inner.Write(buffer, offset, count);
		}

		public override void Write(ReadOnlySpan<byte> buffer)
		{
			_log.BeforeWrite(_inner, _inner.Position, buffer);
			_inner.Write(buffer);
		}

		public override void WriteByte(byte value)
		{
			RpfUndoLog log = _log;
			FileStream inner = _inner;
			long position = _inner.Position;
			Span<byte> span = stackalloc byte[1] { value };
			log.BeforeWrite(inner, position, span);
			_inner.WriteByte(value);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_inner.Dispose();
			}
			base.Dispose(disposing);
		}
	}

	public const string Suffix = ".undo";

	private const string OrphanSuffix = ".orphan";

	private static readonly byte[] Magic;

	private const int HeaderSize = 28;

	private const int RecordHead = 16;

	private const long Granule = 65536L;

	private const int ReadChunk = 1048576;

	private static readonly object RegistryLock;

	private static readonly Dictionary<string, RpfUndoLog> Active;

	private static readonly HashSet<string> Pending;

	public static Func<string, bool>? DiscardIfCommitted;

	public static Action<string>? Log;

	private readonly (uint Volume, ulong Index) _identity;

	private readonly object _gate = new object();

	private readonly List<(long Start, long End)> _saved = new List<(long, long)>();

	private FileStream? _journal;

	private bool _finished;

	public string FilePath { get; }

	public string JournalPath { get; }

	public long OriginalLength { get; }

	public long SavedBytes { get; private set; }

	public RpfUndoLog? Companion { get; internal set; }

	internal IReadOnlyList<(long Start, long End)> SavedRanges
	{
		get
		{
			lock (_gate)
			{
				return _saved.ToArray();
			}
		}
	}

	static RpfUndoLog()
	{
		Magic = Encoding.ASCII.GetBytes("MGUNDO01");
		RegistryLock = new object();
		Active = new Dictionary<string, RpfUndoLog>(StringComparer.OrdinalIgnoreCase);
		Pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		RageArchiveWrapper7.FileOpening = OnRageLibOpening;
	}

	private static void Say(string message)
	{
		Trace.WriteLine("[undo] " + message);
		try
		{
			Log?.Invoke(message);
		}
		catch
		{
		}
	}

	private RpfUndoLog(string file, string journalPath, long length, (uint, ulong) identity, FileStream journal)
	{
		FilePath = file;
		JournalPath = journalPath;
		OriginalLength = length;
		_identity = identity;
		_journal = journal;
	}

	public static RpfUndoLog Begin(string file)
	{
		string fullPath = Path.GetFullPath(file);
		RecoverPending(fullPath, "начало журнала");
		lock (RegistryLock)
		{
			if (Active.ContainsKey(fullPath))
			{
				throw new InvalidOperationException(fullPath + ": журнал отката уже ведётся");
			}
			if (Pending.Contains(fullPath))
			{
				throw new IOException(fullPath + ": не применён журнал прерванной записи");
			}
		}
		Update2CleanCopy.BeforeWrite(fullPath);
		GameBackupHome.WaitCleanReadyAsync().GetAwaiter().GetResult();
		LiveFileGuard.EnsureSingleLink(fullPath);
		(uint, ulong) identity = RollbackPoint.FileIdentity(fullPath) ?? throw new IOException(fullPath + ": файл недоступен");
		long length = new FileInfo(fullPath).Length;
		string text = fullPath + ".undo";
		FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 0, FileOptions.WriteThrough);
		try
		{
			byte[] array = new byte[28];
			Magic.CopyTo(array, 0);
			BitConverter.TryWriteBytes(array.AsSpan(8), length);
			BitConverter.TryWriteBytes(array.AsSpan(16), identity.Item1);
			BitConverter.TryWriteBytes(array.AsSpan(20), identity.Item2);
			fileStream.Write(array);
			fileStream.Flush(flushToDisk: true);
		}
		catch
		{
			fileStream.Dispose();
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
			throw;
		}
		RpfUndoLog rpfUndoLog = new RpfUndoLog(fullPath, text, length, identity, fileStream);
		lock (RegistryLock)
		{
			Active[fullPath] = rpfUndoLog;
		}
		Say($"{Path.GetFileName(fullPath)}: журнал отката начат, длина {length:N0}");
		return rpfUndoLog;
	}

	public void Commit()
	{
		lock (_gate)
		{
			if (_finished)
			{
				return;
			}
			_finished = true;
		}
		try
		{
			Companion?.Commit();
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"[undo] {Companion?.FilePath}: фиксация спутника не удалась ({ex.Message})");
		}
		try
		{
			try
			{
				using FileStream fileStream = new FileStream(FilePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
				fileStream.Flush(flushToDisk: true);
			}
			catch (Exception ex2)
			{
				Trace.WriteLine($"[undo] {FilePath}: сброс на диск не удался ({ex2.Message})");
			}
			CloseJournal();
			DeleteJournal(JournalPath);
			Say($"{Path.GetFileName(FilePath)}: журнал отката закрыт, запись принята (прежних байт в журнале {SavedBytes:N0})");
		}
		finally
		{
			Unregister();
		}
		Update2CleanCopy.AfterWrite(FilePath, SavedBytes > 0 || LengthNow() != OriginalLength);
	}

	private long LengthNow()
	{
		try
		{
			return new FileInfo(FilePath).Length;
		}
		catch
		{
			return -1L;
		}
	}

	public void Rollback()
	{
		lock (_gate)
		{
			if (_finished)
			{
				return;
			}
			_finished = true;
		}
		Exception ex = null;
		try
		{
			Companion?.Rollback();
		}
		catch (Exception ex2)
		{
			ex = ex2;
			Trace.WriteLine("[undo] " + Companion?.FilePath + ": откат спутника не удался, журнал ждёт: " + ex2.Message);
		}
		try
		{
			CloseJournal();
			(uint, ulong)? tuple = RollbackPoint.FileIdentity(FilePath);
			if (tuple.HasValue)
			{
				(uint, ulong) valueOrDefault = tuple.GetValueOrDefault();
				(uint, ulong) tuple2 = valueOrDefault;
				(uint, ulong) identity = _identity;
				if (tuple2.Item1 != identity.Item1 || tuple2.Item2 != identity.Item2)
				{
					throw new IOException(FilePath + ": файл подменён во время операции - откатывать некуда");
				}
			}
			string text = Apply(FilePath, JournalPath);
			DeleteJournal(JournalPath);
			Say(Path.GetFileName(FilePath) + ": откат по журналу - " + text);
		}
		catch (Exception ex3)
		{
			lock (RegistryLock)
			{
				Pending.Add(FilePath);
			}
			Say(Path.GetFileName(FilePath) + ": откат по журналу не удался, журнал ждёт (" + ex3.Message + ")");
			throw;
		}
		finally
		{
			Unregister();
		}
		if (ex != null)
		{
			throw new IOException(Companion?.FilePath + ": откат не удался", ex);
		}
	}

	public void Dispose()
	{
		try
		{
			Rollback();
		}
		catch (Exception ex)
		{
			Trace.WriteLine("[undo] " + FilePath + ": откат не удался, журнал ждёт: " + ex.Message);
		}
	}

	internal static RpfUndoLog? ActiveFor(string file)
	{
		bool pending;
		return Find(file, out pending);
	}

	internal void SimulateCrash()
	{
		lock (_gate)
		{
			_finished = true;
		}
		CloseJournal();
		Unregister();
	}

	public static bool RecoverPending(string file)
	{
		return RecoverPending(file, "проверка");
	}

	public static bool RecoverPending(string file, string where)
	{
		string fullPath = Path.GetFullPath(file);
		string text = fullPath + ".undo";
		lock (RegistryLock)
		{
			if (Active.ContainsKey(fullPath))
			{
				return false;
			}
			if (!File.Exists(text))
			{
				Pending.Remove(fullPath);
				return false;
			}
			Pending.Add(fullPath);
		}
		string fileName = Path.GetFileName(fullPath);
		(long, (uint, ulong))? tuple;
		try
		{
			using FileStream j = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read);
			tuple = ReadHeader(j);
		}
		catch (InvalidDataException)
		{
			SetAside(fullPath, text, "не журнал отката");
			return false;
		}
		if (!tuple.HasValue)
		{
			DeleteJournal(text);
			Forget(fullPath);
			Say(fileName + ": висящий журнал без шапки убран (" + where + ") - в файл не писали");
			return false;
		}
		bool flag;
		try
		{
			flag = DiscardIfCommitted?.Invoke(fullPath) ?? false;
		}
		catch (Exception ex2)
		{
			Trace.WriteLine($"[undo] {fullPath}: проверка зафиксированной установки упала ({ex2.Message})");
			flag = false;
		}
		if (flag)
		{
			DeleteJournal(text);
			Forget(fullPath);
			Say(fileName + ": висящий журнал от зафиксированной установки убран, не применяю (" + where + ")");
			return false;
		}
		if (!File.Exists(fullPath))
		{
			return false;
		}
		(uint, ulong)? tuple2 = RollbackPoint.FileIdentity(fullPath);
		if (!tuple2.HasValue)
		{
			Say(fileName + ": висящий журнал есть, но файл держат - жду следующей записи (" + where + ")");
			return false;
		}
		(uint, ulong)? tuple3 = tuple2;
		(uint, ulong) item = tuple.Value.Item2;
		bool hasValue = tuple3.HasValue;
		if (hasValue)
		{
			if (hasValue)
			{
				(uint, ulong) valueOrDefault = tuple3.GetValueOrDefault();
				if (valueOrDefault.Item1 != item.Item1 || valueOrDefault.Item2 != item.Item2)
				{
					goto IL_0200;
				}
			}
			string value = Apply(fullPath, text);
			DeleteJournal(text);
			Forget(fullPath);
			Say($"{fileName}: висящий журнал прерванной записи применён ({where}) - {value}");
			return true;
		}
		goto IL_0200;
		IL_0200:
		SetAside(fullPath, text, "журнал от другого файла");
		return false;
	}

	public static bool HasPending(string file)
	{
		lock (RegistryLock)
		{
			return Pending.Contains(Path.GetFullPath(file));
		}
	}

	public static void SaveHeaderBeforeSeal(string rpfPath)
	{
		RpfUndoLog rpfUndoLog = Find(rpfPath, out var pending);
		if (pending)
		{
			throw new IOException(rpfPath + ": не применён журнал прерванной записи");
		}
		if (rpfUndoLog == null)
		{
			return;
		}
		using FileStream fileStream = new FileStream(rpfUndoLog.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		rpfUndoLog.Save(fileStream, 0L, TocEnd(fileStream), default, 0L);
	}

	public static void EnsureRawWriteCovered(string path, long start, long end)
	{
		RpfUndoLog rpfUndoLog = Find(path, out var pending);
		if (pending)
		{
			throw new IOException(path + ": не применён журнал прерванной записи");
		}
		if (rpfUndoLog == null)
		{
			return;
		}
		lock (rpfUndoLog._gate)
		{
			if (rpfUndoLog.Gaps(start, Math.Min(end, rpfUndoLog.OriginalLength)).Count > 0)
			{
				throw new InvalidOperationException($"{path}: под журналом отката, запись [{start}, {end}) мимо него");
			}
		}
	}

	public static void ThrowIfJournaled(string path)
	{
		if ((Find(path, out var pending) != null) | pending)
		{
			throw new InvalidOperationException(path + ": под журналом отката, перезапись целиком запрещена");
		}
	}

	private static Stream? OnRageLibOpening(string fileName, FileMode mode)
	{
		RpfUndoLog value;
		bool flag;
		lock (RegistryLock)
		{
			if (Active.Count == 0 && Pending.Count == 0)
			{
				return null;
			}
			string fullPath = Path.GetFullPath(fileName);
			Active.TryGetValue(fullPath, out value);
			flag = value == null && Pending.Contains(fullPath);
		}
		if (flag)
		{
			try
			{
				RecoverPending(fileName, "открытие архива");
			}
			catch
			{
			}
			if (HasPending(fileName))
			{
				throw new IOException(fileName + ": не применён журнал прерванной записи");
			}
			return null;
		}
		if (value == null)
		{
			return null;
		}
		if (mode != FileMode.Open)
		{
			throw new InvalidOperationException(fileName + ": под журналом отката, пересоздавать архив нельзя");
		}
		return new JournaledStream(value, new FileStream(value.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read));
	}

	private void BeforeWrite(FileStream target, long position, ReadOnlySpan<byte> data)
	{
		long num = Math.Min(position + data.Length, OriginalLength);
		if (data.Length > 0 && position < num)
		{
			Save(target, position, num, data, position);
		}
	}

	private void BeforeSetLength(FileStream target, long newLength)
	{
		long num = Math.Min(target.Length, OriginalLength);
		if (newLength < num)
		{
			Save(target, newLength, num, default, 0L);
		}
	}

	private void Save(Stream source, long start, long end, ReadOnlySpan<byte> incoming = default(ReadOnlySpan<byte>), long incomingAt = 0L)
	{
		lock (_gate)
		{
			if (_finished || _journal == null)
			{
				throw new InvalidOperationException(FilePath + ": журнал отката уже закрыт");
			}
			start = start / 65536 * 65536;
			end = Math.Min(Math.Min(OriginalLength, source.Length), (end + 65536 - 1) / 65536 * 65536);
			long position = source.Position;
			byte[] array = new byte[(int)Math.Min(1048576L, Math.Max(0L, end - start))];
			try
			{
				foreach (var item3 in Gaps(start, end))
				{
					long item = item3.Start;
					long item2 = item3.End;
					for (long num = item; num < item2; num += 1048576)
					{
						int num2 = (int)Math.Min(1048576L, item2 - num);
						source.Position = num;
						source.ReadExactly(array, 0, num2);
						long num3 = -1L;
						for (long num4 = num; num4 < num + num2; num4 += 65536)
						{
							long gEnd = Math.Min(num + num2, num4 + 65536);
							if (incoming.IsEmpty || Changes(array.AsSpan(0, num2), num, num4, gEnd, incoming, incomingAt))
							{
								if (num3 < 0)
								{
									num3 = num4;
								}
								continue;
							}
							if (num3 >= 0)
							{
								Append(num3, array.AsSpan((int)(num3 - num), (int)(num4 - num3)));
							}
							num3 = -1L;
						}
						if (num3 >= 0)
						{
							Append(num3, array.AsSpan((int)(num3 - num), (int)(num + num2 - num3)));
						}
					}
				}
			}
			finally
			{
				source.Position = position;
			}
		}
	}

	private static bool Changes(ReadOnlySpan<byte> old, long chunk, long g, long gEnd, ReadOnlySpan<byte> incoming, long incomingAt)
	{
		long num = Math.Max(g, incomingAt);
		long num2 = Math.Min(gEnd, incomingAt + incoming.Length);
		if (num >= num2)
		{
			return false;
		}
		return !old.Slice((int)(num - chunk), (int)(num2 - num)).SequenceEqual(incoming.Slice((int)(num - incomingAt), (int)(num2 - num)));
	}

	private void Append(long offset, ReadOnlySpan<byte> bytes)
	{
		byte[] array = new byte[16 + bytes.Length];
		BitConverter.TryWriteBytes(array.AsSpan(0), offset);
		BitConverter.TryWriteBytes(array.AsSpan(8), bytes.Length);
		BitConverter.TryWriteBytes(array.AsSpan(12), Fnv(offset, bytes));
		bytes.CopyTo(array.AsSpan(16));
		_journal.Write(array);
		SavedBytes += bytes.Length;
		AddSaved(offset, offset + bytes.Length);
	}

	private List<(long Start, long End)> Gaps(long start, long end)
	{
		List<(long, long)> list = new List<(long, long)>();
		long num = start;
		foreach (var (num2, num3) in _saved)
		{
			if (num3 > num)
			{
				if (num2 >= end)
				{
					break;
				}
				if (num2 > num)
				{
					list.Add((num, num2));
				}
				num = Math.Max(num, num3);
				if (num >= end)
				{
					break;
				}
			}
		}
		if (num < end)
		{
			list.Add((num, end));
		}
		return list;
	}

	private void AddSaved(long start, long end)
	{
		int i;
		for (i = 0; i < _saved.Count && _saved[i].End < start; i++)
		{
		}
		while (i < _saved.Count && _saved[i].Start <= end)
		{
			start = Math.Min(start, _saved[i].Start);
			end = Math.Max(end, _saved[i].End);
			_saved.RemoveAt(i);
		}
		_saved.Insert(i, (start, end));
	}

	private static (long Length, (uint, ulong) Identity)? ReadHeader(Stream j)
	{
		if (j.Length < 28)
		{
			return null;
		}
		byte[] array = new byte[28];
		j.Position = 0L;
		j.ReadExactly(array);
		if (!array.AsSpan(0, Magic.Length).SequenceEqual(Magic))
		{
			throw new InvalidDataException("не журнал отката (метка)");
		}
		return (BitConverter.ToInt64(array, 8), (BitConverter.ToUInt32(array, 16), BitConverter.ToUInt64(array, 20)));
	}

	private static string Apply(string file, string journalPath)
	{
		List<(long, byte[])> list = new List<(long, byte[])>();
		long item;
		using (FileStream fileStream = new FileStream(journalPath, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			item = (ReadHeader(fileStream) ?? throw new InvalidDataException("журнал без шапки")).Length;
			byte[] array = new byte[16];
			while (fileStream.Length - fileStream.Position >= 16)
			{
				fileStream.ReadExactly(array);
				long num = BitConverter.ToInt64(array, 0);
				int num2 = BitConverter.ToInt32(array, 8);
				uint num3 = BitConverter.ToUInt32(array, 12);
				if (num2 < 0 || num2 > fileStream.Length - fileStream.Position)
				{
					break;
				}
				byte[] array2 = new byte[num2];
				fileStream.ReadExactly(array2);
				bool flag = fileStream.Position == fileStream.Length;
				if (Fnv(num, array2) != num3 || num < 0 || num + num2 > item)
				{
					if (flag)
					{
						break;
					}
					throw new InvalidDataException($"журнал испорчен на смещении {fileStream.Position - num2 - 16}");
				}
				list.Add((num, array2));
			}
		}
		using FileStream fileStream2 = OpenForRestore(file);
		long length = fileStream2.Length;
		fileStream2.SetLength(item);
		long num4 = 0L;
		foreach (var item4 in list)
		{
			long item2 = item4.Item1;
			byte[] item3 = item4.Item2;
			fileStream2.Position = item2;
			fileStream2.Write(item3);
			num4 += item3.Length;
		}
		fileStream2.Flush(flushToDisk: true);
		return $"длина {length:N0} → {item:N0}, прежних кусков {list.Count} ({num4:N0} б)";
	}

	private static FileStream OpenForRestore(string file)
	{
		int num = 1;
		while (true)
		{
			try
			{
				return new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
			}
			catch (IOException) when (num < 10)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				Thread.Sleep(300);
			}
			num++;
		}
	}

	private static long TocEnd(Stream fs)
	{
		byte[] array = new byte[16];
		fs.Position = 0L;
		if (fs.Read(array, 0, 16) < 16 || BitConverter.ToUInt32(array, 0) != 1380992567)
		{
			return Math.Min(fs.Length, 16L);
		}
		long val = 16 + 16L * (long)BitConverter.ToUInt32(array, 4) + (BitConverter.ToUInt32(array, 8) & 0x7FFFFFFF);
		return Math.Min(fs.Length, val);
	}

	private static uint Fnv(long offset, ReadOnlySpan<byte> data)
	{
		uint num = 2166136261u;
		Span<byte> span = stackalloc byte[12];
		BitConverter.TryWriteBytes(span, offset);
		BitConverter.TryWriteBytes(span.Slice(8, span.Length - 8), data.Length);
		Span<byte> span2 = span;
		for (int i = 0; i < span2.Length; i++)
		{
			byte b = span2[i];
			num = (num ^ b) * 16777619;
		}
		ReadOnlySpan<byte> readOnlySpan = data;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b2 = readOnlySpan[i];
			num = (num ^ b2) * 16777619;
		}
		return num;
	}

	private void CloseJournal()
	{
		lock (_gate)
		{
			_journal?.Dispose();
			_journal = null;
		}
	}

	private static void DeleteJournal(string journalPath)
	{
		int num = 1;
		while (true)
		{
			try
			{
				File.Delete(journalPath);
				break;
			}
			catch (IOException) when (num < 10)
			{
				Thread.Sleep(200);
			}
			catch (UnauthorizedAccessException) when (num < 10)
			{
				Thread.Sleep(200);
			}
			num++;
		}
	}

	private static RpfUndoLog? Find(string path, out bool pending)
	{
		lock (RegistryLock)
		{
			pending = false;
			if (Active.Count == 0 && Pending.Count == 0)
			{
				return null;
			}
			string fullPath = Path.GetFullPath(path);
			if (Active.TryGetValue(fullPath, out RpfUndoLog value))
			{
				return value;
			}
			pending = Pending.Contains(fullPath);
			return null;
		}
	}

	private void Unregister()
	{
		lock (RegistryLock)
		{
			if (Active.TryGetValue(FilePath, out RpfUndoLog value) && value == this)
			{
				Active.Remove(FilePath);
			}
		}
	}

	private static void Forget(string full)
	{
		lock (RegistryLock)
		{
			Pending.Remove(full);
		}
	}

	private static void SetAside(string full, string journalPath, string why)
	{
		string text = journalPath + ".orphan";
		File.Move(journalPath, text, overwrite: true);
		Say($"{Path.GetFileName(full)}: висящий журнал не применён - {why}, отложен в {Path.GetFileName(text)}");
		Forget(full);
		Trace.WriteLine($"[undo] {full}: {why}, отложен в {text}");
	}
}
