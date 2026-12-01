using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public sealed class ImprovementManagerService
{
	public delegate Task DownloadAsync(string url, string destPath, Action<long, long>? bytesProgress, CancellationToken ct);

	public sealed class InstalledImprovement
	{
		public string Id { get; set; } = "";

		public string Name { get; set; } = "";

		public string ExclusiveGroup { get; set; } = "";

		public DateTime InstalledAt { get; set; }
	}

	public sealed class Registry
	{
		public List<InstalledImprovement> Items { get; set; } = new List<InstalledImprovement>();
	}

	public sealed class CatalogEntry
	{
		public string Id { get; set; } = "";

		public string Name { get; set; } = "";

		public string ExclusiveGroup { get; set; } = "";

		public string Category { get; set; } = "";

		public string BundleUrl { get; set; } = "";

		public string BundleSha256 { get; set; } = "";

		public long BundleSizeBytes { get; set; }

		public List<RequiredContainer> Requires { get; set; } = new List<RequiredContainer>();
	}

	public sealed class RequiredContainer
	{
		public string Path { get; set; } = "";

		public string Url { get; set; } = "";

		public string Sha256 { get; set; } = "";

		public long SizeBytes { get; set; }
	}

	public sealed class Result
	{
		public bool Success { get; set; }

		public string Message { get; set; } = "";

		public List<string> Notes { get; set; } = new List<string>();
	}

	private sealed class LocalCatalogFile
	{
		public List<CatalogEntry> Improvements { get; set; } = new List<CatalogEntry>();
	}

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static string Root => AppDataRoot.Dir("improvements");

	private static string BundlesDir => AppDataRoot.Dir("improvements", "bundles");

	private static string CleanDir => AppDataRoot.Dir("improvements", "clean");

	private static string RegistryPath => Path.Combine(Root, "installed.json");

	public static string LocalCatalogPath => Path.Combine(Root, "local.json");

	private static string? FindCleanUpdateRpf()
	{
		try
		{
			return GameBackupHome.CleanUpdateCopies().FirstOrDefault()?.FullName;
		}
		catch
		{
			return null;
		}
	}

	public Registry LoadRegistry()
	{
		return ReadRegistry();
	}

	public static Registry ReadRegistrySnapshot()
	{
		return ReadRegistry();
	}

	public static List<string> InstalledContainersCached()
	{
		return ReadRegistry().Items.Select((InstalledImprovement x) => x.Id).SelectMany(ContainersOfCached).Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	private static Registry ReadRegistry()
	{
		try
		{
			if (!File.Exists(RegistryPath))
			{
				return new Registry();
			}
			string text = File.ReadAllText(RegistryPath);
			return string.IsNullOrWhiteSpace(text) ? new Registry() : (JsonSerializer.Deserialize<Registry>(text, Json) ?? new Registry());
		}
		catch
		{
			return new Registry();
		}
	}

	private static void SaveRegistry(Registry r)
	{
		Directory.CreateDirectory(Root);
		File.WriteAllText(RegistryPath, JsonSerializer.Serialize(r, Json));
	}

	private static string BundleDir(string id)
	{
		return SafePath.ResolveInside(BundlesDir, id, Loc.T("misc.improvementId"));
	}

	public static string? LocalBundleDir(string id)
	{
		if (!SafePath.TryResolveInside(BundlesDir, id, out string fullPath, out string _))
		{
			return null;
		}
		if (!File.Exists(Path.Combine(fullPath, "improvement.json")))
		{
			return null;
		}
		return fullPath;
	}

	public static List<CatalogEntry> LoadLocalCatalog()
	{
		try
		{
			if (!File.Exists(LocalCatalogPath))
			{
				return new List<CatalogEntry>();
			}
			return JsonSerializer.Deserialize<LocalCatalogFile>(File.ReadAllText(LocalCatalogPath).TrimStart('\ufeff'), Json)?.Improvements ?? new List<CatalogEntry>();
		}
		catch
		{
			return new List<CatalogEntry>();
		}
	}

	public static List<CatalogEntry> MergeCatalog(IEnumerable<CatalogEntry> remote)
	{
		Dictionary<string, CatalogEntry> dictionary = new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);
		foreach (CatalogEntry item in remote)
		{
			dictionary[item.Id] = item;
		}
		foreach (CatalogEntry item2 in LoadLocalCatalog())
		{
			dictionary[item2.Id] = item2;
		}
		return dictionary.Values.OrderBy((CatalogEntry e) => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	public Task<Result> InstallAsync(string gtaRoot, CatalogEntry entry, IReadOnlyList<CatalogEntry> catalog, DownloadAsync download, Action<string, int, string?>? progress, Action<string> log, CancellationToken ct)
	{
		List<string> wantIds = (from x in LoadRegistry().Items
			where !x.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase)
			where string.IsNullOrWhiteSpace(entry.ExclusiveGroup) || !GroupOf(x).Equals(entry.ExclusiveGroup, StringComparison.OrdinalIgnoreCase)
			select x.Id).Append(entry.Id).ToList();
		return ApplySetAsync(gtaRoot, wantIds, catalog, download, progress, log, ct);
		string GroupOf(InstalledImprovement x)
		{
			CatalogEntry catalogEntry = catalog.FirstOrDefault((CatalogEntry c) => c.Id.Equals(x.Id, StringComparison.OrdinalIgnoreCase));
			if (catalogEntry == null)
			{
				return x.ExclusiveGroup;
			}
			return catalogEntry.ExclusiveGroup ?? "";
		}
	}

	public Task<Result> RemoveAsync(string gtaRoot, string id, IReadOnlyList<CatalogEntry> catalog, DownloadAsync download, Action<string, int, string?>? progress, Action<string> log, CancellationToken ct)
	{
		List<string> wantIds = (from x in LoadRegistry().Items
			select x.Id into x
			where !x.Equals(id, StringComparison.OrdinalIgnoreCase)
			select x).ToList();
		return ApplySetAsync(gtaRoot, wantIds, catalog, download, progress, log, ct);
	}

	public async Task<Result> ApplySetAsync(string gtaRoot, IReadOnlyList<string> wantIds, IReadOnlyList<CatalogEntry> catalog, DownloadAsync download, Action<string, int, string?>? progress, Action<string> log, CancellationToken ct)
	{
		List<string> installed = ReadRegistry().Items.Select((InstalledImprovement x) => x.Id).ToList();
		List<CatalogEntry> entries = new List<CatalogEntry>();
		List<string> dropped = new List<string>();
		foreach (string id in wantIds)
		{
			CatalogEntry catalogEntry = catalog.FirstOrDefault((CatalogEntry x) => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
			if (catalogEntry == null)
			{
				if (!installed.Any((string x) => x.Equals(id, StringComparison.OrdinalIgnoreCase)))
				{
					return Fail(Loc.T("error.improvementNotInCatalogRebuild", ("id", id)));
				}
				log("[Улучшения] '" + id + "' пропал из каталога, но стоит в игре - снимаю вместе с набором");
				dropped.Add(id);
			}
			else
			{
				entries.Add(catalogEntry);
			}
		}
		IGrouping<string, CatalogEntry> grouping = entries.Where((CatalogEntry e) => !string.IsNullOrWhiteSpace(e.ExclusiveGroup)).GroupBy((CatalogEntry e) => e.ExclusiveGroup, StringComparer.OrdinalIgnoreCase).FirstOrDefault((IGrouping<string, CatalogEntry> g) => g.Count() > 1);
		if (grouping != null)
		{
			return Fail(Loc.T("error.improvementExclusiveGroup", ("group", grouping.Key), ("names", string.Join(", ", grouping.Select((CatalogEntry x) => x.Name)))));
		}
		foreach (RequiredContainer item in entries.SelectMany((CatalogEntry e) => e.Requires))
		{
			if (!SafePath.TryResolveInside(gtaRoot, item.Path, out string _, out string error))
			{
				log("[Улучшения] ОТКАЗ: путь контейнера «" + item.Path + "» вне папки игры - " + error);
				return Fail(Loc.T("error.improvementWritesOutsideGame", ("path", item.Path)));
			}
		}
		List<string> placed = new List<string>();
		try
		{
			List<RequiredContainer> list = (from g in entries.SelectMany((CatalogEntry e) => e.Requires).GroupBy((RequiredContainer requiredContainer) => Norm(requiredContainer.Path), StringComparer.OrdinalIgnoreCase)
				select g.First()).ToList();
			progress?.Invoke("downloading", 5, Loc.T("install.checkingBaseContainers"));
			foreach (RequiredContainer r in list)
			{
				ct.ThrowIfCancellationRequested();
				await EnsureCleanContainerAsync(r, download, progress, log, ct);
				string text = PlaceContainerIfMissing(gtaRoot, r, log);
				if (text != null)
				{
					placed.Add(text);
				}
			}
			for (int i = 0; i < entries.Count; i++)
			{
				ct.ThrowIfCancellationRequested();
				int band = 20 + 50 * i / Math.Max(1, entries.Count);
				await EnsureBundleAsync(entries[i], download, progress, band, log, ct);
			}
			progress?.Invoke("injecting", 75, Loc.T("install.rebuildingSlots"));
			List<string> dirs = entries.Select((CatalogEntry e) => BundleDir(e.Id)).ToList();
			List<string> list2 = installed.Where((string value) => !entries.Any((CatalogEntry e) => e.Id.Equals(value, StringComparison.OrdinalIgnoreCase))).ToList();
			List<string> reset = list2.SelectMany(ContainersOfCached).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			if (reset.Count > 0)
			{
				log("[Улучшения] уходят: " + string.Join(", ", list2) + " - возвращаю контейнеры: " + string.Join(", ", reset));
			}
			List<string> leavingDirs = (from d in list2.Select(LocalBundleDir)
				where d != null
				select d).Cast<string>().ToList();
			List<string> list3 = list2.Where((string id2) => LocalBundleDir(id2) == null).ToList();
			if (list3.Count > 0)
			{
				log("[Улучшения] у уходящих нет кеша бандла (регистрацию не сбросить): " + string.Join(", ", list3));
			}
			ImprovementInstallService svc = new ImprovementInstallService();
			ImprovementApplyResult improvementApplyResult = await Task.Run(() => svc.Apply(new ImprovementInstallService.Request
			{
				GtaRoot = gtaRoot,
				ImprovementDirs = dirs,
				ContainersToReset = reset,
				LeavingImprovementDirs = leavingDirs,
				CleanContainerProvider = (string rel) =>
				{
					if (!SafePath.TryResolveInside(CleanDir, FlatName(rel), out string fullPath2, out string _))
					{
						return (string?)null;
					}
					return (!File.Exists(fullPath2)) ? null : fullPath2;
				},
				CleanUpdateRpfPath = FindCleanUpdateRpf()
			}, log), ct);
			if (!improvementApplyResult.Success)
			{
				RollbackPlaced(placed, log);
				progress?.Invoke("error", 75, improvementApplyResult.Message);
				return new Result
				{
					Success = false,
					Message = improvementApplyResult.Message,
					Notes = improvementApplyResult.Notes
				};
			}
			SaveRegistry(new Registry
			{
				Items = entries.Select((CatalogEntry e) => new InstalledImprovement
				{
					Id = e.Id,
					Name = e.Name,
					ExclusiveGroup = (e.ExclusiveGroup ?? ""),
					InstalledAt = DateTime.Now
				}).ToList()
			});
			progress?.Invoke("done", 100, null);
			foreach (string item2 in dropped)
			{
				improvementApplyResult.Notes.Insert(0, Loc.T("error.improvementNotInCatalogRebuild", ("id", item2)));
			}
			Result result = new Result();
			result.Success = true;
			result.Message = ((entries.Count == 0) ? Loc.T("misc.improvementsRemovedClean") : Loc.T("misc.improvementsInstalledList", ("names", string.Join(", ", entries.Select((CatalogEntry e) => e.Name)))));
			result.Notes = improvementApplyResult.Notes;
			return result;
		}
		catch (OperationCanceledException)
		{
			RollbackPlaced(placed, log);
			throw;
		}
		catch (Exception ex2)
		{
			RollbackPlaced(placed, log);
			progress?.Invoke("error", 0, ex2.Message);
			return Fail(ex2.GetType().Name + ": " + ex2.Message);
		}
	}

	private static void RollbackPlaced(List<string> placed, Action<string> log)
	{
		foreach (string item in placed)
		{
			try
			{
				if (File.Exists(item))
				{
					File.Delete(item);
				}
				log("[Улучшения] откат: убран " + item);
			}
			catch (Exception ex)
			{
				log("[Улучшения] откат: не удалось убрать " + item + " - " + ex.Message);
			}
		}
		placed.Clear();
	}

	private static IEnumerable<string> ContainersOfCached(string id)
	{
		string text = LocalBundleDir(id);
		if (text == null)
		{
			yield break;
		}
		List<ImprovementSlot> list;
		try
		{
			list = JsonSerializer.Deserialize<ImprovementManifest>(File.ReadAllText(Path.Combine(text, "improvement.json")), Json)?.Slots ?? new List<ImprovementSlot>();
		}
		catch
		{
			yield break;
		}
		foreach (ImprovementSlot item in list)
		{
			if (!string.IsNullOrWhiteSpace(item.Container))
			{
				yield return item.Container;
			}
		}
	}

	public static Result WipeAllLocal(string gtaRoot, Action<string> log)
	{
		Result result = new Result
		{
			Success = true
		};
		List<string> list = ReadRegistry().Items.Select((InstalledImprovement x) => x.Id).ToList();
		foreach (string item in list.SelectMany(ContainersOfCached).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				if (!SafePath.TryResolveInside(gtaRoot, item, out string fullPath, out string error))
				{
					log("[Улучшения] откат: путь «" + item + "» вне папки игры - " + error);
				}
				else if (File.Exists(fullPath))
				{
					string text = CleanCopyPath(item);
					if (!File.Exists(text))
					{
						log("[Улучшения] откат: чистой копии " + item + " нет - остаётся как есть");
						result.Notes.Add(Loc.T("error.noCleanCopyForContainer", ("container", item)));
						continue;
					}
					File.Copy(text, fullPath, overwrite: true);
					log($"[Улучшения] откат: {item} возвращён чистым ({new FileInfo(text).Length:N0} б)");
					result.Notes.Add(item + " - возвращён чистым");
				}
			}
			catch (Exception ex)
			{
				log("[Улучшения] откат: " + item + " не восстановлен - " + ex.Message);
				result.Notes.Add(item + " - " + ex.Message);
			}
		}
		try
		{
			if (File.Exists(RegistryPath))
			{
				File.Delete(RegistryPath);
			}
			log($"[Улучшения] откат: реестр установленного очищен ({list.Count} шт)");
		}
		catch (Exception ex2)
		{
			log("[Улучшения] откат: реестр не удалось стереть - " + ex2.Message);
			result.Success = false;
			result.Message = ex2.Message;
		}
		return result;
	}

	private static async Task EnsureCleanContainerAsync(RequiredContainer r, DownloadAsync download, Action<string, int, string?>? progress, Action<string> log, CancellationToken ct)
	{
		Directory.CreateDirectory(CleanDir);
		string dst = CleanCopyPath(r.Path);
		if (string.IsNullOrWhiteSpace(r.Sha256))
		{
			throw new InvalidOperationException(Loc.T("error.baseContainerNoSha", ("path", r.Path)));
		}
		if (File.Exists(dst) && new FileInfo(dst).Length == r.SizeBytes && Sha256(dst).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		if (string.IsNullOrWhiteSpace(r.Url))
		{
			throw new InvalidOperationException(Loc.T("error.baseContainerNoUrl", ("path", r.Path)));
		}
		log($"[Улучшения] качаю чистый контейнер {r.Path} ({r.SizeBytes:N0} б)");
		progress?.Invoke("downloading", 8, Loc.T("install.baseContainer", ("file", Path.GetFileName(r.Path))));
		await download(r.Url, dst, null, ct);
		string text = Sha256(dst);
		if (!text.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				File.Delete(dst);
			}
			catch
			{
			}
			throw new InvalidOperationException(Loc.T("error.baseContainerShaMismatch", ("file", Path.GetFileName(r.Path)), ("expected", r.Sha256.Substring(0, 16)), ("actual", text.Substring(0, 16))));
		}
	}

	private static string? PlaceContainerIfMissing(string gtaRoot, RequiredContainer r, Action<string> log)
	{
		string text = SafePath.ResolveInside(gtaRoot, r.Path, Loc.T("misc.improvementBaseContainerPath"));
		if (File.Exists(text))
		{
			return null;
		}
		string text2 = CleanCopyPath(r.Path);
		if (!File.Exists(text2))
		{
			throw new InvalidOperationException(Loc.T("error.noLocalContainerCopy", ("path", r.Path)));
		}
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.Copy(text2, text, overwrite: false);
		log($"[Улучшения] в игре не было {r.Path} - положил чистый ({r.SizeBytes:N0} б)");
		return text;
	}

	private static async Task EnsureBundleAsync(CatalogEntry e, DownloadAsync download, Action<string, int, string?>? progress, int band, Action<string> log, CancellationToken ct)
	{
		string dir = BundleDir(e.Id);
		string marker = Path.Combine(dir, ".sha256");
		if (File.Exists(Path.Combine(dir, "improvement.json")) && File.Exists(marker) && File.ReadAllText(marker).Trim().Equals(e.BundleSha256, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		Directory.CreateDirectory(BundlesDir);
		string zip = SafePath.ResolveLeafInside(BundlesDir, e.Id + ".zip", Loc.T("misc.improvementId"));
		log($"[Улучшения] качаю {e.Name} ({e.BundleSizeBytes:N0} б)");
		await download(e.BundleUrl, zip, (long got, long total) =>
		{
			if (total > 0)
			{
				progress?.Invoke("downloading", band + (int)(20 * got / total), Loc.T("install.downloadingMb", ("name", e.Name), ("done", got / 1048576), ("total", total / 1048576)));
			}
		}, ct);
		if (string.IsNullOrWhiteSpace(e.BundleSha256))
		{
			try
			{
				File.Delete(zip);
			}
			catch
			{
			}
			throw new InvalidOperationException(Loc.T("error.bundleNoSha", ("name", e.Name)));
		}
		string text = Sha256(zip);
		if (!text.Equals(e.BundleSha256, StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				File.Delete(zip);
			}
			catch
			{
			}
			throw new InvalidOperationException(Loc.T("error.bundleShaMismatch", ("name", e.Name), ("expected", e.BundleSha256.Substring(0, 16)), ("actual", text.Substring(0, 16))));
		}
		if (Directory.Exists(dir))
		{
			Directory.Delete(dir, recursive: true);
		}
		Directory.CreateDirectory(dir);
		progress?.Invoke("extracting", band + 20, Loc.T("install.extracting", ("name", e.Name)));
		ZipFile.ExtractToDirectory(zip, dir);
		try
		{
			File.Delete(zip);
		}
		catch
		{
		}
		if (!File.Exists(Path.Combine(dir, "improvement.json")))
		{
			throw new InvalidOperationException(Loc.T("error.bundleNoImprovementJson", ("name", e.Name)));
		}
		File.WriteAllText(marker, e.BundleSha256);
	}

	private static string FlatName(string relPath)
	{
		return Norm(relPath).Replace('/', '_');
	}

	private static string CleanCopyPath(string relPath)
	{
		return SafePath.ResolveLeafInside(CleanDir, FlatName(relPath), Loc.T("misc.localContainerCopyName"));
	}

	private static string Norm(string p)
	{
		return SafePath.NormalizeRelative(p);
	}

	private static string Sha256(string path)
	{
		using FileStream inputStream = File.OpenRead(path);
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}

	private static Result Fail(string msg)
	{
		return new Result
		{
			Success = false,
			Message = msg
		};
	}
}
