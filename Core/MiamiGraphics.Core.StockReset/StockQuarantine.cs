using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockQuarantine
{
	public const string LedgerFile = "ledger.json";

	private const long FreeMargin = 268435456L;

	private static readonly Regex SessionRe = new Regex("^\\d{8}-\\d{6}-[0-9a-f]{8}$", RegexOptions.Compiled);

	private static readonly HashSet<string> KeptStates = new HashSet<string>(StringComparer.Ordinal) { "moved", "conflict", "pending" };

	public string Root { get; }

	public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

	public Func<string, long> FreeBytes { get; set; } = DefaultFreeBytes;

	public StockQuarantine(string root)
	{
		Root = root;
	}

	public static StockQuarantine CreateDefault()
	{
		return new StockQuarantine(AppDataRoot.BackupDir("stock_quarantine"));
	}

	public static string Inside(string root, string relative)
	{
		string text = StockManifest.SafeRelative(relative) ?? throw new ArgumentException("путь вне папки: " + relative);
		string fullPath = Path.GetFullPath(root);
		string fullPath2 = Path.GetFullPath(Path.Combine(fullPath, text.Replace('/', Path.DirectorySeparatorChar)));
		string relativePath = Path.GetRelativePath(fullPath, fullPath2);
		if (relativePath == "." || relativePath.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relativePath))
		{
			throw new ArgumentException("путь вне папки: " + relative);
		}
		return fullPath2;
	}

	private static long DefaultFreeBytes(string dir)
	{
		try
		{
			return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace;
		}
		catch
		{
			return long.MaxValue;
		}
	}

	private static bool SameVolume(string a, string b)
	{
		return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
	}

	private static void WriteLedger(string dir, QuarantineLedger ledger)
	{
		AtomicFile.WriteJson(Path.Combine(dir, "ledger.json"), ledger);
	}

	private static QuarantineLedger ReadLedger(string dir)
	{
		QuarantineLedger quarantineLedger = AtomicFile.ReadJson<QuarantineLedger>(Path.Combine(dir, "ledger.json"));
		if (quarantineLedger == null || quarantineLedger.SchemaId != "mg-stock-quarantine/1" || quarantineLedger.Items == null)
		{
			throw new InvalidDataException("опись карантина повреждена");
		}
		return quarantineLedger;
	}

	private static bool IsLink(string path)
	{
		try
		{
			return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
		}
		catch
		{
			return false;
		}
	}

	private static bool Exists(string path)
	{
		if (!File.Exists(path))
		{
			return Directory.Exists(path);
		}
		return true;
	}

	public static long SizeOf(string path)
	{
		if (File.Exists(path))
		{
			return new FileInfo(path).Length;
		}
		if (!Directory.Exists(path))
		{
			return 0L;
		}
		long num = 0L;
		foreach (string item in FilesUnder(path))
		{
			num += new FileInfo(Path.Combine(path, item)).Length;
		}
		return num;
	}

	public static List<string> FilesUnder(string dir)
	{
		List<string> list = new List<string>();
		Stack<string> stack = new Stack<string>();
		stack.Push(dir);
		while (stack.Count > 0)
		{
			foreach (FileSystemInfo item in new DirectoryInfo(stack.Pop()).EnumerateFileSystemInfos())
			{
				if ((item.Attributes & FileAttributes.ReparsePoint) == 0)
				{
					if (item is DirectoryInfo directoryInfo)
					{
						stack.Push(directoryInfo.FullName);
					}
					else
					{
						list.Add(Path.GetRelativePath(dir, item.FullName));
					}
				}
			}
		}
		return list;
	}

	public static string MoveEntry(string from, string to)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(to));
		if (Exists(to))
		{
			throw new IOException("место занято: " + to);
		}
		bool flag = Directory.Exists(from);
		if (SameVolume(from, to))
		{
			if (flag)
			{
				Directory.Move(from, to);
			}
			else
			{
				File.Move(from, to);
			}
			return "renamed";
		}
		string text = to + ".mgq-" + Guid.NewGuid().ToString("N").Substring(0, 8);
		long num = SizeOf(from);
		try
		{
			if (flag)
			{
				foreach (string item in FilesUnder(from))
				{
					string text2 = Path.Combine(text, item);
					Directory.CreateDirectory(Path.GetDirectoryName(text2));
					File.Copy(Path.Combine(from, item), text2);
				}
				Directory.CreateDirectory(text);
			}
			else
			{
				File.Copy(from, text);
			}
			if (SizeOf(text) != num)
			{
				throw new IOException("копия не сошлась по размеру: " + from);
			}
			if (flag)
			{
				Directory.Move(text, to);
			}
			else
			{
				File.Move(text, to);
			}
		}
		catch
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
				else if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
			throw;
		}
		if (flag)
		{
			Directory.Delete(from, recursive: true);
		}
		else
		{
			File.Delete(from);
		}
		return "copied";
	}

	public QuarantineMoveResult MoveToQuarantine(string gameRoot, IEnumerable<StockExtra> units)
	{
		string fullPath = Path.GetFullPath(gameRoot);
		List<(StockExtra, string, long)> list = new List<(StockExtra, string, long)>();
		foreach (StockExtra unit in units)
		{
			string text;
			try
			{
				text = Inside(fullPath, unit.Path);
			}
			catch
			{
				continue;
			}
			if (Exists(text) && !IsLink(text) && !StockRules.IsMgOwn(unit.Path))
			{
				list.Add((unit, text, (unit.Bytes > 0) ? unit.Bytes : SizeOf(text)));
			}
		}
		if (list.Count == 0)
		{
			return new QuarantineMoveResult(null, new List<string>(), new List<(string, string)>());
		}
		Directory.CreateDirectory(Root);
		if (!SameVolume(fullPath, Root))
		{
			long num = list.Sum(((StockExtra Unit, string Live, long Bytes) p) => p.Bytes);
			long num2 = FreeBytes(Root);
			if (num2 < num + 268435456)
			{
				throw new IOException($"не хватает места на диске данных MG для карантина: нужно {num}, свободно {num2}");
			}
		}
		DateTime dateTime = Now();
		string text2 = $"{dateTime:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 8)}";
		string text3 = Path.Combine(Root, text2);
		QuarantineLedger quarantineLedger = new QuarantineLedger
		{
			Id = text2,
			GameRoot = fullPath,
			CreatedAtUtc = dateTime,
			Items = list.Select(((StockExtra Unit, string Live, long Bytes) p) => new QuarantineItem
			{
				Path = StockRules.Normalize(p.Unit.Path),
				Type = ((p.Unit.Type == "dir") ? "dir" : "file"),
				Kind = p.Unit.Kind,
				Files = Math.Max(1, p.Unit.Files),
				Bytes = p.Bytes
			}).ToList()
		};
		Directory.CreateDirectory(Path.Combine(text3, "files"));
		WriteLedger(text3, quarantineLedger);
		List<string> list2 = new List<string>();
		List<(string, string)> list3 = new List<(string, string)>();
		for (int num3 = 0; num3 < list.Count; num3++)
		{
			QuarantineItem quarantineItem = quarantineLedger.Items[num3];
			try
			{
				MoveEntry(list[num3].Item2, Inside(Path.Combine(text3, "files"), quarantineItem.Path));
				quarantineItem.State = "moved";
				list2.Add(quarantineItem.Path);
			}
			catch (Exception ex)
			{
				quarantineItem.State = "failed";
				quarantineItem.Error = Short(ex);
				list3.Add((quarantineItem.Path, quarantineItem.Error));
			}
			WriteLedger(text3, quarantineLedger);
		}
		if (list2.Count == 0)
		{
			try
			{
				Directory.Delete(text3, recursive: true);
			}
			catch
			{
			}
		}
		return new QuarantineMoveResult((list2.Count > 0) ? text2 : null, list2, list3);
	}

	public List<QuarantineSession> List(string? gameRoot = null)
	{
		List<QuarantineSession> list = new List<QuarantineSession>();
		if (!Directory.Exists(Root))
		{
			return list;
		}
		foreach (string item in Directory.EnumerateDirectories(Root))
		{
			string fileName = Path.GetFileName(item);
			if (!SessionRe.IsMatch(fileName))
			{
				continue;
			}
			try
			{
				QuarantineLedger quarantineLedger = ReadLedger(item);
				if (gameRoot != null && !SameRoot(quarantineLedger.GameRoot, gameRoot))
				{
					continue;
				}
				List<QuarantineItem> list2 = quarantineLedger.Items.Where((QuarantineItem i) => KeptStates.Contains(i.State)).ToList();
				if (list2.Count != 0)
				{
					list.Add(new QuarantineSession(quarantineLedger.Id, quarantineLedger.GameRoot, quarantineLedger.CreatedAtUtc, list2, list2.Sum((QuarantineItem i) => i.Files), list2.Sum((QuarantineItem i) => i.Bytes)));
				}
			}
			catch
			{
			}
		}
		return list.OrderByDescending((QuarantineSession s) => s.CreatedAtUtc).ToList();
	}

	private static bool SameRoot(string a, string b)
	{
		return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
	}

	private string SessionDir(string id)
	{
		if (!SessionRe.IsMatch(id ?? ""))
		{
			throw new ArgumentException("нет такого карантина");
		}
		return Path.Combine(Root, id);
	}

	public QuarantineRestoreResult Restore(string sessionId, string? gameRoot = null)
	{
		string text = SessionDir(sessionId);
		QuarantineLedger quarantineLedger = ReadLedger(text);
		if (gameRoot != null && !SameRoot(quarantineLedger.GameRoot, gameRoot))
		{
			throw new InvalidOperationException("этот карантин от другой папки игры");
		}
		string fullPath = Path.GetFullPath(quarantineLedger.GameRoot);
		string text2 = Path.Combine(text, "files");
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		List<(string, string)> list3 = new List<(string, string)>();
		foreach (QuarantineItem item in quarantineLedger.Items)
		{
			if (!KeptStates.Contains(item.State))
			{
				continue;
			}
			string text3 = Inside(text2, item.Path);
			List<string> obj = ((item.Type == "dir" && Directory.Exists(text3)) ? (from r in FilesUnder(text3)
				select item.Path + "/" + r.Replace('\\', '/')).ToList() : new List<string> { item.Path });
			int num = 0;
			foreach (string item2 in obj)
			{
				string text4 = Inside(text2, item2);
				string text5 = Inside(fullPath, item2);
				if (!Exists(text4))
				{
					continue;
				}
				if (Exists(text5))
				{
					list2.Add(item2);
					num++;
					continue;
				}
				try
				{
					MoveEntry(text4, text5);
					list.Add(item2);
				}
				catch (Exception ex)
				{
					list3.Add((item2, Short(ex)));
					num++;
				}
			}
			if (item.Type == "dir" && Directory.Exists(text3))
			{
				RemoveEmptyDirs(text3, keepRoot: false);
			}
			item.State = ((num > 0) ? "conflict" : "returned");
			WriteLedger(text, quarantineLedger);
		}
		int num2 = Enumerable.Count(quarantineLedger.Items, (QuarantineItem i) => KeptStates.Contains(i.State));
		if (num2 == 0 && (!Directory.Exists(text2) || FilesUnder(text2).Count == 0))
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		else if (Directory.Exists(text2))
		{
			RemoveEmptyDirs(text2, keepRoot: true);
		}
		return new QuarantineRestoreResult(list, list2, list3, num2);
	}

	public long Purge(string sessionId)
	{
		string path = SessionDir(sessionId);
		if (!Directory.Exists(path))
		{
			return 0L;
		}
		long result = SizeOf(path);
		if (!DataQuota.DeleteTreeNoFollow(path, Root))
		{
			throw new IOException("карантин не удалить: файлы заняты");
		}
		return result;
	}

	private static bool RemoveEmptyDirs(string dir, bool keepRoot)
	{
		bool flag = true;
		foreach (FileSystemInfo item in new DirectoryInfo(dir).EnumerateFileSystemInfos())
		{
			if (!(item is DirectoryInfo directoryInfo) || (directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0 || !RemoveEmptyDirs(directoryInfo.FullName, keepRoot: false))
			{
				flag = false;
			}
		}
		if (flag && !keepRoot)
		{
			try
			{
				Directory.Delete(dir);
			}
			catch
			{
			}
		}
		return flag;
	}

	private static string Short(Exception ex)
	{
		string message = ex.Message;
		if (message.Length <= 200)
		{
			return message;
		}
		return message.Substring(0, 200);
	}
}
