using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public static class RangeZipFetcher
{
	private sealed record CdEntry(string Name, ushort Method, uint CompSize, uint UncompSize, uint LocalOffset, uint Crc = 0u);

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(3.0)
	};

	private static readonly TimeSpan BodyStallTimeout = TimeSpan.FromSeconds(45.0);

	private const uint EOCD_SIG = 101010256u;

	private const uint CEN_SIG = 33639248u;

	private const uint LOC_SIG = 67324752u;

	private const int MaxTail = 262144;

	private const long MaxEntryBytes = 1073741824L;

	private const long MaxTotalBytes = 2147483648L;

	private const long MaxCentralDirBytes = 67108864L;

	private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select((int n) =>
	{
		uint num = (uint)n;
		for (int i = 0; i < 8; i++)
		{
			num = (((num & 1) != 0) ? (0xEDB88320u ^ (num >> 1)) : (num >> 1));
		}
		return num;
	}).ToArray();

	public static Task<Dictionary<string, byte[]>?> TryFetchAsync(string url, IEnumerable<string> wantedFileNames, IProgress<(long received, long total)>? progress, CancellationToken ct)
	{
		return FetchCoreAsync(url, new HashSet<string>(wantedFileNames.Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase), exact: false, progress, ct);
	}

	public static Task<Dictionary<string, byte[]>?> TryFetchExactAsync(string url, IEnumerable<string> entryPaths, IProgress<(long received, long total)>? progress, CancellationToken ct)
	{
		return FetchCoreAsync(url, new HashSet<string>(entryPaths.Select((string e) => e.Replace('\\', '/').TrimStart('/')), StringComparer.OrdinalIgnoreCase), exact: true, progress, ct);
	}

	private static async Task<(long total, List<CdEntry> entries)?> ReadCentralDirectoryAsync(string url, CancellationToken ct)
	{
		long total = await GetLengthAsync(url, ct);
		if (total <= 0)
		{
			return null;
		}
		int num = (int)Math.Min(total, 262144L);
		byte[] array = await RangeAsync(url, total - num, total - 1, ct);
		if (array == null || array.Length < 22)
		{
			return null;
		}
		long num2 = total - array.Length;
		int num3 = -1;
		for (int num4 = array.Length - 22; num4 >= 0; num4--)
		{
			if (BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(num4)) == 101010256)
			{
				num3 = num4;
				break;
			}
		}
		if (num3 < 0)
		{
			return null;
		}
		uint cdSize = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(num3 + 12));
		uint num5 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(num3 + 16));
		if (num5 == uint.MaxValue || cdSize == uint.MaxValue)
		{
			return null;
		}
		if ((long)num5 + (long)cdSize > total || (long)cdSize > 67108864L)
		{
			return null;
		}
		byte[] array2;
		if (num5 >= num2)
		{
			int num6 = (int)(num5 - num2);
			if (num6 + cdSize > array.Length)
			{
				return null;
			}
			array2 = array.AsSpan(num6, (int)cdSize).ToArray();
		}
		else
		{
			array2 = (await RangeAsync(url, num5, num5 + cdSize - 1, ct)) ?? Array.Empty<byte>();
			if (array2.Length < cdSize)
			{
				return null;
			}
		}
		List<CdEntry> list = new List<CdEntry>();
		ushort num8;
		ushort num9;
		ushort num10;
		for (int i = 0; i + 46 <= array2.Length && BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(i)) == 33639248; i += 46 + num8 + num9 + num10)
		{
			ushort method = BinaryPrimitives.ReadUInt16LittleEndian(array2.AsSpan(i + 10));
			uint crc = BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(i + 16));
			uint num7 = BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(i + 20));
			uint uncompSize = BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(i + 24));
			num8 = BinaryPrimitives.ReadUInt16LittleEndian(array2.AsSpan(i + 28));
			num9 = BinaryPrimitives.ReadUInt16LittleEndian(array2.AsSpan(i + 30));
			num10 = BinaryPrimitives.ReadUInt16LittleEndian(array2.AsSpan(i + 32));
			uint num11 = BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(i + 42));
			string name = Encoding.UTF8.GetString(array2, i + 46, num8);
			if (num7 != uint.MaxValue && num11 != uint.MaxValue)
			{
				list.Add(new CdEntry(name, method, num7, uncompSize, num11, crc));
			}
		}
		return (total, list);
	}

	public static async Task<(byte[] head, long length)?> TryFetchExactPrefixAsync(string url, string entryPath, int maxBytes, CancellationToken ct)
	{
		_ = 2;
		try
		{
			(long, List<CdEntry>)? tuple = await ReadCentralDirectoryAsync(url, ct);
			if (!tuple.HasValue)
			{
				return null;
			}
			string key = entryPath.Replace('\\', '/').TrimStart('/');
			CdEntry e = tuple.Value.Item2.FirstOrDefault((CdEntry x) => x.Name.Replace('\\', '/').TrimStart('/').Equals(key, StringComparison.OrdinalIgnoreCase));
			if ((object)e == null || (e.Method != 0 && e.Method != 8))
			{
				return null;
			}
			long want = Math.Min(e.CompSize, (e.Method == 0) ? maxBytes : (maxBytes + maxBytes / 8 + 4096));
			byte[] array = await RangeAsync(url, e.LocalOffset, Math.Min(e.LocalOffset + 30 + 512 + want, tuple.Value.Item1 - 1), ct);
			if (array == null || array.Length < 30 || BinaryPrimitives.ReadUInt32LittleEndian(array) != 67324752)
			{
				return null;
			}
			int num = 30 + BinaryPrimitives.ReadUInt16LittleEndian(array.AsSpan(26)) + BinaryPrimitives.ReadUInt16LittleEndian(array.AsSpan(28));
			if (num >= array.Length)
			{
				return null;
			}
			byte[] array2 = array.AsSpan(num, (int)Math.Min(want, array.Length - num)).ToArray();
			if (e.Method == 0)
			{
				return ((array2.Length > maxBytes) ? array2.AsSpan(0, maxBytes).ToArray() : array2, e.UncompSize);
			}
			byte[] buf = new byte[Math.Min(maxBytes, e.UncompSize)];
			int n = 0;
			using (DeflateStream ds = new DeflateStream(new MemoryStream(array2), CompressionMode.Decompress))
			{
				_ = 2;
				try
				{
					int num2;
					for (; n < buf.Length; n += num2)
					{
						num2 = await ds.ReadAsync(buf.AsMemory(n), ct);
						if (num2 <= 0)
						{
							break;
						}
					}
				}
				catch (InvalidDataException)
				{
				}
			}
			return (buf.AsSpan(0, n).ToArray(), e.UncompSize);
		}
		catch
		{
			return null;
		}
	}

	public static async Task<long?> TryExtractToDirAsync(string url, Func<string, bool> want, string destDir, Action<long, long>? progress, CancellationToken ct)
	{
		try
		{
			(long, List<CdEntry>)? tuple = await ReadCentralDirectoryAsync(url, ct);
			if (!tuple.HasValue)
			{
				return null;
			}
			long item = tuple.Value.Item1;
			List<CdEntry> list = tuple.Value.Item2.OrderBy((CdEntry cdEntry2) => cdEntry2.LocalOffset).ToList();
			string text = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
			List<(CdEntry, long, string)> list2 = new List<(CdEntry, long, string)>();
			for (int num = 0; num < list.Count; num++)
			{
				CdEntry cdEntry = list[num];
				string text2 = cdEntry.Name.Replace('\\', '/').TrimStart('/');
				if (text2.Length != 0 && !text2.EndsWith('/') && want(text2))
				{
					if (cdEntry.Method != 0 && cdEntry.Method != 8)
					{
						return null;
					}
					if ((long)cdEntry.UncompSize > 1073741824L || (long)cdEntry.CompSize > 1090519040L)
					{
						return null;
					}
					string fullPath = Path.GetFullPath(Path.Combine(text, text2.Replace('/', Path.DirectorySeparatorChar)));
					if (!fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
					{
						return null;
					}
					long num2 = ((num + 1 < list.Count) ? list[num + 1].LocalOffset : item);
					if (num2 <= cdEntry.LocalOffset || num2 > item)
					{
						return null;
					}
					list2.Add((cdEntry, num2, fullPath));
				}
			}
			if (list2.Count == 0 || list2.Sum(((CdEntry e, long end, string path) p) => p.e.UncompSize) > 4294967296L)
			{
				return null;
			}
			List<(long, long, List<(CdEntry, long, string)>)> list3 = new List<(long, long, List<(CdEntry, long, string)>)>();
			foreach (var item2 in list2)
			{
				if (list3.Count > 0)
				{
					if (item2.Item1.LocalOffset - list3[list3.Count - 1].Item2 <= 1048576)
					{
						(long, long, List<(CdEntry, long, string)>) tuple2 = list3[list3.Count - 1];
						tuple2.Item3.Add(item2);
						list3[list3.Count - 1] = (tuple2.Item1, Math.Max(tuple2.Item2, item2.Item2), tuple2.Item3);
						continue;
					}
				}
				list3.Add((item2.Item1.LocalOffset, item2.Item2, new List<(CdEntry, long, string)> { item2 }));
			}
			long grand = list3.Sum(((long from, long to, List<(CdEntry e, long end, string path)> items) tuple4) => tuple4.to - tuple4.from);
			long done = 0L;
			progress?.Invoke(0L, grand);
			byte[] buf = new byte[81920];
			foreach (var item3 in list3)
			{
				long from;
				long to;
				List<(CdEntry e, long end, string path)> items;
				(from, to, items) = item3;
				CancellationTokenSource idle;
				Stream s;
				long pos;
				long spanDone;
				using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
				{
					req.Headers.Range = new RangeHeaderValue(from, to - 1);
					using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
					if (resp.StatusCode != HttpStatusCode.PartialContent)
					{
						goto IL_05c2;
					}
					ContentRangeHeaderValue? contentRange = resp.Content.Headers.ContentRange;
					if (contentRange == null || contentRange.From != from)
					{
						goto IL_05c2;
					}
					idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
					try
					{
						s = await resp.Content.ReadAsStreamAsync(idle.Token);
						long? result;
						try
						{
							pos = from;
							spanDone = done;
							byte[] head = new byte[30];
							foreach (var item4 in items)
							{
								CdEntry e = item4.e;
								string path = item4.path;
								bool flag = e.LocalOffset < pos;
								if (!flag)
								{
									flag = !(await ReadExact(null, e.LocalOffset - pos));
								}
								if (flag)
								{
									result = null;
								}
								else if (!(await ReadExact(head, 30L)) || BinaryPrimitives.ReadUInt32LittleEndian(head) != 67324752)
								{
									result = null;
								}
								else
								{
									int num3 = BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(26)) + BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(28));
									if (!(await ReadExact(null, num3)))
									{
										result = null;
									}
									else
									{
										byte[] comp = new byte[e.CompSize];
										if (!(await ReadExact(comp, e.CompSize)))
										{
											result = null;
										}
										else
										{
											byte[] array;
											if (e.Method != 0)
											{
												array = await InflateExactAsync(comp, e.UncompSize, ct);
											}
											else
											{
												array = ((comp.LongLength == e.UncompSize) ? comp : null);
											}
											if (array != null && array.LongLength == e.UncompSize && Crc32(array) == e.Crc)
											{
												Directory.CreateDirectory(Path.GetDirectoryName(path));
												await File.WriteAllBytesAsync(path, array, ct);
												continue;
											}
											result = null;
										}
									}
								}
								goto IL_0c8a;
							}
							done += to - from;
							progress?.Invoke(done, grand);
						}
						finally
						{
							if (s != null)
							{
								await s.DisposeAsync();
							}
						}
						result = null;
						goto end_IL_060e;
						IL_0c8a:
						return result;
						end_IL_060e:;
					}
					finally
					{
						if (idle != null)
						{
							((IDisposable)idle).Dispose();
						}
					}
					goto end_IL_0568;
					IL_05c2:
					return null;
					end_IL_0568:;
				}
				async Task<bool> ReadExact(byte[]? into, long count)
				{
					long got = 0L;
					while (got < count)
					{
						idle.CancelAfter(BodyStallTimeout);
						int length = (int)Math.Min(count - got, (into == null) ? buf.Length : int.MaxValue);
						int num4 = ((into != null) ? (await s.ReadAsync(into.AsMemory((int)got, (int)Math.Min(count - got, 1048576L)), idle.Token)) : (await s.ReadAsync(buf.AsMemory(0, length), idle.Token)));
						int num5 = num4;
						if (num5 <= 0)
						{
							return false;
						}
						got += num5;
						pos += num5;
						progress?.Invoke(spanDone + (pos - from), grand);
					}
					return true;
				}
			}
			return grand;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			return null;
		}
	}

	private static uint Crc32(byte[] data)
	{
		uint num = uint.MaxValue;
		foreach (byte b in data)
		{
			num = CrcTable[(num ^ b) & 0xFF] ^ (num >> 8);
		}
		return num ^ 0xFFFFFFFFu;
	}

	private static async Task<Dictionary<string, byte[]>?> FetchCoreAsync(string url, HashSet<string> wanted, bool exact, IProgress<(long received, long total)>? progress, CancellationToken ct)
	{
		_ = 3;
		try
		{
			if (wanted.Count == 0)
			{
				return null;
			}
			(long, List<CdEntry>)? tuple = await ReadCentralDirectoryAsync(url, ct);
			if (!tuple.HasValue)
			{
				return null;
			}
			long total = tuple.Value.Item1;
			List<(string, ushort, uint, uint, uint)> list = new List<(string, ushort, uint, uint, uint)>();
			foreach (CdEntry item in tuple.Value.Item2)
			{
				string text = (exact ? item.Name.Replace('\\', '/').TrimStart('/') : Path.GetFileName(item.Name));
				if (!string.IsNullOrEmpty(text) && wanted.Contains(text))
				{
					list.Add((text, item.Method, item.CompSize, item.UncompSize, item.LocalOffset));
				}
			}
			if (list.Count == 0)
			{
				return null;
			}
			if (list.Any(((string name, ushort method, uint compSize, uint uncompSize, uint localOffset) tuple2) => (long)tuple2.uncompSize > 1073741824L || (long)tuple2.compSize > 1090519040L) || list.Sum(((string name, ushort method, uint compSize, uint uncompSize, uint localOffset) tuple2) => tuple2.uncompSize) > 2147483648u || list.Sum(((string name, ushort method, uint compSize, uint uncompSize, uint localOffset) tuple2) => tuple2.compSize) > 2181038080u)
			{
				return null;
			}
			long grandTotal = list.Sum(((string name, ushort method, uint compSize, uint uncompSize, uint localOffset) tuple2) => tuple2.compSize) + 1;
			long received = 0L;
			progress?.Report((0L, grandTotal));
			Dictionary<string, byte[]> result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			foreach (var e in list)
			{
				if (e.Item2 != 0 && e.Item2 != 8)
				{
					return null;
				}
				long val = e.Item5 + 30 + 512 + e.Item3;
				byte[] array = await RangeAsync(url, e.Item5, Math.Min(val, total - 1), ct);
				if (array == null || array.Length < 30 || BinaryPrimitives.ReadUInt32LittleEndian(array) != 67324752)
				{
					return null;
				}
				ushort num = BinaryPrimitives.ReadUInt16LittleEndian(array.AsSpan(26));
				ushort num2 = BinaryPrimitives.ReadUInt16LittleEndian(array.AsSpan(28));
				int num3 = 30 + num + num2;
				byte[] array2;
				if (num3 + e.Item3 <= array.Length)
				{
					array2 = array.AsSpan(num3, (int)e.Item3).ToArray();
				}
				else
				{
					long num4 = e.Item5 + num3;
					array2 = (await RangeAsync(url, num4, num4 + e.Item3 - 1, ct)) ?? Array.Empty<byte>();
					if (array2.Length < e.Item3)
					{
						return null;
					}
				}
				byte[] value;
				if (e.Item2 == 0)
				{
					if (array2.LongLength != e.Item4)
					{
						return null;
					}
					value = array2;
				}
				else
				{
					byte[] array3 = await InflateExactAsync(array2, e.Item4, ct);
					if (array3 == null || array3.LongLength != e.Item4)
					{
						return null;
					}
					value = array3;
				}
				result[e.Item1] = value;
				received += e.Item3;
				progress?.Report((received, grandTotal));
			}
			return result;
		}
		catch
		{
			return null;
		}
	}

	private static async Task<byte[]?> InflateExactAsync(byte[] comp, uint expected, CancellationToken ct)
	{
		if ((long)expected > 1073741824L)
		{
			return null;
		}
		using MemoryStream outMs = new MemoryStream((int)Math.Min(expected, 67108864L));
		using DeflateStream ds = new DeflateStream(new MemoryStream(comp), CompressionMode.Decompress);
		byte[] chunk = new byte[81920];
		while (true)
		{
			int num = await ds.ReadAsync(chunk, ct);
			if (num <= 0)
			{
				break;
			}
			if (outMs.Length + num > expected)
			{
				return null;
			}
			outMs.Write(chunk, 0, num);
		}
		return outMs.ToArray();
	}

	private static async Task<long> GetLengthAsync(string url, CancellationToken ct)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.Range = new RangeHeaderValue(0L, 0L);
		using HttpResponseMessage httpResponseMessage = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
		if (httpResponseMessage.StatusCode != HttpStatusCode.PartialContent)
		{
			return -1L;
		}
		return httpResponseMessage.Content.Headers.ContentRange?.Length ?? (-1);
	}

	private static async Task<byte[]?> RangeAsync(string url, long from, long to, CancellationToken ct)
	{
		if (to < from)
		{
			return Array.Empty<byte>();
		}
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.Range = new RangeHeaderValue(from, to);
		using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
		if (resp.StatusCode != HttpStatusCode.PartialContent && resp.StatusCode != HttpStatusCode.OK)
		{
			return null;
		}
		if (resp.StatusCode == HttpStatusCode.OK)
		{
			byte[] item = (await ReadBodyAsync(resp.Content, to + 1, ct)).Item1;
			if (item.Length <= to)
			{
				return null;
			}
			return item.AsSpan((int)from, (int)(to - from + 1)).ToArray();
		}
		(byte[], bool) tuple = await ReadBodyAsync(resp.Content, to - from + 1, ct);
		var (array, _) = tuple;
		return tuple.Item2 ? null : array;
	}

	private static async Task<(byte[] body, bool more)> ReadBodyAsync(HttpContent content, long limit, CancellationToken ct)
	{
		using CancellationTokenSource idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
		idle.CancelAfter(BodyStallTimeout);
		(byte[] body, bool more) result;
		await using (Stream s = await content.ReadAsStreamAsync(idle.Token))
		{
			using MemoryStream ms = new MemoryStream();
			byte[] buf = new byte[81920];
			while (true)
			{
				idle.CancelAfter(BodyStallTimeout);
				long room = limit - ms.Length;
				int num = await s.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, Math.Max(room, 1L))), idle.Token);
				if (num > 0)
				{
					if (room <= 0)
					{
						result = (body: ms.ToArray(), more: true);
						break;
					}
					ms.Write(buf, 0, num);
					continue;
				}
				result = (body: ms.ToArray(), more: false);
				break;
			}
		}
		return result;
	}
}
