using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;
using RageLib.Resources.GTA5;

namespace MiamiGraphics.Core.Injector;

public static class RpfFullScan
{
	public sealed record BrokenEntry(string Path, long Size, string Error, bool Vanilla, string? VanillaNote, bool Suspicious, long FileOffset = -1L, bool SameRecordAsClean = false);

	public sealed record Report(string Archive, long ArchiveBytes, string? CleanArchive, string? CleanNote, int Entries, int NestedArchives, int SuspiciousTotal, int SuspiciousChecked, int OtherTotal, int OtherChecked, int Skipped, IReadOnlyList<BrokenEntry> Broken, int BrokenTotal, int VanillaBrokenTotal, bool TimedOut, string? LastPath, string? OpenError, TimeSpan Elapsed)
	{
		public bool Ok
		{
			get
			{
				if (OpenError == null)
				{
					return BrokenTotal == 0;
				}
				return false;
			}
		}

		public IReadOnlyList<TreeEntry> Tree { get; set; } = Array.Empty<TreeEntry>();

		public IReadOnlyList<TreeEntry> Removed { get; set; } = Array.Empty<TreeEntry>();

		public bool TreeComplete { get; set; }

		public bool TreeDiffed { get; set; }

		public IReadOnlyList<string> LockedNested { get; set; } = Array.Empty<string>();

		public IReadOnlyList<string> ShortWholeResources { get; set; } = Array.Empty<string>();
	}

	public sealed record TreeEntry(string Path, string Kind, long Stored, long Payload, bool Encrypted, bool Compressed, char Mark, string? Error, bool Locked = false);

	private enum Kind
	{
		Resource,
		Binary,
		NestedRpf
	}

	private sealed class Item
	{
		public string Path = "";

		public string Key = "";

		public Kind Kind;

		public Stream Src;

		public long Offset;

		public long Stored;

		public long Payload;

		public long Abs;

		public Item? Parent;

		public bool Compressed;

		public bool Encrypted;

		public uint Sys;

		public uint Gfx;

		public string Name = "";

		public string? PreError;

		public bool Locked;

		public long ShortWhole;
	}

	private sealed class Counters
	{
		public int Nested;
	}

	private sealed class State
	{
		public bool TimedOut;

		public string? LastPath;

		public readonly Stopwatch Clock = Stopwatch.StartNew();

		public TimeSpan Budget;

		public CancellationToken Ct;

		public bool ShouldStop()
		{
			if (TimedOut)
			{
				return true;
			}
			if (Ct.IsCancellationRequested || Clock.Elapsed > Budget)
			{
				TimedOut = true;
			}
			return TimedOut;
		}
	}

	private sealed class Index
	{
		public readonly List<Item> Items = new List<Item>();

		public readonly Dictionary<string, Item> ByKey = new Dictionary<string, Item>(StringComparer.Ordinal);
	}

	private sealed class EndProbeStream : Stream
	{
		private readonly byte[] _src;

		private readonly int _offset;

		private readonly int _length;

		private readonly int _chunk;

		private int _pos;

		public bool AskedPastEnd { get; private set; }

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => _length;

		public override long Position
		{
			get
			{
				return _pos;
			}
			set
			{
				throw new NotSupportedException();
			}
		}

		public EndProbeStream(byte[] src, int offset, int length, int chunk)
		{
			_src = src;
			_offset = offset;
			_length = length;
			_chunk = chunk;
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			if (count <= 0)
			{
				return 0;
			}
			int num = Math.Min(Math.Min(count, _chunk), _length - _pos);
			if (num <= 0)
			{
				AskedPastEnd = true;
				return 0;
			}
			Buffer.BlockCopy(_src, _offset + _pos, buffer, offset, num);
			_pos += num;
			return num;
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException();
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}
	}

	private sealed class SliceStream : Stream
	{
		private readonly Stream _base;

		private readonly long _offset;

		private readonly long _length;

		private long _pos;

		public override bool CanRead => true;

		public override bool CanSeek => true;

		public override bool CanWrite => false;

		public override long Length => _length;

		public override long Position
		{
			get
			{
				return _pos;
			}
			set
			{
				_pos = value;
			}
		}

		public SliceStream(Stream baseStream, long offset, long length)
		{
			_base = baseStream;
			_offset = offset;
			_length = length;
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			long num = _length - _pos;
			if (num <= 0 || count <= 0)
			{
				return 0;
			}
			_base.Position = _offset + _pos;
			int num2 = _base.Read(buffer, offset, (int)Math.Min(count, num));
			_pos += num2;
			return num2;
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			_pos = origin switch
			{
				SeekOrigin.Begin => offset, 
				SeekOrigin.Current => _pos + offset, 
				_ => _length + offset, 
			};
			return _pos;
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}
	}

