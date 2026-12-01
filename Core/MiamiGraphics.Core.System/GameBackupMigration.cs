using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Update;

namespace MiamiGraphics.Core.System;

public static class GameBackupMigration
{
	internal sealed class MigrationRecord
	{
		public string State { get; set; } = "copying";

		public string From { get; set; } = string.Empty;

		public DateTime StartedAt { get; set; }

		public List<MoveItem> Items { get; set; } = new List<MoveItem>();
	}

	internal sealed class MoveItem
	{
		public string Slot { get; set; } = string.Empty;

		public string From { get; set; } = string.Empty;

		public string To { get; set; } = string.Empty;

		public long Size { get; set; }

		public string? Sha256 { get; set; }

		public DateTime CreatedAt { get; set; }

		public bool Placed { get; set; }

		public bool Linked { get; set; }
	}

	internal sealed class LegacyRecord
	{
		public string Branch { get; set; } = string.Empty;

		public string Root { get; set; } = string.Empty;

		public DateTime MigratedAt { get; set; }

		public string MigratedBy { get; set; } = string.Empty;

		public bool Retired { get; set; }

		public DateTime? RetiredAt { get; set; }

		public List<MoveItem> Items { get; set; } = new List<MoveItem>();
	}

	public sealed class GameBackupVerifyException : IOException
	{
		public GameBackupVerifyException(string file, string detail)
			: base(file + ": " + detail)
		{
		}
	}

	private const string PartSuffix = ".mgpart";

	private static readonly (string Name, Func<BackupService.Manifest, BackupService.FileEntry?> Get, Action<BackupService.Manifest, BackupService.FileEntry?> Set)[] Slots = new (string, Func<BackupService.Manifest, BackupService.FileEntry>, Action<BackupService.Manifest, BackupService.FileEntry>)[4]
	{
		("cleanUpdate", (BackupService.Manifest m) => m.Files.CleanUpdate, (BackupService.Manifest m, BackupService.FileEntry? e) =>
		{
			m.Files.CleanUpdate = e;
		}),
		("cleanDlc", (BackupService.Manifest m) => m.Files.CleanDlc, (BackupService.Manifest m, BackupService.FileEntry? e) =>
		{
			m.Files.CleanDlc = e;
		}),
		("snapshotUpdate", (BackupService.Manifest m) => m.Files.SnapshotUpdate, (BackupService.Manifest m, BackupService.FileEntry? e) =>
		{
			m.Files.SnapshotUpdate = e;
		}),
		("snapshotDlc", (BackupService.Manifest m) => m.Files.SnapshotDlc, (BackupService.Manifest m, BackupService.FileEntry? e) =>
		{
			m.Files.SnapshotDlc = e;
		})
	};

	public static GameBackupMoveProgress? LastProgress { get; private set; }

	private static bool IsSnapshot(string slot)
	{
		return slot.StartsWith("snapshot", StringComparison.Ordinal);
	}

	private static void Report(IProgress<GameBackupMoveProgress>? p, GameBackupMoveProgress e)
	{
		LastProgress = e;
		try
		{
			p?.Report(e);
		}
		catch
		{
		}
	}

	private static string GameExeVersion(string gta)
	{
		try
		{
			return FileVersionInfo.GetVersionInfo(Path.Combine(gta, "GTA5.exe")).FileVersion ?? "unknown";
		}
		catch
		{
			return "unknown";
		}
	}

