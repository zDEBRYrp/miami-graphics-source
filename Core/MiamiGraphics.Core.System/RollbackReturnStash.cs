using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;

namespace MiamiGraphics.Core.System;

public sealed class RollbackReturnStash
{
	private sealed record Plan(ReturnArea Area, string StorageDir, string Rel, string Abs, FileInfo Fi, string? Mode);

	private sealed class StashException : Exception
	{
		public string Reason { get; }

		public long Need { get; }

		public long Free { get; }

		public string? Drive { get; }

		public StashException(string reason, string detail, long need = 0L, long free = 0L, string? drive = null)
			: base(detail)
		{
			Reason = reason;
			Need = need;
			Free = free;
			Drive = drive;
		}
	}

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		PropertyNameCaseInsensitive = true
	};

	private static readonly Regex IdRx = new Regex("^[0-9]{8}-[0-9]{6}-[0-9a-f]{8}$", RegexOptions.CultureInvariant);

	public const string AsideSuffix = ".mgreturn-old";

	private readonly string _home;

	private readonly Dictionary<string, ReturnArea> _filters = new Dictionary<string, ReturnArea>(StringComparer.OrdinalIgnoreCase);

	public string ManifestPath => Path.Combine(_home, "manifest.json");

	public RollbackReturnStash(string homeDir)
	{
		_home = homeDir;
	}

	public ReturnManifest? Read()
	{
		try
		{
			if (!File.Exists(ManifestPath))
			{
				return null;
			}
			ReturnManifest returnManifest = JsonSerializer.Deserialize<ReturnManifest>(File.ReadAllText(ManifestPath), Json);
			return (returnManifest == null || !IdRx.IsMatch(returnManifest.Id)) ? null : returnManifest;
		}
		catch
		{
			return null;
		}
	}

	private void Write(ReturnManifest m)
	{
		Directory.CreateDirectory(_home);
		string text = ManifestPath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(m, Json));
		File.Move(text, ManifestPath, overwrite: true);
	}

	public ReturnPrepareResult Prepare(ReturnRequest req, Action<long, long>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (req.Areas.Count == 0)
		{
			return new ReturnPrepareResult
			{
				Ok = false,
				Reason = "no_areas"
			};
		}
		WithFilters(req.Areas);
		string text = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
		ReturnManifest returnManifest = Read();
		ReturnManifest returnManifest2 = new ReturnManifest
		{
			Id = text,
			Kind = req.Kind,
			Label = req.Label,
			State = "pending",
			CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			Meta = new Dictionary<string, string>(req.Meta),
			Summary = req.Summary.ToList(),
			SourceIds = req.SourceIds.ToList()
		};
		List<Plan> list = new List<Plan>();
		Dictionary<string, long> dictionary = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
		foreach (ReturnArea area in req.Areas)
		{
			if (!Directory.Exists(area.SourceRoot))
			{
				continue;
			}
			string storageDir = Path.Combine(area.StorageRoot, text, area.Id);
			ReturnAreaInfo returnAreaInfo = new ReturnAreaInfo
			{
				Id = area.Id,
				SourceRoot = area.SourceRoot,
				StorageDir = storageDir
			};
			bool flag = SameVolume(area.SourceRoot, area.StorageRoot);
			foreach (var (text2, flag2, fileInfo) in Walk(area))
			{
				ct.ThrowIfCancellationRequested();
				if (flag2)
				{
					Func<string, bool>? fingerprintOnly = area.FingerprintOnly;
					if (fingerprintOnly == null || !fingerprintOnly(text2))
					{
						returnAreaInfo.PreDirs.Add(text2);
					}
					continue;
				}
				string fullName = fileInfo.FullName;
				Func<string, bool>? fingerprintOnly2 = area.FingerprintOnly;
				string text3;
				if (fingerprintOnly2 != null && fingerprintOnly2(text2))
				{
					text3 = null;
				}
				else
				{
					if (!req.PreCopy.Contains(fullName) && fileInfo.Length >= area.CopyBelowBytes)
					{
						Func<string, bool>? forceCopy = area.ForceCopy;
						if (forceCopy == null || !forceCopy(text2))
						{
							if (flag)
							{
								text3 = "link";
							}
							else
							{
								text3 = ((area.FallbackCopy || req.MustKeep.Contains(fullName)) ? "copy" : null);
							}
							goto IL_0279;
						}
					}
					text3 = "copy";
				}
				goto IL_0279;
				IL_0279:
				if (text3 == "copy")
				{
					string key = VolumeOf(area.StorageRoot);
					dictionary[key] = dictionary.GetValueOrDefault(key) + fileInfo.Length;
				}
				list.Add(new Plan(area, storageDir, text2, fullName, fileInfo, text3));
			}
			returnManifest2.Areas.Add(returnAreaInfo);
		}
		foreach (var (text5, num2) in dictionary)
		{
			long num3 = FreeBytes(text5);
			if (num3 >= 0 && num3 < num2 + req.MarginBytes)
			{
				return new ReturnPrepareResult
				{
					Ok = false,
					Reason = "no_space",
					NeedBytes = num2 + req.MarginBytes,
					FreeBytes = num3,
					Drive = text5
				};
			}
		}
		long arg = list.Where((Plan p) => p.Mode == "copy").Sum((Plan p) => p.Fi.Length);
		long num4 = 0L;
		try
		{
			foreach (Plan item in list)
			{
				ct.ThrowIfCancellationRequested();
				ReturnEntry returnEntry = new ReturnEntry
				{
					Area = item.Area.Id,
					Rel = item.Rel,
					Pre = Fp(item.Fi, null)
				};
				string text6 = Path.Combine(item.StorageDir, item.Rel);
				if (item.Mode != null)
				{
					Directory.CreateDirectory(Path.GetDirectoryName(text6));
				}
				if (item.Mode == "link")
				{
					if (RollbackPoint.TryHardLink(item.Abs, text6))
					{
						returnEntry.Stash = "link";
						returnEntry.Pre.Id = IdOf(item.Abs);
					}
					else if (item.Area.FallbackCopy || req.MustKeep.Contains(item.Abs))
					{
						long num5 = FreeBytes(VolumeOf(item.Area.StorageRoot));
						if (num5 >= 0 && num5 < item.Fi.Length + req.MarginBytes)
						{
							throw new StashException("no_space", item.Abs, item.Fi.Length + req.MarginBytes, num5, VolumeOf(item.Area.StorageRoot));
						}
						CopyKeepTimes(item.Abs, text6);
						returnEntry.Stash = "copy";
					}
				}
				else if (item.Mode == "copy")
				{
					try
					{
						CopyKeepTimes(item.Abs, text6);
						returnEntry.Stash = "copy";
					}
					catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
					{
						if (req.MustKeep.Contains(item.Abs) || req.PreCopy.Contains(item.Abs))
						{
							throw new StashException(IsLock(ex) ? "locked" : "copy_failed", item.Abs + ": " + ex.Message, 0L, 0L);
						}
						returnManifest2.Notes.Add($"не скопирован {item.Area.Id}\\{item.Rel}: {ex.Message}");
					}
					num4 += item.Fi.Length;
					progress?.Invoke(num4, arg);
				}
				if (returnEntry.Stash == null && req.MustKeep.Contains(item.Abs))
				{
					throw new StashException("copy_failed", item.Abs, 0L, 0L);
				}
				returnManifest2.Entries.Add(returnEntry);
			}
			Write(returnManifest2);
		}
		catch (Exception ex2)
		{
			DeleteStorage(returnManifest2);
			if (ex2 is StashException ex3)
			{
				return new ReturnPrepareResult
				{
					Ok = false,
					Reason = ex3.Reason,
					Detail = ex3.Message,
					NeedBytes = ex3.Need,
					FreeBytes = ex3.Free,
					Drive = ex3.Drive
				};
			}
			if (ex2 is OperationCanceledException)
			{
				throw;
			}
			return new ReturnPrepareResult
			{
				Ok = false,
				Reason = (IsLock(ex2) ? "locked" : "copy_failed"),
				Detail = ex2.Message
			};
		}
		if (returnManifest != null && returnManifest.Id != returnManifest2.Id)
		{
			DeleteStorage(returnManifest);
		}
		return new ReturnPrepareResult
		{
			Ok = true,
			Id = text
		};
	}

	public ReturnManifest? Commit(Action<string>? log = null)
	{
		ReturnManifest m = Read();
		if (m == null)
		{
			return null;
		}
		if (m.State != "pending")
		{
			return m;
		}
		List<ReturnEntry> list = new List<ReturnEntry>();
		Dictionary<string, List<ReturnEntry>> dictionary = (from e in m.Entries
			group e by e.Area).ToDictionary((IGrouping<string, ReturnEntry> g) => g.Key, (IGrouping<string, ReturnEntry> g) => g.ToList());
		foreach (ReturnAreaInfo area in m.Areas)
		{
			List<ReturnEntry> list2 = dictionary.GetValueOrDefault(area.Id) ?? new List<ReturnEntry>();
			Dictionary<string, ReturnEntry> dictionary2 = list2.ToDictionary((ReturnEntry e) => e.Rel, StringComparer.OrdinalIgnoreCase);
			ReturnArea a = AreaOf(area);
			Dictionary<string, FileInfo> dictionary3 = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> curDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (Directory.Exists(area.SourceRoot))
			{
				foreach (var (text, flag, value) in Walk(a))
				{
					if (flag)
					{
						curDirs.Add(text);
					}
					else
					{
						dictionary3[text] = value;
					}
				}
			}
			foreach (ReturnEntry item in list2)
			{
				string text2 = Path.Combine(area.StorageDir, item.Rel);
				if (ExcludedNow(item))
				{
					TryDelete(text2);
					continue;
				}
				dictionary3.TryGetValue(item.Rel, out var value2);
				ReturnFp returnFp = ((value2 == null) ? null : Fp(value2, (item.Stash == "link") ? IdOf(value2.FullName) : null));
				bool flag2 = returnFp != null && returnFp.Size == item.Pre.Size && returnFp.Mtime == item.Pre.Mtime;
				bool flag3 = item.Stash == "link" && returnFp?.Id != null && item.Pre.Id != null && returnFp.Id != item.Pre.Id;
				if (!((returnFp == null || !flag2) | flag3))
				{
					TryDelete(text2);
				}
				else if (item.Stash == null)
				{
					m.Missed.Add(new ReturnMissed
					{
						Area = area.Id,
						Rel = item.Rel,
						Why = "notSaved"
					});
				}
				else if (item.Stash == "link" && !Matches(text2, item.Pre))
				{
					TryDelete(text2);
					m.Missed.Add(new ReturnMissed
					{
						Area = area.Id,
						Rel = item.Rel,
						Why = "inPlace"
					});
				}
				else
				{
					item.Post = returnFp;
					list.Add(item);
				}
			}
			bool flag4 = _filters.ContainsKey(area.Id);
			foreach (var (text4, fi) in dictionary3)
			{
				if (!dictionary2.ContainsKey(text4) && flag4)
				{
					if (IsFpOnly(area, text4))
					{
						m.Missed.Add(new ReturnMissed
						{
							Area = area.Id,
							Rel = text4,
							Why = "added"
						});
					}
					else
					{
						m.Added.Add(new ReturnEntry
						{
							Area = area.Id,
							Rel = text4,
							Post = Fp(fi, null)
						});
					}
				}
			}
			area.RecreateDirs = area.PreDirs.Where((string d) => !curDirs.Contains(d)).ToList();
			area.PreDirs = new List<string>();
		}
		foreach (ReturnMissed item2 in m.Missed)
		{
			log?.Invoke($"не сохранено в снимок ({item2.Why}): {item2.Area}\\{item2.Rel}");
		}
		m.Entries = list;
		if (list.Count == 0 && m.Added.Count == 0 && m.Areas.All((ReturnAreaInfo returnAreaInfo) => returnAreaInfo.RecreateDirs.Count == 0))
		{
			DeleteStorage(m);
			TryDelete(ManifestPath);
			m.State = "empty";
			return m;
		}
		m.Bytes = list.Sum((ReturnEntry e) => SafeLength(Path.Combine(StorageOf(m, e), e.Rel)));
		m.State = "ready";
		m.CommittedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		foreach (ReturnAreaInfo area2 in m.Areas)
		{
			PruneEmptyDirs(area2.StorageDir);
		}
		Write(m);
		return m;
	}

	public List<ReturnConflict> Conflicts(ReturnManifest m)
	{
		List<ReturnConflict> list = new List<ReturnConflict>();
		foreach (ReturnEntry e in m.Entries)
		{
			if (ExcludedNow(e))
			{
				continue;
			}
			ReturnAreaInfo returnAreaInfo = m.Areas.First((ReturnAreaInfo a) => a.Id == e.Area);
			string path = Path.Combine(returnAreaInfo.SourceRoot, e.Rel);
			string text = Path.Combine(returnAreaInfo.StorageDir, e.Rel);
			if (!File.Exists(text))
			{
				if (!Matches(path, e.Pre))
				{
					list.Add(new ReturnConflict
					{
						Area = e.Area,
						Rel = e.Rel,
						Why = "damaged"
					});
				}
			}
			else if (new FileInfo(text).Length != e.Pre.Size)
			{
				list.Add(new ReturnConflict
				{
					Area = e.Area,
					Rel = e.Rel,
					Why = "damaged"
				});
			}
			else if (!Matches(path, e.Post))
			{
				list.Add(new ReturnConflict
				{
					Area = e.Area,
					Rel = e.Rel,
					Why = "changed"
				});
			}
		}
		foreach (ReturnEntry e2 in m.Added)
		{
			if (!ExcludedNow(e2))
			{
				string path2 = Path.Combine(m.Areas.First((ReturnAreaInfo a) => a.Id == e2.Area).SourceRoot, e2.Rel);
				if (File.Exists(path2) && !Matches(path2, e2.Post))
				{
					list.Add(new ReturnConflict
					{
						Area = e2.Area,
						Rel = e2.Rel,
						Why = "changed"
					});
				}
			}
		}
		return list;
	}

	public ReturnApplyResult Apply(bool force, Action<int, string>? progress = null)
	{
		ReturnManifest returnManifest = Read() ?? throw new InvalidOperationException("Снимка для «Вернуть» нет.");
		if (returnManifest.State == "pending")
		{
			returnManifest = Commit();
		}
		if (returnManifest.State == "empty")
		{
			throw new InvalidOperationException("В снимке нечего возвращать.");
		}
		List<ReturnConflict> list = Conflicts(returnManifest);
		if (list.Any((ReturnConflict c) => c.Why == "damaged"))
		{
			throw new InvalidDataException("Снимок повреждён: " + string.Join(", ", from c in list.Where((ReturnConflict c) => c.Why == "damaged").Take(5)
				select c.Rel));
		}
		if (list.Count > 0 && !force)
		{
			return new ReturnApplyResult
			{
				Ok = false,
				NeedConfirm = true,
				Conflicts = list
			};
		}
		returnManifest.State = "applying";
		Write(returnManifest);
		List<(string, string, string)> list2 = new List<(string, string, string)>();
		long num = Math.Max(1L, returnManifest.Entries.Sum((ReturnEntry returnEntry) => returnEntry.Pre?.Size ?? 0));
		long num2 = 0L;
		int num3 = 0;
		int num4 = 0;
		try
		{
			foreach (ReturnAreaInfo area in returnManifest.Areas)
			{
				foreach (string recreateDir in area.RecreateDirs)
				{
					Directory.CreateDirectory(Path.Combine(area.SourceRoot, recreateDir));
				}
			}
			foreach (ReturnEntry e in returnManifest.Entries.OrderByDescending((ReturnEntry returnEntry) => returnEntry.Pre?.Size ?? 0))
			{
				if (ExcludedNow(e))
				{
					continue;
				}
				ReturnAreaInfo returnAreaInfo = returnManifest.Areas.First((ReturnAreaInfo a) => a.Id == e.Area);
				string text = Path.Combine(returnAreaInfo.SourceRoot, e.Rel);
				string text2 = Path.Combine(returnAreaInfo.StorageDir, e.Rel);
				progress?.Invoke((int)(num2 * 100 / num), e.Rel);
				num2 += e.Pre?.Size ?? 0;
				if (!File.Exists(text2))
				{
					continue;
				}
				string text3 = null;
				if (File.Exists(text))
				{
					text3 = text + ".mgreturn-old";
					TryDelete(text3);
					MoveWithRetry(text, text3);
				}
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				try
				{
					MoveWithRetry(text2, text);
				}
				catch
				{
					if (text3 != null)
					{
						MoveWithRetry(text3, text);
					}
					throw;
				}
				list2.Add((text, text2, text3));
				num3++;
			}
			foreach (ReturnEntry e2 in returnManifest.Added)
			{
				if (!ExcludedNow(e2))
				{
					string text4 = Path.Combine(returnManifest.Areas.First((ReturnAreaInfo a) => a.Id == e2.Area).SourceRoot, e2.Rel);
					if (File.Exists(text4))
					{
						string text5 = text4 + ".mgreturn-old";
						TryDelete(text5);
						MoveWithRetry(text4, text5);
						list2.Add((text4, null, text5));
						num4++;
					}
				}
			}
		}
		catch
		{
			for (int num5 = list2.Count - 1; num5 >= 0; num5--)
			{
				var (text6, text7, text8) = list2[num5];
				try
				{
					if (text7 != null && File.Exists(text6))
					{
						Directory.CreateDirectory(Path.GetDirectoryName(text7));
						File.Move(text6, text7);
					}
					if (text8 != null && File.Exists(text8))
					{
						File.Move(text8, text6);
					}
				}
				catch
				{
				}
			}
			returnManifest.State = "ready";
			try
			{
				Write(returnManifest);
			}
			catch
			{
			}
			throw;
		}
		foreach (var item2 in list2)
		{
			string item = item2.Item3;
			if (item != null)
			{
				TryDelete(item);
			}
		}
		foreach (ReturnEntry e3 in returnManifest.Added)
		{
			ReturnAreaInfo returnAreaInfo2 = returnManifest.Areas.First((ReturnAreaInfo a) => a.Id == e3.Area);
			for (string directoryName = Path.GetDirectoryName(Path.Combine(returnAreaInfo2.SourceRoot, e3.Rel)); !string.IsNullOrEmpty(directoryName) && directoryName.Length > returnAreaInfo2.SourceRoot.TrimEnd('\\').Length; directoryName = Path.GetDirectoryName(directoryName))
			{
				try
				{
					if (Directory.EnumerateFileSystemEntries(directoryName).Any())
					{
						break;
					}
					Directory.Delete(directoryName);
					continue;
				}
				catch
				{
				}
				break;
			}
		}
		progress?.Invoke(100, "");
		Discard();
		return new ReturnApplyResult
		{
			Ok = true,
			Restored = num3,
			Removed = num4
		};
	}

	public void Discard()
	{
		ReturnManifest returnManifest = Read();
		if (returnManifest != null)
		{
			DeleteStorage(returnManifest);
		}
		TryDelete(ManifestPath);
	}

	public static long StorageBytes(ReturnManifest m)
	{
		return m.Entries.Sum((ReturnEntry e) => SafeLength(Path.Combine(StorageOf(m, e), e.Rel)));
	}

	private static string StorageOf(ReturnManifest m, ReturnEntry e)
	{
		return m.Areas.First((ReturnAreaInfo a) => a.Id == e.Area).StorageDir;
	}

	private ReturnArea AreaOf(ReturnAreaInfo info)
	{
		_filters.TryGetValue(info.Id, out ReturnArea value);
		return new ReturnArea
		{
			Id = info.Id,
			SourceRoot = info.SourceRoot,
			StorageRoot = "",
			Recursive = (value?.Recursive ?? true),
			Exclude = value?.Exclude,
			FingerprintOnly = value?.FingerprintOnly
		};
	}

	public RollbackReturnStash WithFilters(IEnumerable<ReturnArea> areas)
	{
		foreach (ReturnArea area in areas)
		{
			_filters[area.Id] = area;
		}
		return this;
	}

	private bool ExcludedNow(ReturnEntry e)
	{
		try
		{
			ReturnArea value;
			return _filters.TryGetValue(e.Area, out value) && (value.Exclude?.Invoke(e.Rel) ?? false);
		}
		catch
		{
			return false;
		}
	}

	private bool IsFpOnly(ReturnAreaInfo info, string rel)
	{
		if (_filters.TryGetValue(info.Id, out ReturnArea value))
		{
			return value.FingerprintOnly?.Invoke(rel) ?? false;
		}
		return false;
	}

	private static IEnumerable<(string Rel, bool IsDir, FileInfo? Fi)> Walk(ReturnArea a)
	{
		string root = Path.GetFullPath(a.SourceRoot);
		Stack<string> stack = new Stack<string>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			string path = stack.Pop();
			FileSystemInfo[] fileSystemInfos;
			try
			{
				fileSystemInfos = new DirectoryInfo(path).GetFileSystemInfos();
			}
			catch
			{
				continue;
			}
			FileSystemInfo[] array = fileSystemInfos;
			foreach (FileSystemInfo fileSystemInfo in array)
			{
				string text = Path.GetRelativePath(root, fileSystemInfo.FullName).Replace('/', '\\');
				if (a.Exclude?.Invoke(text) ?? false)
				{
					continue;
				}
				if (fileSystemInfo is DirectoryInfo di)
				{
					if (a.Recursive && (di.Attributes & FileAttributes.ReparsePoint) == 0)
					{
						yield return (Rel: text, IsDir: true, Fi: null);
						stack.Push(di.FullName);
					}
				}
				else if (fileSystemInfo is FileInfo item && !text.EndsWith(".mgreturn-old", StringComparison.OrdinalIgnoreCase))
				{
					yield return (Rel: text, IsDir: false, Fi: item);
				}
			}
		}
	}

	private static ReturnFp Fp(FileInfo fi, string? id)
	{
		fi.Refresh();
		return new ReturnFp
		{
			Size = fi.Length,
			Mtime = fi.LastWriteTimeUtc.Ticks,
			Id = id
		};
	}

	private static string? IdOf(string path)
	{
		(uint, ulong)? tuple = RollbackPoint.FileIdentity(path);
		if (tuple.HasValue)
		{
			(uint, ulong) valueOrDefault = tuple.GetValueOrDefault();
			return $"{valueOrDefault.Item1:x8}:{valueOrDefault.Item2:x16}";
		}
		return null;
	}

	private static bool Matches(string path, ReturnFp? fp)
	{
		if (fp == null)
		{
			return !File.Exists(path);
		}
		if (!File.Exists(path))
		{
			return false;
		}
		FileInfo fileInfo = new FileInfo(path);
		if (fileInfo.Length == fp.Size)
		{
			return fileInfo.LastWriteTimeUtc.Ticks == fp.Mtime;
		}
		return false;
	}

	private static void CopyKeepTimes(string src, string dst)
	{
		File.Copy(src, dst, overwrite: true);
		try
		{
			File.SetLastWriteTimeUtc(dst, File.GetLastWriteTimeUtc(src));
		}
		catch
		{
		}
	}

	private static void MoveWithRetry(string src, string dst)
	{
		int[] array = new int[4] { 0, 400, 1200, 2500 };
		int num = 0;
		while (true)
		{
			try
			{
				File.Move(src, dst);
				break;
			}
			catch (Exception ex) when (num < array.Length - 1 && IsLock(ex))
			{
				Thread.Sleep(array[num + 1]);
			}
			num++;
		}
	}

	private static bool IsLock(Exception ex)
	{
		if (ex is UnauthorizedAccessException)
		{
			return true;
		}
		if (ex is IOException)
		{
			int num = ex.HResult & 0xFFFF;
			if (num != 32)
			{
				return num == 33;
			}
			return true;
		}
		return false;
	}

	private static bool SameVolume(string a, string b)
	{
		try
		{
			return string.Equals(VolumeOf(a), VolumeOf(b), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static string VolumeOf(string path)
	{
		return (Path.GetPathRoot(Path.GetFullPath(path)) ?? path).TrimEnd('\\', '/').ToUpperInvariant();
	}

	private static long FreeBytes(string vol)
	{
		try
		{
			return new DriveInfo(vol + "\\").AvailableFreeSpace;
		}
		catch
		{
			return -1L;
		}
	}

	private static long SafeLength(string p)
	{
		try
		{
			return File.Exists(p) ? new FileInfo(p).Length : 0;
		}
		catch
		{
			return 0L;
		}
	}

	private static void TryDelete(string p)
	{
		try
		{
			if (File.Exists(p))
			{
				File.Delete(p);
			}
		}
		catch
		{
		}
	}

	private static void DeleteStorage(ReturnManifest m)
	{
		if (!IdRx.IsMatch(m.Id))
		{
			return;
		}
		foreach (ReturnAreaInfo area in m.Areas)
		{
			try
			{
				string directoryName = Path.GetDirectoryName(Path.GetFullPath(area.StorageDir));
				if (directoryName != null && string.Equals(Path.GetFileName(directoryName), m.Id, StringComparison.Ordinal) && Directory.Exists(directoryName))
				{
					Directory.Delete(directoryName, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	private static void PruneEmptyDirs(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				string[] directories = Directory.GetDirectories(dir);
				for (int i = 0; i < directories.Length; i++)
				{
					PruneEmptyDirs(directories[i]);
				}
				if (!Directory.EnumerateFileSystemEntries(dir).Any())
				{
					Directory.Delete(dir);
				}
			}
		}
		catch
		{
		}
	}
}