	private const uint Rpf7Ident = 1380992567u;

	private const uint NamesLockBit = 2147483648u;

	private const int EndProbeChunk = 64;

	private const int MaxListed = 200;

	private const long ReadLimit = 268435456L;

	private const long EncryptedReadLimit = 67108864L;

	private const string ShortFileText = "файл короче, чем записано в оглавлении";

	public static Report Scan(string rpfPath, TimeSpan budget, string? cleanRpfPath = null, CancellationToken ct = default(CancellationToken))
	{
		return ScanCore(rpfPath, budget, cleanRpfPath, ct, int.MaxValue);
	}

	internal static Report ScanCore(string rpfPath, TimeSpan budget, string? cleanRpfPath, CancellationToken ct, int maxChecks)
	{
		State state = new State
		{
			Budget = budget,
			Ct = ct
		};
		Counters counters = new Counters();
		long archiveBytes = 0L;
		string openError = null;
		string cleanArchive = null;
		string cleanNote = null;
		int entries = 0;
		int num = 0;
		int num2 = 0;
		int otherTotal = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		List<BrokenEntry> list = new List<BrokenEntry>();
		List<TreeEntry> tree = new List<TreeEntry>();
		List<TreeEntry> removed = new List<TreeEntry>();
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		bool flag = false;
		bool flag2 = false;
		List<IDisposable> list4 = new List<IDisposable>();
		FileStream fileStream = null;
		FileStream fileStream2 = null;
		try
		{
			FileInfo fileInfo = new FileInfo(rpfPath);
			if (!fileInfo.Exists)
			{
				openError = "файла нет";
			}
			else
			{
				archiveBytes = fileInfo.Length;
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				if (pC_NG_KEYS == null || pC_NG_KEYS.Length <= 0)
				{
					openError = "NG-ключи не загружены";
				}
				else
				{
					Dictionary<string, Item> cleanMap = null;
					bool flag3 = false;
					if (string.IsNullOrWhiteSpace(cleanRpfPath))
					{
						cleanNote = "чистый update.rpf не задан - сверка только по путям, которые правит лаунчер";
					}
					else if (!File.Exists(cleanRpfPath))
					{
						cleanNote = "чистого update.rpf нет по пути " + cleanRpfPath + " - сверка только по путям";
					}
					else
					{
						try
						{
							fileStream2 = new FileStream(cleanRpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
							Index index = new Index();
							IndexDir(OpenRoot(fileStream2, new string[2]
							{
								Path.GetFileName(cleanRpfPath),
								fileInfo.Name
							}, list4).archive_.Root, "", fileStream2, index, state, list4, null, 0L);
							cleanMap = index.ByKey;
							cleanArchive = cleanRpfPath;
							flag3 = !state.TimedOut;
						}
						catch (Exception ex)
						{
							cleanMap = null;
							cleanNote = "чистый update.rpf не открылся (" + Describe(ex) + ") - сверка только по путям";
						}
					}
					fileStream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
					Index index2 = new Index();
					IndexDir(OpenRoot(fileStream, new string[1] { fileInfo.Name }, list4).archive_.Root, "", fileStream, index2, state, list4, counters, 0L);
					entries = index2.Items.Count;
					list2.AddRange(from i in index2.Items
						where i.Locked
						select i.Path);
					flag = !state.TimedOut;
					flag2 = (cleanMap != null) & flag3 & flag;
					BuildTree(index2, flag2 ? cleanMap : null, tree, removed);
					List<(Item it, int i, int p)> list5 = (from x in index2.Items.Select((Item it, int i) => (it: it, i: i, p: Priority(it, cleanMap)))
						orderby x.p, x.i
						select x).ToList();
					num = Enumerable.Count(list5, ((Item it, int i, int p) x) => x.p < 2);
					otherTotal = list5.Count - num;
					int num7 = 0;
					foreach (var item in list5)
					{
						if (num7 >= maxChecks)
						{
							state.TimedOut = true;
							break;
						}
						if (state.ShouldStop())
						{
							break;
						}
						num7++;
						state.LastPath = item.it.Path;
						bool flag4 = item.p < 2;
						if (flag4)
						{
							num2++;
						}
						else
						{
							num3++;
						}
						bool skipped = false;
						string text;
						try
						{
							text = Verify(item.it, out skipped);
						}
						catch (Exception ex2)
						{
							text = Describe(ex2);
						}
						if (skipped)
						{
							num4++;
						}
						else
						{
							if (text == null)
							{
								continue;
							}
							if (item.it.ShortWhole > 0 && !SameChain(item.it, cleanMap))
							{
								list3.Add(item.it.Path);
								continue;
							}
							var (flag5, vanillaNote) = VanillaCheck(item.it, cleanMap);
							if (flag5)
							{
								num6++;
							}
							else
							{
								num5++;
							}
							list.Add(new BrokenEntry(item.it.Path, item.it.Stored, text, flag5, vanillaNote, flag4, item.it.Abs, SameChain(item.it, cleanMap)));
						}
					}
				}
			}
		}
		catch (Exception ex3)
		{
			openError = Describe(ex3);
		}
		foreach (IDisposable item2 in list4)
		{
			try
			{
				item2.Dispose();
			}
			catch
			{
			}
		}
		fileStream?.Dispose();
		fileStream2?.Dispose();
		List<BrokenEntry> broken = list.OrderBy((BrokenEntry b) => b.Vanilla).Take(200).ToList();
		return new Report(rpfPath, archiveBytes, cleanArchive, cleanNote, entries, counters.Nested, num, num2, otherTotal, num3, num4, broken, num5, num6, state.TimedOut, state.LastPath, openError, state.Clock.Elapsed)
		{
			Tree = tree,
			Removed = removed,
			TreeComplete = flag,
			TreeDiffed = flag2,
			LockedNested = list2,
			ShortWholeResources = list3
		};
	}

	private static void BuildTree(Index live, Dictionary<string, Item>? clean, List<TreeEntry> tree, List<TreeEntry> removed)
	{
		foreach (Item item in live.Items)
		{
			char mark = ' ';
			if (clean != null)
			{
				if (!clean.TryGetValue(item.Key, out Item value))
				{
					mark = '+';
				}
				else if (value.Kind != item.Kind || value.Stored != item.Stored || value.Payload != item.Payload || value.Sys != item.Sys || value.Gfx != item.Gfx || value.Encrypted != item.Encrypted || value.Compressed != item.Compressed)
				{
					mark = '*';
				}
				else if (value.Offset != item.Offset)
				{
					mark = '~';
				}
			}
			tree.Add(ToTree(item, mark));
		}
		if (clean == null)
		{
			return;
		}
		foreach (Item value2 in clean.Values)
		{
			if (!live.ByKey.ContainsKey(value2.Key))
			{
				removed.Add(ToTree(value2, '-'));
			}
		}
		removed.Sort((TreeEntry a, TreeEntry b) => string.CompareOrdinal(SortKey(a.Path), SortKey(b.Path)));
	}

	private static TreeEntry ToTree(Item it, char mark)
	{
		string path = it.Path;
		return new TreeEntry(path, it.Kind switch
		{
			Kind.Resource => "рес", 
			Kind.NestedRpf => "rpf", 
			_ => "файл", 
		}, it.Stored, it.Payload, it.Encrypted, it.Compressed, mark, it.PreError, it.Locked);
	}

	private static string SortKey(string path)
	{
		return path.ToLowerInvariant().Replace('/', '\u0001');
	}

	public static string TreeSummary(Report r)
	{
		if (r.OpenError != null)
		{
			return "не снято: архив не открылся";
		}
		string text = $"{r.Tree.Count:N0} записей, вложенных rpf {r.NestedArchives}";
		if (!r.TreeComplete)
		{
			text += " (оглавление прочитано не до конца)";
		}
		if (r.TreeDiffed)
		{
			return text + $"; отличий от чистого: новых {Enumerable.Count(r.Tree, (TreeEntry t) => t.Mark == '+')}, других {Enumerable.Count(r.Tree, (TreeEntry t) => t.Mark == '*')}, переписанных {Enumerable.Count(r.Tree, (TreeEntry t) => t.Mark == '~')}, удалённых {r.Removed.Count}";
		}
		return text + "; без сверки с чистым";
	}

	public static IReadOnlyList<string> FormatTree(Report r)
	{
		List<string> list = new List<string>
		{
			$"Дерево update.rpf: {r.Archive}  ({r.ArchiveBytes / 1048576:N0} МБ)",
			r.TreeDiffed ? ("Сверка с чистым: " + r.CleanArchive) : ("Сверка с чистым: " + (r.CleanNote ?? ((r.CleanArchive != null) ? "оглавление чистого прочитано не до конца" : "нет"))),
			"Сводка: " + TreeSummary(r)
		};
		if (r.OpenError != null)
		{
			list.Add("АРХИВ НЕ ОТКРЫЛСЯ: " + r.OpenError);
			return list;
		}
		if (!r.TreeComplete)
		{
			list.Add("ОГЛАВЛЕНИЕ ПРОЧИТАНО НЕ ДО КОНЦА (вышло время), остановились на: " + r.LastPath);
		}
		list.Add("Метки: + нет в чистом, * другой размер или флаги, ~ тот же размер на другом месте (переписана), - есть только в чистом, ! битая. Тот же размер на том же месте считается как в чистом: содержимое не сравнивается.");
		list.Add("Размер - в архиве, байты; «→ N» - распакованный; рес - ресурс RSC7, rpf - вложенный архив, шифр - зашифрована.");
		HashSet<string> hashSet = new HashSet<string>(from b in r.Broken
			where !b.Vanilla
			select b.Path, StringComparer.OrdinalIgnoreCase);
		List<TreeEntry> list2 = r.Tree.OrderBy((TreeEntry t) => SortKey(t.Path), StringComparer.Ordinal).ToList();
		if (r.TreeDiffed)
		{
			List<TreeEntry> list3 = list2.Where((TreeEntry t) => t.Mark != ' ').Concat(r.Removed).OrderBy((TreeEntry t) => SortKey(t.Path), StringComparer.Ordinal)
				.ToList();
			list.Add("");
			list.Add($"=== ОТЛИЧИЯ ОТ ЧИСТОГО: {list3.Count} ===");
			foreach (TreeEntry item in list3)
			{
				list.Add($"{item.Mark} {item.Path}  {Describe(item)}");
			}
		}
		list.Add("");
		list.Add("=== ДЕРЕВО ===");
		List<string> list4 = new List<string>();
		foreach (TreeEntry item2 in list2)
		{
			string[] array = item2.Path.Split('/');
			int num = array.Length - 1;
			int num2;
			for (num2 = 0; num2 < list4.Count && num2 < num && string.Equals(list4[num2], array[num2], StringComparison.OrdinalIgnoreCase); num2++)
			{
			}
			list4.RemoveRange(num2, list4.Count - num2);
			for (int num3 = num2; num3 < num; num3++)
			{
				list.Add(new string(' ', num3 * 2) + "  " + array[num3] + "/");
				list4.Add(array[num3]);
			}
			char c = ((hashSet.Contains(item2.Path) || item2.Error != null) ? '!' : item2.Mark);
			list.Add(new string(' ', num * 2) + c + " " + array[^1] + "  " + Describe(item2));
			if (item2.Kind == "rpf")
			{
				list4.Add(array[^1]);
			}
		}
		return list;
	}

	private static string Describe(TreeEntry t)
	{
		StringBuilder stringBuilder = new StringBuilder().Append(t.Stored.ToString("N0"));
		if (t.Payload > 0 && t.Payload != t.Stored)
		{
			stringBuilder.Append(" → ").Append(t.Payload.ToString("N0"));
		}
		if (t.Kind != "файл")
		{
			stringBuilder.Append(' ').Append(t.Kind);
		}
		if (t.Locked)
		{
			stringBuilder.Append(" замок");
		}
		if (t.Encrypted)
		{
			stringBuilder.Append(" шифр");
		}
		if (t.Error != null)
		{
			stringBuilder.Append("  [").Append(t.Error).Append(']');
		}
		return stringBuilder.ToString();
	}

	public static string Summary(Report r)
	{
		if (r.OpenError != null)
		{
			return "архив не открылся: " + r.OpenError;
		}
		string text = ((r.BrokenTotal == 0) ? "битых записей нет" : $"БИТЫХ ЗАПИСЕЙ: {r.BrokenTotal}");
		int num = Enumerable.Count(r.Broken, (BrokenEntry b) => !b.Vanilla && b.SameRecordAsClean);
		if (num > 0)
		{
			text += $" (из них записей игры на своём месте с чужими байтами: {num} - недописанный файл)";
		}
		if (r.VanillaBrokenTotal > 0)
		{
			text += $", ванильных битых (не наши): {r.VanillaBrokenTotal}";
		}
		text += ClosedByAuthor(r);
		text += $"; проверено подозрительных {r.SuspiciousChecked} из {r.SuspiciousTotal}, прочих {r.OtherChecked} из {r.OtherTotal}";
		if (r.TimedOut)
		{
			text += " (до конца не дошла)";
		}
		return text;
	}

	private static string ClosedByAuthor(Report r)
	{
		List<string> list = new List<string>();
		if (r.LockedNested.Count > 0)
		{
			list.Add($"вложенных rpf с замком {r.LockedNested.Count} (первый - {r.LockedNested[0]})");
		}
		if (r.ShortWholeResources.Count > 0)
		{
			list.Add($"ресурсов короче страниц с целым потоком {r.ShortWholeResources.Count} (первый - {r.ShortWholeResources[0]})");
		}
		if (list.Count != 0)
		{
			return ", закрыто автором сборки (игра читает, не битое): " + string.Join(", ", list);
		}
		return "";
	}

	public static IReadOnlyList<string> Format(Report r)
	{
		List<string> list = new List<string>
		{
			$"Архив: {r.Archive}  ({r.ArchiveBytes / 1048576:N0} МБ)",
			(r.CleanArchive != null) ? ("Чистая копия для сверки: " + r.CleanArchive) : ("Сверка с чистым: " + (r.CleanNote ?? "нет")),
			$"Записей в архиве: {r.Entries} (вложенных rpf открыто: {r.NestedArchives}), время {r.Elapsed.TotalSeconds:0.0} с",
			$"Проверено подозрительных {r.SuspiciousChecked} из {r.SuspiciousTotal}, прочих {r.OtherChecked} из {r.OtherTotal}" + ((r.Skipped > 0) ? $"; без распаковки (зашифрованные большие): {r.Skipped}" : "")
		};
		if (r.OpenError != null)
		{
			list.Add("АРХИВ НЕ ОТКРЫЛСЯ: " + r.OpenError);
		}
		if (r.TimedOut)
		{
			list.Add("ПРОВЕРКА НЕ ДОШЛА ДО КОНЦА (вышло время), остановились на: " + r.LastPath);
		}
		List<BrokenEntry> list2 = r.Broken.Where((BrokenEntry b) => !b.Vanilla).ToList();
		List<BrokenEntry> list3 = r.Broken.Where((BrokenEntry b) => b.Vanilla).ToList();
		List<string> list4 = list;
		string item;
		if (r.BrokenTotal != 0)
		{
			item = $"БИТЫХ ЗАПИСЕЙ: {r.BrokenTotal}" + ((r.BrokenTotal > list2.Count) ? $" (ниже первые {list2.Count})" : "");
		}
		else
		{
			item = ((r.OpenError == null) ? "Битых записей нет." : "Битых записей не выписано (архив не открылся).");
		}
		list4.Add(item);
		if (list2.Count > 0 && list2.Any((BrokenEntry b) => b.FileOffset >= 0))
		{
			List<long> source = (from b in list2
				where b.FileOffset >= 0
				select b.FileOffset).ToList();
			list.Add($"Битые лежат в файле от {source.Min() / 1048576:N0} МБ до {source.Max() / 1048576:N0} МБ (смещение каждой - ниже).");
		}
		int num = Enumerable.Count(list2, (BrokenEntry b) => b.SameRecordAsClean);
		if (num > 0)
		{
			list.Add($"Из них {num} - записи игры на своём месте (оглавление как в чистом), а байты не её: файл дописан не до конца. " + "Так оставляет оборванный ремонт Rockstar Launcher (Majestic гасит его по таймауту), установки лаунчера так не пишут (bug-001211).");
		}
		foreach (BrokenEntry item2 in list2)
		{
			list.Add($"  {(item2.Suspicious ? "[подозрительная] " : "")}{(item2.SameRecordAsClean ? "[как в чистом] " : "")}{item2.Path}  [{item2.Size:N0} б{((item2.FileOffset >= 0) ? $", смещение {item2.FileOffset:N0}" : "")}]  {item2.Error}");
		}
		if (r.VanillaBrokenTotal > 0)
		{
			list.Add($"Ванильные битые (не наши): {r.VanillaBrokenTotal}" + ((r.VanillaBrokenTotal > list3.Count) ? $" (ниже первые {list3.Count})" : ""));
			foreach (BrokenEntry item3 in list3)
			{
				list.Add($"  {item3.Path}  [{item3.Size:N0} б]  {item3.VanillaNote}; {item3.Error}");
			}
		}
		if (r.LockedNested.Count > 0)
		{
			list.Add($"Вложенные rpf с замком автора (OpenIV их не открывает, игра читает): {r.LockedNested.Count}");
			foreach (string item4 in r.LockedNested.Take(200))
			{
				list.Add("  " + item4);
			}
		}
		if (r.ShortWholeResources.Count > 0)
		{
			list.Add($"Ресурсы сборки короче своих страниц, поток целый (игра дочитывает нулями, не битые): {r.ShortWholeResources.Count}");
			foreach (string item5 in r.ShortWholeResources.Take(200))
			{
				list.Add("  " + item5);
			}
		}
		return list;
	}

	internal static RageArchiveWrapper7 OpenRoot(Stream fs, string[] names, List<IDisposable> keep)
	{
		Exception ex = null;
		foreach (string item in names.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(fs, item, leaveOpen: true);
				keep.Add(rageArchiveWrapper);
				return rageArchiveWrapper;
			}
			catch (Exception ex2)
			{
				ex = ex2;
			}
		}
		throw ex ?? new InvalidDataException("archive not opened");
	}