	public static async Task<GameBackupMoveResult> MigrateAsync(string gtaPath, GameBackupEnv env, IProgress<GameBackupMoveProgress>? progress, CancellationToken ct, bool userRequested = false)
	{
		await GameBackupHome.WaitCleanReadyAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		using (await GameBackupHome.LayoutGate.LockAsync(ct).ConfigureAwait(continueOnCapturedContext: false))
		{
			Report(progress, new GameBackupMoveProgress("checking", 0, null, 0L, 0L, null));
			GameBackupHome.PointerState pointerState = GameBackupHome.ReadPointer();
			if (pointerState.OptOut && !userRequested)
			{
				GameBackupCheck check = new GameBackupCheck(GameBackupRefusal.UserOptOut, null, 0L, 0L, null);
				Report(progress, new GameBackupMoveProgress("refused", 100, null, 0L, 0L, null));
				return new GameBackupMoveResult(Success: false, Active: false, check, 0, null);
			}
			if (pointerState.Active)
			{
				string gtaPath2 = pointerState.GtaPath;
				if (gtaPath2 != null && !GameBackupHome.SamePath(gtaPath2, gtaPath))
				{
					GameBackupHome.Write($"игра теперь в «{gtaPath}», а бэкапы рядом с «{gtaPath2}» - переключаюсь на папку данных");
					GameBackupHome.UpdatePointer((GameBackupHome.PointerState p) =>
					{
						p.Active = false;
						p.ManifestMirror = null;
					});
				}
			}
			string home = GameBackupHome.HomeFor(gtaPath);
			string legacyRoot = AppDataRoot.BackupRoot;
			BackupService.Manifest legacy = BackupService.ReadManifest(legacyRoot);
			string path = Path.Combine(home, "manifest.json");
			BackupService.Manifest homeM = (File.Exists(path) ? BackupService.ReadManifest(home) : null);
			string text = GameExeVersion(gtaPath);
			List<MoveItem> items = Plan(legacy, legacyRoot, homeM, home, text);
			MigrationRecord migrationRecord = homeM?.Migration;
			if (migrationRecord != null && GameBackupHome.SamePath(migrationRecord.From, legacyRoot))
			{
				foreach (MoveItem it in items)
				{
					MoveItem moveItem = migrationRecord.Items.FirstOrDefault((MoveItem x) => x.Slot == it.Slot && string.Equals(x.From, it.From, StringComparison.OrdinalIgnoreCase));
					if (moveItem != null && moveItem.Placed && File.Exists(Path.Combine(home, moveItem.To)) && new FileInfo(Path.Combine(home, moveItem.To)).Length == it.Size)
					{
						it.Placed = true;
						it.Linked = moveItem.Linked;
						MoveItem moveItem2 = it;
						if (moveItem2.Sha256 == null)
						{
							moveItem2.Sha256 = moveItem.Sha256;
						}
					}
				}
			}
			string activeGtaPath = GameBackupHome.ActiveGtaPath;
			bool flag = activeGtaPath != null && GameBackupHome.SamePath(activeGtaPath, gtaPath) && Directory.Exists(home);
			if (flag && items.Count == 0)
			{
				Report(progress, new GameBackupMoveProgress("done", 100, null, 0L, 0L, null));
				return new GameBackupMoveResult(Success: true, Active: true, null, 0, null);
			}
			bool sameVolume = GameBackupHome.SameVolume(legacyRoot, gtaPath);
			long bytesMovedByLink = (sameVolume ? items.Sum((MoveItem i) => i.Size) : 0);
			long num = AppDataRoot.DirectorySizeBytes(home);
			long snapshotBytes = items.Where((MoveItem i) => IsSnapshot(i.Slot)).Sum((MoveItem i) => i.Size) + ((homeM == null) ? 0 : (from e in BackupService.Entries(homeM)
				where e.Path.Contains("snapshot", StringComparison.OrdinalIgnoreCase)
				select e).Sum((BackupService.FileEntry e) => e.Size));
			long need = (flag ? ((sameVolume ? 0 : items.Sum((MoveItem i) => i.Size)) + 1073741824) : Math.Max(1073741824L, GameBackupHome.NeededBytes(gtaPath, snapshotBytes, bytesMovedByLink) - num));
			GameBackupCheck check2 = GameBackupHome.Check(gtaPath, need);
			if (!check2.Ok & flag)
			{
				GameBackupHome.Write($"донести файлы к игре нельзя ({check2.Refusal}) - они остаются в папке данных");
				Report(progress, new GameBackupMoveProgress("refused", 100, null, 0L, 0L, check2.Refusal.ToString()));
				return new GameBackupMoveResult(Success: false, Active: true, check2, 0, null);
			}
			if (!check2.Ok)
			{
				GameBackupHome.Write($"рядом с игрой нельзя ({check2.Refusal}: {check2.Detail}; нужно {need >> 20} МБ, свободно {check2.FreeBytes >> 20} МБ) - остаюсь в папке данных");
				GameBackupHome.UpdatePointer((GameBackupHome.PointerState p) =>
				{
					p.Active = false;
					p.GtaPath = gtaPath;
					p.Refusal = check2.Refusal.ToString();
					p.Detail = check2.Detail;
					p.NeedBytes = check2.NeedBytes;
					p.FreeBytes = check2.FreeBytes;
					p.CheckedAt = env.UtcNow();
				});
				Report(progress, new GameBackupMoveProgress("refused", 100, null, 0L, 0L, check2.Refusal.ToString()));
				return new GameBackupMoveResult(Success: false, Active: false, check2, 0, null);
			}
			long total = items.Where((MoveItem i) => !i.Placed).Sum((MoveItem i) => i.Size);
			long done0 = 0L;
			if (homeM == null)
			{
				homeM = new BackupService.Manifest
				{
					Version = 1,
					Schema = 1,
					ExeVersion = text,
					LastBackupAt = (legacy?.LastBackupAt ?? env.UtcNow())
				};
			}
			homeM.Schema = 1;
			homeM.WrittenBy = env.ThisVersion + " public";
			try
			{
				if (items.Count > 0)
				{
					homeM.Migration = new MigrationRecord
					{
						From = legacyRoot,
						StartedAt = env.UtcNow(),
						Items = items
					};
					lock (GameBackupHome.ManifestLock)
					{
						BackupService.WriteManifest(home, homeM);
					}
				}
				foreach (MoveItem it2 in items)
				{
					ct.ThrowIfCancellationRequested();
					if (it2.Placed)
					{
						continue;
					}
					string src = Path.Combine(legacyRoot, it2.From);
					string dst = Path.Combine(home, it2.To);
					Directory.CreateDirectory(Path.GetDirectoryName(dst));
					string name = Path.GetFileName(it2.To);
					long baseDone = done0;
					Action<int> pct = (int p) =>
					{
						Report(progress, new GameBackupMoveProgress("moving", (int)((total == 0L) ? 100 : ((baseDone + it2.Size * p / 100) * 100 / total)), name, baseDone + it2.Size * p / 100, total, null));
					};
					Report(progress, new GameBackupMoveProgress("verifying", (int)((total != 0L) ? (done0 * 100 / total) : 0), name, done0, total, null));
					string srcSha = await LiveFileGuard.Sha256Async(src, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (it2.Sha256 != null && !string.Equals(srcSha, it2.Sha256, StringComparison.OrdinalIgnoreCase))
					{
						throw new GameBackupVerifyException(it2.From, $"SHA-256 {srcSha.Substring(0, 12)} ≠ {it2.Sha256.Substring(0, Math.Min(12, it2.Sha256.Length))} (манифест)");
					}
					it2.Sha256 = srcSha;
					if (File.Exists(dst) && !RollbackPoint.SameFile(src, dst))
					{
						File.Delete(dst);
					}
					if (sameVolume && (File.Exists(dst) || RollbackPoint.TryHardLink(src, dst)))
					{
						it2.Linked = true;
						pct(100);
					}
					else
					{
						string part = dst + ".mgpart";
						try
						{
							await BackupService.CopyVerifiedAsync(src, part, it2.Size, srcSha, pct, ct).ConfigureAwait(continueOnCapturedContext: false);
							string text2 = await LiveFileGuard.Sha256Async(part, ct).ConfigureAwait(continueOnCapturedContext: false);
							if (!string.Equals(text2, srcSha, StringComparison.OrdinalIgnoreCase))
							{
								throw new GameBackupVerifyException(it2.To, "копия на диске " + text2.Substring(0, 12) + " ≠ источник " + srcSha.Substring(0, 12));
							}
							File.Move(part, dst, overwrite: true);
						}
						catch
						{
							try
							{
								if (File.Exists(part))
								{
									File.Delete(part);
								}
							}
							catch
							{
							}
							throw;
						}
					}
					it2.Placed = true;
					done0 += it2.Size;
					lock (GameBackupHome.ManifestLock)
					{
						BackupService.WriteManifest(home, homeM);
					}
				}
				Report(progress, new GameBackupMoveProgress("switching", 100, null, total, total, null));
				DateTime now = env.UtcNow();
				foreach (MoveItem it3 in items)
				{
					Slots.First(((string Name, Func<BackupService.Manifest, BackupService.FileEntry> Get, Action<BackupService.Manifest, BackupService.FileEntry> Set) s) => s.Name == it3.Slot).Set(homeM, new BackupService.FileEntry
					{
						Path = it3.To,
						Size = it3.Size,
						Sha256 = it3.Sha256,
						CreatedAt = it3.CreatedAt
					});
				}
				if (legacy != null)
				{
					foreach (var item in Slots.Where(((string Name, Func<BackupService.Manifest, BackupService.FileEntry> Get, Action<BackupService.Manifest, BackupService.FileEntry> Set) s) => IsSnapshot(s.Name)))
					{
						if (item.Get(homeM) == null)
						{
							BackupService.FileEntry fileEntry = item.Get(legacy);
							if (fileEntry != null)
							{
								item.Set(homeM, new BackupService.FileEntry
								{
									Path = fileEntry.Path,
									Size = fileEntry.Size,
									Sha256 = fileEntry.Sha256,
									CreatedAt = fileEntry.CreatedAt,
									State = "missing"
								});
							}
						}
					}
				}
				if (items.Any((MoveItem i) => i.Slot == "cleanUpdate") && legacy != null)
				{
					homeM.ExeVersion = legacy.ExeVersion;
				}
				if (items.Count > 0)
				{
					BackupService.Manifest manifest = homeM;
					if (manifest.Legacy == null)
					{
						manifest.Legacy = new List<LegacyRecord>();
					}
					homeM.Legacy.Add(new LegacyRecord
					{
						Branch = "public",
						Root = legacyRoot,
						MigratedAt = now,
						MigratedBy = env.ThisVersion,
						Items = items.Select((MoveItem i) => new MoveItem
						{
							Slot = i.Slot,
							From = i.From,
							To = i.To,
							Size = i.Size,
							Sha256 = i.Sha256,
							CreatedAt = i.CreatedAt,
							Placed = true,
							Linked = i.Linked
						}).ToList()
					});
				}
				homeM.Migration = null;
				Directory.CreateDirectory(home);
				string json;
				lock (GameBackupHome.ManifestLock)
				{
					BackupService.WriteManifest(home, homeM);
					json = JsonSerializer.Serialize(homeM, BackupService.ManifestJsonOptions);
				}
				GameBackupHome.UpdatePointer((GameBackupHome.PointerState p) =>
				{
					p.GtaPath = gtaPath;
					p.Active = true;
					p.OptOut = false;
					p.Refusal = null;
					p.Detail = null;
					p.NeedBytes = need;
					p.FreeBytes = check2.FreeBytes;
					p.CheckedAt = now;
					DateTime? activatedAt = p.ActivatedAt;
					DateTime valueOrDefault = activatedAt.GetValueOrDefault();
					if (!activatedAt.HasValue)
					{
						valueOrDefault = now;
						DateTime? activatedAt2 = valueOrDefault;
						p.ActivatedAt = activatedAt2;
					}
					p.ManifestMirror = json;
				});
				GameBackupHome.Write((items.Count == 0) ? ("бэкапы рядом с игрой включены (" + home + ")") : ($"бэкапы переехали к игре: {items.Count} файл(ов), {total >> 20} МБ, {(sameVolume ? "тот же раздел, жёсткими ссылками" : "копией со сверкой")}; " + "старое место в папке данных держу до подтверждения новой версии"));
				Report(progress, new GameBackupMoveProgress("done", 100, null, total, total, null));
				return new GameBackupMoveResult(Success: true, Active: true, check2, items.Count, null);
			}
			catch (OperationCanceledException)
			{
				GameBackupHome.Write("переезд прерван - продолжу на следующем запуске, бэкапы на старом месте целы");
				Report(progress, new GameBackupMoveProgress("error", 0, null, done0, total, "cancelled"));
				throw;
			}
			catch (Exception ex2)
			{
				GameBackupHome.Write("переезд не удался (" + ex2.Message + ") - остаюсь на старом месте, бэкапы целы");
				Report(progress, new GameBackupMoveProgress("error", 0, null, done0, total, ex2.Message));
				return new GameBackupMoveResult(Success: false, Active: false, check2, 0, ex2.Message);
			}
		}
	}

	private static List<MoveItem> Plan(BackupService.Manifest? legacy, string legacyRoot, BackupService.Manifest? homeM, string home, string exe)
	{
		List<MoveItem> list = new List<MoveItem>();
		if (legacy == null)
		{
			return list;
		}
		(string, Func<BackupService.Manifest, BackupService.FileEntry>, Action<BackupService.Manifest, BackupService.FileEntry>)[] slots = Slots;
		for (int i = 0; i < slots.Length; i++)
		{
			(string, Func<BackupService.Manifest, BackupService.FileEntry>, Action<BackupService.Manifest, BackupService.FileEntry>) tuple = slots[i];
			string item = tuple.Item1;
			Func<BackupService.Manifest, BackupService.FileEntry> item2 = tuple.Item2;
			BackupService.FileEntry fileEntry = item2(legacy);
			if (fileEntry == null || string.IsNullOrWhiteSpace(fileEntry.Path))
			{
				continue;
			}
			string text = Path.Combine(legacyRoot, fileEntry.Path);
			if (!File.Exists(text))
			{
				continue;
			}
			long length = new FileInfo(text).Length;
			if (!IsSnapshot(item) && fileEntry.Size > 0 && fileEntry.Size != length)
			{
				GameBackupHome.Write($"{fileEntry.Path}: размер {length} не тот, что в манифесте ({fileEntry.Size}) - битую чистую копию не переношу");
				continue;
			}
			if (item == "cleanUpdate" && !string.Equals(legacy.ExeVersion, exe, StringComparison.OrdinalIgnoreCase))
			{
				GameBackupHome.Write($"{fileEntry.Path}: чистая копия от версии игры {legacy.ExeVersion}, а игра уже {exe} - не переношу");
				continue;
			}
			if (homeM != null)
			{
				BackupService.FileEntry fileEntry2 = item2(homeM);
				if (fileEntry2 != null && fileEntry2.State == null && File.Exists(Path.Combine(home, fileEntry2.Path)))
				{
					continue;
				}
			}
			list.Add(new MoveItem
			{
				Slot = item,
				From = fileEntry.Path,
				To = (fileEntry.Path.EndsWith(".mgbak", StringComparison.OrdinalIgnoreCase) ? fileEntry.Path : (fileEntry.Path + ".mgbak")),
				Size = length,
				Sha256 = ((fileEntry.Size > 0 && fileEntry.Size != length) ? null : fileEntry.Sha256),
				CreatedAt = fileEntry.CreatedAt
			});
		}
		return list;
	}

	public static async Task<int> TryRetireLegacyAsync(string gtaPath, GameBackupEnv env, CancellationToken ct)
	{
		using (await GameBackupHome.LayoutGate.LockAsync(ct).ConfigureAwait(continueOnCapturedContext: false))
		{
			string home = GameBackupHome.HomeFor(gtaPath);
			BackupService.Manifest m = BackupService.ReadManifest(home);
			List<LegacyRecord> list = m?.Legacy;
			if (list == null || list.Count <= 0)
			{
				return 0;
			}
			int removed = 0;
			bool changed = false;
			foreach (LegacyRecord rec in list.Where((LegacyRecord r) => !r.Retired && r.Branch == "public"))
			{
				string text = WhyKeep(rec, env);
				if (text != null)
				{
					GameBackupHome.Write("старое место " + rec.Root + " пока держу: " + text);
					continue;
				}
				bool all = true;
				foreach (MoveItem it in rec.Items)
				{
					ct.ThrowIfCancellationRequested();
					string legacyAbs = Path.Combine(rec.Root, it.From);
					if (!File.Exists(legacyAbs))
					{
						continue;
					}
					if (await SafeToDeleteLegacyAsync(m, home, it, legacyAbs, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						try
						{
							File.Delete(legacyAbs);
							removed++;
							GameBackupHome.Write("старая копия " + it.From + " убрана");
						}
						catch (Exception ex)
						{
							all = false;
							GameBackupHome.Write(it.From + ": не удалить (" + ex.Message + ")");
						}
					}
					else
					{
						all = false;
					}
				}
				if (all)
				{
					rec.Retired = true;
					rec.RetiredAt = env.UtcNow();
					changed = true;
				}
			}
			if (changed || removed > 0)
			{
				lock (GameBackupHome.ManifestLock)
				{
					BackupService.Manifest manifest = BackupService.ReadManifest(home) ?? m;
					manifest.Legacy = m.Legacy;
					BackupService.WriteManifest(home, manifest);
				}
			}
			return removed;
		}
	}

	private static string? WhyKeep(LegacyRecord rec, GameBackupEnv env)
	{
		string text = env.BootOkVersion();
		if (text == null || BootTrial.NormalizeVersion(text) < BootTrial.NormalizeVersion(rec.MigratedBy))
		{
			return "новая версия ещё не подтвердила запуск (boot-ok)";
		}
		bool flag = env.UtcNow() - rec.MigratedAt >= GameBackupHome.LegacyKeep;
		bool flag2 = !BootTrial.SameVersion(env.ThisVersion, rec.MigratedBy);
		if (!flag && !flag2)
		{
			return $"с переезда {(env.UtcNow() - rec.MigratedAt).TotalDays:0.#} дн. и обновлений не было";
		}
		if (GameBackupHome.OtherBranchIsOld(env.OtherBranchInstalled))
		{
			return "вторая ветка MG на ПК ещё старой версии";
		}
		return null;
	}

	private static async Task<bool> SafeToDeleteLegacyAsync(BackupService.Manifest home, string homeRoot, MoveItem it, string legacyAbs, CancellationToken ct)
	{
		BackupService.FileEntry fileEntry = Slots.First(((string Name, Func<BackupService.Manifest, BackupService.FileEntry> Get, Action<BackupService.Manifest, BackupService.FileEntry> Set) s) => s.Name == it.Slot).Get(home);
		string homeAbs = Path.Combine(homeRoot, it.To);
		if (File.Exists(homeAbs))
		{
			if (RollbackPoint.SameFile(homeAbs, legacyAbs))
			{
				return true;
			}
			if (it.Sha256 == null)
			{
				return false;
			}
			string a = await LiveFileGuard.Sha256Async(legacyAbs, ct).ConfigureAwait(continueOnCapturedContext: false);
			string a2 = await LiveFileGuard.Sha256Async(homeAbs, ct).ConfigureAwait(continueOnCapturedContext: false);
			return string.Equals(a, it.Sha256, StringComparison.OrdinalIgnoreCase) && string.Equals(a2, it.Sha256, StringComparison.OrdinalIgnoreCase);
		}
		if (IsSnapshot(it.Slot))
		{
			return false;
		}
		return fileEntry != null && fileEntry.State == null && !string.Equals(fileEntry.Path, it.To, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(homeRoot, fileEntry.Path));
	}

	internal static async Task RecoverLostFromLegacyAsync(string home, CancellationToken ct)
	{
		_ = 1;
		try
		{
			BackupService.Manifest m = BackupService.ReadManifest(home);
			if (m?.Legacy == null)
			{
				return;
			}
			bool changed = false;
			foreach (LegacyRecord rec in m.Legacy.Where((LegacyRecord r) => !r.Retired))
			{
				foreach (MoveItem it in rec.Items)
				{
					BackupService.FileEntry e = Slots.First(((string Name, Func<BackupService.Manifest, BackupService.FileEntry> Get, Action<BackupService.Manifest, BackupService.FileEntry> Set) s) => s.Name == it.Slot).Get(m);
					if (e == null || !(e.State == "missing") || !string.Equals(e.Path, it.To, StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					string src = Path.Combine(rec.Root, it.From);
					string dst = Path.Combine(home, it.To);
					if (File.Exists(src) && it.Sha256 != null && string.Equals(await LiveFileGuard.Sha256Async(src, ct).ConfigureAwait(continueOnCapturedContext: false), it.Sha256, StringComparison.OrdinalIgnoreCase))
					{
						Directory.CreateDirectory(Path.GetDirectoryName(dst));
						if (!RollbackPoint.TryHardLink(src, dst))
						{
							await BackupService.CopyVerifiedAsync(src, dst, it.Size, it.Sha256, null, ct).ConfigureAwait(continueOnCapturedContext: false);
						}
						e.State = null;
						changed = true;
						GameBackupHome.Write(it.To + ": возвращён из старого места в папке данных");
					}
				}
			}
			if (changed)
			{
				lock (GameBackupHome.ManifestLock)
				{
					BackupService.WriteManifest(home, m);
				}
			}
		}
		catch (Exception ex)
		{
			GameBackupHome.Write("возврат пропавших бэкапов из папки данных: " + ex.Message);
		}
	}

	public static (bool Kept, long Bytes) LegacySummary()
	{
		string activeRoot = GameBackupHome.ActiveRoot;
		if (activeRoot != null)
		{
			List<LegacyRecord> list = BackupService.ReadManifest(activeRoot)?.Legacy;
			if (list != null)
			{
				bool item = false;
				long num = 0L;
				foreach (LegacyRecord item2 in list.Where((LegacyRecord r) => !r.Retired && r.Branch == "public"))
				{
					foreach (MoveItem item3 in item2.Items)
					{
						string text = Path.Combine(item2.Root, item3.From);
						if (!File.Exists(text))
						{
							continue;
						}
						item = true;
						if (!RollbackPoint.SameFile(text, Path.Combine(activeRoot, item3.To)))
						{
							try
							{
								num += new FileInfo(text).Length;
							}
							catch
							{
							}
						}
					}
				}
				return (Kept: item, Bytes: num);
			}
		}
		return (Kept: false, Bytes: 0L);
	}

	public static async Task<GameBackupMoveResult> ReturnToDataAsync(GameBackupEnv env, IProgress<GameBackupMoveProgress>? progress, CancellationToken ct)
	{
		using (await GameBackupHome.LayoutGate.LockAsync(ct).ConfigureAwait(continueOnCapturedContext: false))
		{
			await GameBackupHome.WaitCleanReadyAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			string activeGtaPath = GameBackupHome.ActiveGtaPath;
			if (activeGtaPath == null)
			{
				GameBackupHome.UpdatePointer((GameBackupHome.PointerState p) =>
				{
					p.OptOut = true;
					p.Active = false;
				});
				Report(progress, new GameBackupMoveProgress("done", 100, null, 0L, 0L, null));
				return new GameBackupMoveResult(Success: true, Active: false, null, 0, null);
			}
			string home = GameBackupHome.HomeFor(activeGtaPath);
			BackupService.Manifest m = BackupService.ReadManifest(home);
			string dataRoot = AppDataRoot.BackupRoot;
			BackupService.Manifest dataM = BackupService.ReadManifest(dataRoot) ?? new BackupService.Manifest
			{
				Version = 1
			};
			List<string> moved = new List<string>();
			long total = ((m == null) ? 0 : (from fileEntry in BackupService.Entries(m)
				where fileEntry.State == null
				select fileEntry).Sum((BackupService.FileEntry fileEntry) => fileEntry.Size));
			long done = 0L;
			try
			{
				if (m != null)
				{
					(string Name, Func<BackupService.Manifest, BackupService.FileEntry?> Get, Action<BackupService.Manifest, BackupService.FileEntry?> Set)[] slots = Slots;
					for (int num = 0; num < slots.Length; num++)
					{
						(string, Func<BackupService.Manifest, BackupService.FileEntry>, Action<BackupService.Manifest, BackupService.FileEntry>) tuple = slots[num];
						string item = tuple.Item1;
						Func<BackupService.Manifest, BackupService.FileEntry> item2 = tuple.Item2;
						Action<BackupService.Manifest, BackupService.FileEntry?> set = tuple.Item3;
						ct.ThrowIfCancellationRequested();
						BackupService.FileEntry e = item2(m);
						if (e == null)
						{
							continue;
						}
						string src = Path.Combine(home, e.Path);
						string text;
						string path;
						if (!e.Path.EndsWith(".mgbak", StringComparison.OrdinalIgnoreCase))
						{
							text = e.Path;
						}
						else
						{
							path = e.Path;
							int length = ".mgbak".Length;
							text = path.Substring(0, path.Length - length);
						}
						string rel = text;
						if (e.State != null || !File.Exists(src))
						{
							if (IsSnapshot(item) && item2(dataM) == null)
							{
								set(dataM, new BackupService.FileEntry
								{
									Path = rel,
									Size = e.Size,
									Sha256 = e.Sha256,
									CreatedAt = e.CreatedAt
								});
							}
							continue;
						}
						string dst = Path.Combine(dataRoot, rel);
						Directory.CreateDirectory(Path.GetDirectoryName(dst));
						path = e.Sha256;
						if (path == null)
						{
							path = await LiveFileGuard.Sha256Async(src, ct).ConfigureAwait(continueOnCapturedContext: false);
						}
						string sha = path;
						bool flag = File.Exists(dst);
						if (flag)
						{
							bool flag2 = RollbackPoint.SameFile(src, dst);
							if (!flag2)
							{
								flag2 = string.Equals(await LiveFileGuard.Sha256Async(dst, ct).ConfigureAwait(continueOnCapturedContext: false), sha, StringComparison.OrdinalIgnoreCase);
							}
							flag = flag2;
						}
						if (!flag)
						{
							if (File.Exists(dst))
							{
								File.Delete(dst);
							}
							if (!GameBackupHome.SameVolume(src, dst) || !RollbackPoint.TryHardLink(src, dst))
							{
								long baseDone = done;
								await BackupService.CopyVerifiedAsync(src, dst + ".mgpart", e.Size, sha, (int p) =>
								{
									Report(progress, new GameBackupMoveProgress("moving", (int)((total == 0L) ? 100 : ((baseDone + e.Size * p / 100) * 100 / total)), Path.GetFileName(rel), baseDone + e.Size * p / 100, total, null));
								}, ct).ConfigureAwait(continueOnCapturedContext: false);
								if (!string.Equals(await LiveFileGuard.Sha256Async(dst + ".mgpart", ct).ConfigureAwait(continueOnCapturedContext: false), sha, StringComparison.OrdinalIgnoreCase))
								{
									throw new GameBackupVerifyException(rel, "копия в папке данных не сошлась");
								}
								File.Move(dst + ".mgpart", dst, overwrite: true);
							}
						}
						set(dataM, new BackupService.FileEntry
						{
							Path = rel,
							Size = e.Size,
							Sha256 = sha,
							CreatedAt = e.CreatedAt
						});
						moved.Add(src);
						done += e.Size;
					}
					dataM.ExeVersion = m.ExeVersion;
					dataM.LastBackupAt = m.LastBackupAt;
					BackupService.WriteManifest(dataRoot, dataM);
				}
				Report(progress, new GameBackupMoveProgress("switching", 100, null, total, total, null));
				GameBackupHome.UpdatePointer((GameBackupHome.PointerState p) =>
				{
					p.Active = false;
					p.OptOut = true;
					p.ManifestMirror = null;
					p.Refusal = null;
				});
				Report(progress, new GameBackupMoveProgress("cleanup", 100, null, total, total, null));
				foreach (string item3 in moved)
				{
					try
					{
						File.Delete(item3);
					}
					catch (Exception ex)
					{
						GameBackupHome.Write(item3 + ": не удалить (" + ex.Message + ")");
					}
				}
				try
				{
					File.Delete(Path.Combine(home, "manifest.json"));
				}
				catch
				{
				}
				try
				{
					File.Delete(Path.Combine(home, "manifest.json.prev"));
				}
				catch
				{
				}
				TryRemoveEmptyTree(home);
				GameBackupHome.Write($"бэкапы вернулись в папку данных ({moved.Count} файл(ов))");
				Report(progress, new GameBackupMoveProgress("done", 100, null, total, total, null));
				return new GameBackupMoveResult(Success: true, Active: false, null, moved.Count, null);
			}
			catch (Exception ex2) when (!(ex2 is OperationCanceledException))
			{
				GameBackupHome.Write("возврат в папку данных не удался (" + ex2.Message + ") - бэкапы остаются рядом с игрой");
				Report(progress, new GameBackupMoveProgress("error", 0, null, done, total, ex2.Message));
				return new GameBackupMoveResult(Success: false, Active: true, null, 0, ex2.Message);
			}
		}
	}

	private static void TryRemoveEmptyTree(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				string[] directories = Directory.GetDirectories(dir);
				for (int i = 0; i < directories.Length; i++)
				{
					TryRemoveEmptyTree(directories[i]);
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

	public static string Uninstall(bool restoreGame, Func<bool>? otherBranchInstalled = null)
	{
		string gtaPath = GameBackupHome.ReadPointer().GtaPath;
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			return "папки рядом с игрой нет";
		}
		string text = GameBackupHome.HomeFor(gtaPath);
		if (!Directory.Exists(text))
		{
			TryDeletePointer();
			return "папки рядом с игрой нет";
		}
		if ((otherBranchInstalled ?? ((Func<bool>)(() => Directory.Exists(AppDataRoot.OtherBranchDataRoot))))())
		{
			return "вторая ветка MG пользуется той же папкой - оставлена";
		}
		int num = 0;
		if (restoreGame)
		{
			BackupService.Manifest manifest = BackupService.ReadManifest(text);
			if (manifest != null && string.Equals(manifest.ExeVersion, GameExeVersion(gtaPath), StringComparison.OrdinalIgnoreCase))
			{
				(BackupService.FileEntry, string)[] array = new (BackupService.FileEntry, string)[2]
				{
					(manifest.Files.CleanUpdate, "update\\update.rpf"),
					(manifest.Files.CleanDlc, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf")
				};
				for (int num2 = 0; num2 < array.Length; num2++)
				{
					var (fileEntry, text2) = array[num2];
					if (fileEntry == null || fileEntry.State != null)
					{
						continue;
					}
					string text3 = Path.Combine(text, fileEntry.Path);
					if (!File.Exists(text3) || (fileEntry.Size > 0 && new FileInfo(text3).Length != fileEntry.Size))
					{
						continue;
					}
					string text4 = Path.Combine(gtaPath, text2);
					try
					{
						if (File.Exists(text4))
						{
							File.SetAttributes(text4, File.GetAttributes(text4) & ~FileAttributes.ReadOnly);
						}
						FileSwap.MoveOverwriteWhenReleased(text3, text4, 30000);
						num++;
					}
					catch (Exception ex)
					{
						GameBackupHome.Write(text2 + ": вернуть при удалении не вышло (" + ex.Message + ")");
					}
				}
			}
		}
		try
		{
			Directory.Delete(text, recursive: true);
		}
		catch (Exception ex2)
		{
			return $"игра возвращена ({num}), но папку не удалить: {ex2.Message}";
		}
		TryDeletePointer();
		return $"игра возвращена к чистой ({num} файл.), папка рядом с игрой удалена";
	}

	private static void TryDeletePointer()
	{
		try
		{
			File.Delete(GameBackupHome.PointerPath);
			GameBackupHome.Invalidate();
		}
		catch
		{
		}
	}

	public static async Task<GameBackupMoveResult?> RunStartupAsync(string gtaPath, BackupService backup, GameBackupEnv env, IProgress<GameBackupMoveProgress>? progress, CancellationToken ct)
	{
		GameBackupHome.KnownGtaPath = gtaPath;
		GameBackupHome.RegisterThisBranch(env.ThisVersion);
		await backup.RecoverGameHomeAsync(gtaPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		GameBackupMoveResult result = null;
		if (!GameBackupHome.ReadPointer().OptOut)
		{
			result = await MigrateAsync(gtaPath, env, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		string activeGtaPath = GameBackupHome.ActiveGtaPath;
		if (activeGtaPath != null && GameBackupHome.SamePath(activeGtaPath, gtaPath))
		{
			await TryRetireLegacyAsync(gtaPath, env, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		return result;
	}
}
