#define TRACE
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class InstallTransaction : IDisposable
{
	public sealed record RecoveredTransaction(string Id, string Section, string ModId, string Outcome);

	public sealed record RecoveryReport(IReadOnlyList<RecoveredTransaction> Items)
	{
		public bool Any => Items.Count > 0;
	}

	internal sealed class TxJournal
	{
		public int SchemaVersion { get; set; } = 1;

		public string Id { get; set; } = "";

		public string Section { get; set; } = "";

		public string ModId { get; set; } = "";

		public string Phase { get; set; } = "active";

		public DateTime CreatedAt { get; set; }

		public List<TxItem> Items { get; set; } = new List<TxItem>();
	}

	internal sealed class TxItem
	{
		public const string Replace = "replace";

		public const string InPlace = "inplace";

		public string Path { get; set; } = "";

		public string Kind { get; set; } = "replace";

		public bool Existed { get; set; }

		public string? Snapshot { get; set; }

		public bool Copied { get; set; }
	}

	public const string SnapshotMarker = ".mgtx-";

	private const string JournalName = "journal.json";

	private const string PhaseActive = "active";

	private const string PhaseCommitted = "committed";

	public static Action<string>? Log;

	internal static Action<InstallTransaction>? AfterCommitPointForTests;

	private static readonly ConcurrentDictionary<string, byte> ActiveIds = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

	private static readonly ConcurrentDictionary<string, byte> KnownRoots = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

	private static readonly JsonSerializerOptions JournalJson = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private readonly TxJournal _journal;

	private readonly List<RpfUndoLog> _inPlace = new List<RpfUndoLog>();

	private readonly object _gate = new object();

	private bool _finished;

	public static string DefaultRoot => Path.Combine(AppDataRoot.DefaultBase, "install_tx");

	public string Id { get; }

	public string Section { get; }

	public string ModId { get; }

	public string JournalDir { get; }

	public IReadOnlyList<string> ProtectedPaths
	{
		get
		{
			lock (_gate)
			{
				return _journal.Items.Select((TxItem i) => i.Path).ToList();
			}
		}
	}

	private InstallTransaction(string root, string section, string modId)
	{
		Id = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 10);
		Section = section;
		ModId = modId;
		JournalDir = Path.Combine(root, Id);
		_journal = new TxJournal
		{
			Id = Id,
			Section = section,
			ModId = modId,
			Phase = "active",
			CreatedAt = DateTime.UtcNow
		};
	}

	public static InstallTransaction Begin(string section, string modId, string? root = null)
	{
		root = Path.GetFullPath(root ?? DefaultRoot);
		Hook(root);
		InstallTransaction installTransaction = new InstallTransaction(root, section, modId);
		Directory.CreateDirectory(installTransaction.JournalDir);
		ActiveIds[installTransaction.Id] = 1;
		try
		{
			installTransaction.SaveJournal();
		}
		catch
		{
			ActiveIds.TryRemove(installTransaction.Id, out var _);
			throw;
		}
		Write($"{installTransaction.Id}: начата ({section}, {modId})");
		return installTransaction;
	}

	public void Protect(string path)
	{
		string full = Path.GetFullPath(path);
		lock (_gate)
		{
			ThrowIfFinished();
			if (_journal.Items.Any((TxItem i) => SamePath(i.Path, full)))
			{
				return;
			}
			if (Directory.Exists(full))
			{
				throw new InvalidOperationException(full + ": папка, а не файл");
			}
			bool flag = File.Exists(full);
			TxItem txItem = new TxItem
			{
				Path = full,
				Kind = "replace",
				Existed = flag,
				Snapshot = (flag ? (full + ".mgtx-" + Id) : null)
			};
			_journal.Items.Add(txItem);
			SaveJournal();
			if (flag)
			{
				if (File.Exists(txItem.Snapshot))
				{
					File.Delete(txItem.Snapshot);
				}
				if (!RollbackPoint.TryHardLink(full, txItem.Snapshot))
				{
					File.Copy(full, txItem.Snapshot, overwrite: false);
					AtomicFile.FlushToDisk(txItem.Snapshot);
					txItem.Copied = true;
					SaveJournal();
				}
			}
		}
	}

	public RpfUndoLog JournalInPlace(string path)
	{
		string full = Path.GetFullPath(path);
		lock (_gate)
		{
			ThrowIfFinished();
			if (_journal.Items.Any((TxItem i) => SamePath(i.Path, full)))
			{
				throw new InvalidOperationException(full + ": уже под транзакцией");
			}
			_journal.Items.Add(new TxItem
			{
				Path = full,
				Kind = "inplace",
				Existed = File.Exists(full)
			});
			SaveJournal();
			RpfUndoLog rpfUndoLog = RpfUndoLog.Begin(full);
			_inPlace.Add(rpfUndoLog);
			return rpfUndoLog;
		}
	}

	public void Commit()
	{
		lock (_gate)
		{
			ThrowIfFinished();
			foreach (TxItem item in _journal.Items.Where((TxItem i) => i.Kind == "replace"))
			{
				if (File.Exists(item.Path))
				{
					try
					{
						AtomicFile.FlushToDisk(item.Path, 15000);
					}
					catch (Exception ex)
					{
						Write($"{Id}: {item.Path} не сброшен на диск ({ex.Message})");
					}
				}
			}
			_journal.Phase = "committed";
			SaveJournal();
			_finished = true;
		}
		try
		{
			AfterCommitPointForTests?.Invoke(this);
			FinishForward(_journal, _inPlace, JournalDir);
			Write(Id + ": зафиксирована");
		}
		finally
		{
			ActiveIds.TryRemove(Id, out var _);
		}
	}

	public bool Rollback()
	{
		lock (_gate)
		{
			if (_finished)
			{
				return true;
			}
			_finished = true;
		}
		try
		{
			bool flag = true;
			foreach (RpfUndoLog item in Enumerable.Reverse(_inPlace))
			{
				try
				{
					item.Rollback();
				}
				catch (Exception ex)
				{
					flag = false;
					Write($"{Id}: {item.FilePath} не откачен по журналу ({ex.Message})");
				}
			}
			flag &= RestoreReplaced(_journal);
			if (flag)
			{
				DeleteDirectoryQuiet(JournalDir);
			}
			Write(Id + ": откат " + (flag ? "выполнен" : "не завершён, доведётся при старте"));
			return flag;
		}
		finally
		{
			ActiveIds.TryRemove(Id, out var _);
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
			Write(Id + ": откат при закрытии не удался (" + ex.Message + ")");
		}
	}

	internal void SimulateCrash()
	{
		lock (_gate)
		{
			_finished = true;
		}
		foreach (RpfUndoLog item in _inPlace)
		{
			item.SimulateCrash();
		}
		ActiveIds.TryRemove(Id, out var _);
	}

	private void ThrowIfFinished()
	{
		if (_finished)
		{
			throw new InvalidOperationException(Id + ": транзакция уже закрыта");
		}
	}

	private void SaveJournal()
	{
		AtomicFile.WriteJson(Path.Combine(JournalDir, "journal.json"), _journal, JournalJson);
	}

	public static RecoveryReport RecoverAll(string? root = null)
	{
		root = Path.GetFullPath(root ?? DefaultRoot);
		Hook(root);
		List<RecoveredTransaction> list = new List<RecoveredTransaction>();
		if (!Directory.Exists(root))
		{
			return new RecoveryReport(list);
		}
		foreach (string item in Directory.EnumerateDirectories(root))
		{
			string fileName = Path.GetFileName(item);
			if (!ActiveIds.ContainsKey(fileName))
			{
				try
				{
					list.Add(RecoverOne(item, fileName));
				}
				catch (Exception ex)
				{
					Write(fileName + ": восстановление упало (" + ex.Message + ")");
					list.Add(new RecoveredTransaction(fileName, "?", "?", "pending"));
				}
			}
		}
		return new RecoveryReport(list);
	}

	private static RecoveredTransaction RecoverOne(string dir, string id)
	{
		TxJournal txJournal = AtomicFile.ReadJson<TxJournal>(Path.Combine(dir, "journal.json"), JournalJson);
		if (txJournal == null)
		{
			DeleteDirectoryQuiet(dir);
			return new RecoveredTransaction(id, "?", "?", "dropped");
		}
		if (txJournal.Phase == "committed")
		{
			FinishForward(txJournal, Array.Empty<RpfUndoLog>(), dir);
			Write($"{id}: доведена после обрыва ({txJournal.Section}, {txJournal.ModId})");
			return new RecoveredTransaction(id, txJournal.Section, txJournal.ModId, "finished");
		}
		bool flag = true;
		foreach (TxItem item in from i in Enumerable.Reverse(txJournal.Items)
			where i.Kind == "inplace"
			select i)
		{
			try
			{
				RpfUndoLog.RecoverPending(item.Path);
				if (File.Exists(item.Path + ".undo"))
				{
					flag = false;
				}
			}
			catch (Exception ex)
			{
				flag = false;
				Write($"{id}: {item.Path} не откачен по журналу ({ex.Message})");
			}
		}
		flag &= RestoreReplaced(txJournal);
		if (flag)
		{
			DeleteDirectoryQuiet(dir);
		}
		Write($"{id}: оборванная установка {(flag ? "откачена" : "откачена не вся, повторю при старте")} ({txJournal.Section}, {txJournal.ModId})");
		return new RecoveredTransaction(id, txJournal.Section, txJournal.ModId, flag ? "rolledBack" : "pending");
	}

	private static void FinishForward(TxJournal journal, IReadOnlyList<RpfUndoLog> live, string dir)
	{
		foreach (RpfUndoLog item2 in live)
		{
			try
			{
				item2.Commit();
			}
			catch (Exception ex)
			{
				Write($"{journal.Id}: журнал {item2.FilePath} не закрыт ({ex.Message})");
			}
		}
		foreach (TxItem item in journal.Items)
		{
			if (item.Kind == "inplace")
			{
				if (!live.Any((RpfUndoLog l) => SamePath(l.FilePath, item.Path)))
				{
					DeleteQuiet(item.Path + ".undo");
				}
			}
			else if (item.Snapshot != null)
			{
				DeleteQuiet(item.Snapshot);
			}
		}
		DeleteDirectoryQuiet(dir);
	}

	private static bool RestoreReplaced(TxJournal journal)
	{
		bool result = true;
		foreach (TxItem item in from i in Enumerable.Reverse(journal.Items)
			where i.Kind == "replace"
			select i)
		{
			try
			{
				RestoreOne(item);
			}
			catch (Exception ex)
			{
				result = false;
				Write($"{journal.Id}: {item.Path} не возвращён ({ex.Message})");
			}
		}
		return result;
	}

	private static void RestoreOne(TxItem item)
	{
		if (!item.Existed)
		{
			if (File.Exists(item.Path) && !FileSwap.DeleteWhenReleased(item.Path, 10000))
			{
				throw new IOException(item.Path + ": не удалить созданный установкой файл");
			}
			return;
		}
		string snapshot = item.Snapshot;
		if (File.Exists(snapshot))
		{
			if (File.Exists(item.Path) && RollbackPoint.SameFile(item.Path, snapshot))
			{
				File.Delete(snapshot);
			}
			else
			{
				FileSwap.MoveOverwriteWhenReleased(snapshot, item.Path, 15000);
			}
		}
	}

	internal static bool CommittedOwns(string file)
	{
		string full = Path.GetFullPath(file);
		foreach (string key in KnownRoots.Keys)
		{
			if (!Directory.Exists(key))
			{
				continue;
			}
			foreach (string item in Directory.EnumerateDirectories(key))
			{
				if (ActiveIds.ContainsKey(Path.GetFileName(item)))
				{
					continue;
				}
				TxJournal txJournal;
				try
				{
					txJournal = AtomicFile.ReadJson<TxJournal>(Path.Combine(item, "journal.json"), JournalJson);
				}
				catch
				{
					continue;
				}
				if (txJournal == null || txJournal.Phase != "committed" || !txJournal.Items.Any((TxItem i) => i.Kind == "inplace" && SamePath(i.Path, full)))
				{
					continue;
				}
				foreach (TxItem item2 in txJournal.Items.Where((TxItem i) => i.Kind == "replace" && i.Snapshot != null))
				{
					DeleteQuiet(item2.Snapshot);
				}
				foreach (TxItem item3 in txJournal.Items.Where((TxItem i) => i.Kind == "inplace" && !SamePath(i.Path, full)))
				{
					DeleteQuiet(item3.Path + ".undo");
				}
				DeleteDirectoryQuiet(item);
				Write(txJournal.Id + ": журнал правки " + full + " от зафиксированной установки - не применяю");
				return true;
			}
		}
		return false;
	}

	public static void RegisterUndoGuard(string? root = null)
	{
		Hook(Path.GetFullPath(root ?? DefaultRoot));
	}

	private static void Hook(string root)
	{
		KnownRoots[root] = 1;
		RpfUndoLog.DiscardIfCommitted = CommittedOwns;
	}

	private static bool SamePath(string a, string b)
	{
		return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
	}

	private static void DeleteQuiet(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (Exception ex)
		{
			Write(path + ": не удалён (" + ex.Message + ")");
		}
	}

	private static void DeleteDirectoryQuiet(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch (Exception ex)
		{
			Write(dir + ": не удалена (" + ex.Message + ")");
		}
	}

	private static void Write(string line)
	{
		Action<string> log = Log;
		if (log == null)
		{
			Trace.WriteLine("[install-tx] " + line);
			return;
		}
		try
		{
			log(line);
		}
		catch
		{
		}
	}
}