	private static void IndexDir(RageArchiveDirectory7 dir, string prefix, Stream src, Index idx, State s, List<IDisposable> keep, Counters? counters, long baseAbs, Item? parent = null)
	{
		foreach (IRageArchiveEntry7 file in dir.Files)
		{
			if (s.ShouldStop())
			{
				return;
			}
			Item item = null;
			if (!(file is RageArchiveResourceFile7 rageArchiveResourceFile))
			{
				if (file is RageArchiveBinaryFile7 rageArchiveBinaryFile)
				{
					bool flag = rageArchiveBinaryFile.FileSize != 0;
					item = new Item
					{
						Kind = Kind.Binary,
						Name = rageArchiveBinaryFile.Name,
						Offset = (long)rageArchiveBinaryFile.FileOffset * 512L,
						Stored = (flag ? rageArchiveBinaryFile.FileSize : rageArchiveBinaryFile.FileUncompressedSize),
						Payload = rageArchiveBinaryFile.FileUncompressedSize,
						Compressed = flag,
						Encrypted = rageArchiveBinaryFile.IsEncrypted
					};
					if (rageArchiveBinaryFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && !flag && !rageArchiveBinaryFile.IsEncrypted)
					{
						item.Kind = Kind.NestedRpf;
					}
				}
			}
			else
			{
				item = new Item
				{
					Kind = Kind.Resource,
					Name = rageArchiveResourceFile.Name,
					Offset = (long)rageArchiveResourceFile.FileOffset * 512L,
					Stored = rageArchiveResourceFile.FileSize,
					Sys = rageArchiveResourceFile.SystemFlags,
					Gfx = rageArchiveResourceFile.GraphicsFlags,
					Payload = ResourceFile_GTA5_pc.PayloadSizeFromFlags(rageArchiveResourceFile.SystemFlags, rageArchiveResourceFile.GraphicsFlags)
				};
			}
			if (item != null)
			{
				item.Src = src;
				item.Abs = baseAbs + item.Offset;
				item.Parent = parent;
				item.Path = prefix + item.Name;
				item.Key = item.Path.ToLowerInvariant();
				idx.Items.Add(item);
				idx.ByKey[item.Key] = item;
				if (item.Kind == Kind.NestedRpf)
				{
					DescendNested(item, idx, s, keep, counters);
				}
			}
		}
		foreach (RageArchiveDirectory7 directory in dir.Directories)
		{
			if (s.TimedOut)
			{
				break;
			}
			IndexDir(directory, prefix + directory.Name + "/", src, idx, s, keep, counters, baseAbs, parent);
		}
	}

	private static void DescendNested(Item it, Index idx, State s, List<IDisposable> keep, Counters? counters)
	{
		if (it.Offset < 0 || it.Offset + it.Stored > it.Src.Length)
		{
			it.PreError = $"вложенный rpf выходит за конец файла (смещение {it.Offset}, размер {it.Stored}, длина {it.Src.Length})";
			return;
		}
		try
		{
			SliceStream sliceStream = new SliceStream(it.Src, it.Offset, it.Stored);
			byte[] array = new byte[16];
			int num = ReadFully(sliceStream, array, array.Length);
			if (num < 4)
			{
				it.PreError = "вложенный rpf короче 4 байт";
				return;
			}
			if (BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				it.PreError = "вложенный rpf без RPF7-магии";
				return;
			}
			bool flag = num >= 12 && (BitConverter.ToUInt32(array, 8) & 0x80000000u) != 0;
			sliceStream.Position = 0L;
			RageArchiveWrapper7 rageArchiveWrapper = (flag ? RageArchiveWrapper7.OpenReadOnlyAcceptingLock(sliceStream, it.Name, leaveOpen: true) : RageArchiveWrapper7.Open(sliceStream, it.Name, leaveOpen: true));
			it.Locked = flag;
			keep.Add(rageArchiveWrapper);
			if (counters != null)
			{
				counters.Nested++;
			}
			IndexDir(rageArchiveWrapper.archive_.Root, it.Path + "/", sliceStream, idx, s, keep, counters, it.Abs, it);
		}
		catch (Exception ex)
		{
			it.PreError = "вложенный rpf не открылся: " + Describe(ex);
		}
	}

	private static int Priority(Item it, Dictionary<string, Item>? clean)
	{
		if (clean != null && (!clean.TryGetValue(it.Key, out Item value) || !SameEntry(it, value)))
		{
			return 0;
		}
		if (!IsOurPath(it.Key))
		{
			return 2;
		}
		return 1;
	}

	private static bool SameChain(Item it, Dictionary<string, Item>? clean)
	{
		if (clean == null)
		{
			return false;
		}
		for (Item item = it; item != null; item = item.Parent)
		{
			if (!clean.TryGetValue(item.Key, out Item value) || !SameEntry(item, value))
			{
				return false;
			}
		}
		return true;
	}

	private static bool SameEntry(Item a, Item b)
	{
		if (a.Kind == b.Kind && a.Offset == b.Offset && a.Stored == b.Stored && a.Payload == b.Payload && a.Sys == b.Sys && a.Gfx == b.Gfx && a.Encrypted == b.Encrypted)
		{
			return a.Compressed == b.Compressed;
		}
		return false;
	}

	internal static bool IsOurPath(string key)
	{
		if (key.StartsWith("dlc_patch/", StringComparison.Ordinal))
		{
			return true;
		}
		if (key.StartsWith("x64/patch/data/effects/", StringComparison.Ordinal))
		{
			return true;
		}
		if (key.StartsWith("common/data/", StringComparison.Ordinal) && (key.Contains("gameconfig", StringComparison.Ordinal) || key.Contains("dlclist", StringComparison.Ordinal) || key.Contains("extratitleupdatedata", StringComparison.Ordinal)))
		{
			return true;
		}
		string[] array = key.Split('/');
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].StartsWith("miami_", StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	private static string? Verify(Item it, out bool skipped)
	{
		skipped = false;
		if (it.PreError != null)
		{
			return it.PreError;
		}
		if (it.Kind == Kind.NestedRpf)
		{
			return null;
		}
		if (it.Offset < 0 || it.Offset + it.Stored > it.Src.Length)
		{
			return $"запись выходит за конец файла (смещение {it.Offset}, размер {it.Stored}, длина {it.Src.Length})";
		}
		if (it.Stored == 0L)
		{
			return null;
		}
		if (it.Kind == Kind.Resource)
		{
			if (it.Stored > 268435456)
			{
				skipped = true;
				return null;
			}
			byte[] array = ReadStored(it);
			if (array == null)
			{
				return "файл короче, чем записано в оглавлении";
			}
			return ResourceError(array, it);
		}
		if (it.Encrypted)
		{
			if (it.Stored > 67108864 || it.Payload > 67108864)
			{
				skipped = true;
				return null;
			}
			byte[] array2 = ReadStored(it);
			if (array2 == null)
			{
				return "файл короче, чем записано в оглавлении";
			}
			try
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(it.Name) + (int)it.Payload + 61) % 101u;
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				byte[] array3 = ((pC_NG_KEYS != null) ? pC_NG_KEYS[num] : null);
				if (array3 != null && array3.Length != 0)
				{
					array2 = GTA5Crypto.Decrypt(array2, array3);
				}
				if (it.Compressed)
				{
					return InflateError(array2, 0, it.Payload);
				}
				return null;
			}
			catch (Exception ex)
			{
				return "не расшифровывается или не распаковывается: " + Describe(ex);
			}
		}
		if (it.Compressed)
		{
			if (it.Stored > 268435456)
			{
				skipped = true;
				return null;
			}
			byte[] array4 = ReadStored(it);
			if (array4 == null)
			{
				return "файл короче, чем записано в оглавлении";
			}
			return InflateError(array4, 0, it.Payload);
		}
		return null;
	}

	private static string? ResourceError(byte[] raw, Item it)
	{
		long payload = it.Payload;
		if (raw.Length >= 16 && raw[0] == 82 && raw[1] == 83 && raw[2] == 67 && raw[3] == 55 && payload > 0 && raw.Length - 16 == payload)
		{
			return null;
		}
		if (raw.Length > 16 && InflatesTo(raw, 16, payload))
		{
			return null;
		}
		if (raw.Length != 0 && InflatesTo(raw, 0, payload))
		{
			return null;
		}
		if (raw.Length > 16 && payload > 0)
		{
			(long, bool)? tuple = InflateWhole(raw, 16);
			if (tuple.HasValue)
			{
				(long, bool) valueOrDefault = tuple.GetValueOrDefault();
				if (valueOrDefault.Item2 && valueOrDefault.Item1 > 0 && valueOrDefault.Item1 < payload)
				{
					(it.ShortWhole, _) = valueOrDefault;
					return $"ресурс короче своих страниц: поток целый, распаковалось {valueOrDefault.Item1} б из {payload} б по флагам";
				}
			}
		}
		return $"ресурс не распаковывается (в архиве {raw.Length} б, по флагам ожидалось {payload} б)";
	}

	private static (long Total, bool Whole)? InflateWhole(byte[] src, int offset)
	{
		try
		{
			using EndProbeStream endProbeStream = new EndProbeStream(src, offset, src.Length - offset, 64);
			long item;
			using (DeflateStream s = new DeflateStream(endProbeStream, CompressionMode.Decompress, leaveOpen: true))
			{
				item = CountAll(s);
			}
			return (item, !endProbeStream.AskedPastEnd && endProbeStream.Position == endProbeStream.Length);
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	private static string? InflateError(byte[] buf, int offset, long expectedPayload)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(buf, offset, buf.Length - offset, writable: false);
			using DeflateStream s = new DeflateStream(stream, CompressionMode.Decompress);
			long num = CountAll(s);
			return (num == expectedPayload) ? null : $"распаковалось {num} б, по оглавлению {expectedPayload}";
		}
		catch (InvalidDataException ex)
		{
			return "не распаковывается: " + ex.Message;
		}
	}

	private static bool InflatesTo(byte[] src, int offset, long expected)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(src, offset, src.Length - offset, writable: false);
			using DeflateStream s = new DeflateStream(stream, CompressionMode.Decompress);
			long num = CountAll(s);
			return (expected > 0) ? (num == expected) : (num > 0);
		}
		catch (InvalidDataException)
		{
			return false;
		}
	}

	private static (bool Vanilla, string? Note) VanillaCheck(Item it, Dictionary<string, Item>? clean)
	{
		if (clean == null || !clean.TryGetValue(it.Key, out Item value))
		{
			return (Vanilla: false, Note: null);
		}
		try
		{
			if (value.Kind == it.Kind && value.Stored == it.Stored && InRange(it) && InRange(value) && SameBytes(it, value))
			{
				return (Vanilla: true, Note: "побайтно совпадает с чистым update.rpf");
			}
			string text = Verify(value, out var skipped);
			if (!skipped && text != null)
			{
				return (Vanilla: true, Note: "и в чистом update.rpf не читается: " + text);
			}
		}
		catch
		{
		}
		return (Vanilla: false, Note: null);
	}

	private static bool InRange(Item it)
	{
		if (it.Offset >= 0)
		{
			return it.Offset + it.Stored <= it.Src.Length;
		}
		return false;
	}

	private static bool SameBytes(Item a, Item b)
	{
		byte[] array = new byte[1048576];
		byte[] array2 = new byte[1048576];
		for (long num = 0L; num < a.Stored; num += array.Length)
		{
			int num2 = (int)Math.Min(array.Length, a.Stored - num);
			a.Src.Position = a.Offset + num;
			b.Src.Position = b.Offset + num;
			if (ReadFully(a.Src, array, num2) < num2 || ReadFully(b.Src, array2, num2) < num2)
			{
				return false;
			}
			if (!array.AsSpan(0, num2).SequenceEqual(array2.AsSpan(0, num2)))
			{
				return false;
			}
		}
		return true;
	}

	private static byte[]? ReadStored(Item it)
	{
		byte[] array = new byte[it.Stored];
		it.Src.Position = it.Offset;
		if (ReadFully(it.Src, array, array.Length) >= array.Length)
		{
			return array;
		}
		return null;
	}

	private static long CountAll(Stream s)
	{
		byte[] array = new byte[65536];
		long num = 0L;
		int num2;
		while ((num2 = s.Read(array, 0, array.Length)) > 0)
		{
			num += num2;
		}
		return num;
	}

	private static int ReadFully(Stream s, byte[] buf, int want)
	{
		int i;
		int num;
		for (i = 0; i < want; i += num)
		{
			num = s.Read(buf, i, want - i);
			if (num <= 0)
			{
				break;
			}
		}
		return i;
	}

	private static string Describe(Exception ex)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			stringBuilder.Append((stringBuilder.Length == 0) ? "" : " <- ").Append(ex2.GetType().Name).Append(": ")
				.Append(ex2.Message);
		}
		return stringBuilder.ToString();
	}
}
