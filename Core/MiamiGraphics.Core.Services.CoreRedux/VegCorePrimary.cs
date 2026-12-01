using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.Services.Vegetation.Build;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using MiamiGraphics.Core.Services.Vegetation.Index;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class VegCorePrimary
{
	public sealed record Paths(string Game, string WorkDir, string IndexCacheDir, string InventoryFile);

	private sealed class Progress(IProgress<VegProgress> to, IReadOnlyDictionary<string, VegJob> jobs, int total) : IProgress<MgCoreProgress>
	{
		public void Report(MgCoreProgress p)
		{
			int done = (int)Math.Round(Math.Clamp(p.Fraction, 0f, 1f) * (float)total);
			switch (p.Phase)
			{
			case "veg.build":
			{
				string phase = (jobs.TryGetValue(p.Detail ?? "", out VegJob value) ? VegetationBuilder.PhaseOf(value) : "foliage");
				to.Report(new VegProgress("apply", phase, done, total, string.IsNullOrEmpty(p.Detail) ? null : p.Detail));
				break;
			}
			case "veg.load":
			case "veg.index":
				to.Report(new VegProgress("apply", "read", 0, total));
				break;
			}
		}
	}

	public const string Flag = "veg_build";

	public const string Op = "veg.build";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	public static async Task<VegetationBuildResult?> TryBuildAsync(VegetationPlan plan, VegetationGameIndex? index, VegetationInventory inventory, GreenPack? green, Paths paths, int workers, IProgress<VegProgress>? progress, CancellationToken ct)
	{
		if (!CorePrimary.On("veg_build"))
		{
			return null;
		}
		Stopwatch sw = Stopwatch.StartNew();
		string payload = Path.Combine(Path.GetFullPath(paths.WorkDir), "payload");
		string tmp = Path.Combine(Path.GetFullPath(paths.WorkDir), "core-plan");
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				Fail("unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), mgCoreLoadResult.Message);
				return null;
			}
			Directory.CreateDirectory(tmp);
			TryDelete(payload);
			string planPath = Path.Combine(tmp, "plan.json");
			await File.WriteAllBytesAsync(planPath, VegCoreShadow.PlanJson(plan, inventory), ct).ConfigureAwait(continueOnCapturedContext: false);
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["plan"] = planPath,
				["inventory"] = Path.GetFullPath(paths.InventoryFile),
				["game"] = Path.GetFullPath(paths.Game),
				["cache"] = Path.Combine(Path.GetFullPath(paths.IndexCacheDir), "core"),
				["keys"] = KeysDir(),
				["work"] = Path.GetFullPath(paths.WorkDir),
				["workers"] = Math.Clamp(workers, 1, 32),
				["limit"] = Math.Max(1, plan.Jobs.Count) + 16
			};
			if (green != null)
			{
				dictionary["green"] = Path.GetFullPath(green.Path);
			}
			Dictionary<string, VegJob> jobs = plan.Jobs.GroupBy((VegJob j) => j.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, VegJob> g) => g.Key, (IGrouping<string, VegJob> g) => g.First(), StringComparer.OrdinalIgnoreCase);
			int total = plan.Jobs.Count;
			Progress progress2 = ((progress == null) ? null : new Progress(progress, jobs, total));
			MgCoreResult r;
			try
			{
				r = await core.RunAsync("veg.build", dictionary, progress2, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				TryDelete(payload);
				throw;
			}
			if (!r.Ok)
			{
				if (ct.IsCancellationRequested)
				{
					TryDelete(payload);
					throw new OperationCanceledException(ct);
				}
				Fail("refused", r.Error?.Key ?? $"core.code_{r.Code}", r.Error?.Message);
				return null;
			}
			(VegetationBuildResult, string, string) tuple = await Task.Run(() => Result(r.Result, plan, index, green, payload, paths.IndexCacheDir, workers, sw.Elapsed.TotalSeconds), ct).ConfigureAwait(continueOnCapturedContext: false);
			string item = tuple.Item2;
			if (item != null)
			{
				Fail("error", item, tuple.Item3);
				return null;
			}
			CorePrimary.Log("veg_build", "veg.build", "core", null, sw.ElapsedMilliseconds);
			progress?.Report(new VegProgress("apply", "done", total, total));
			return tuple.Item1;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			TryDelete(payload);
			throw;
		}
		catch (Exception ex3)
		{
			Fail("error", "veg.primary_exception", ex3.GetType().Name + ": " + ex3.Message);
			return null;
		}
		finally
		{
			TryDelete(tmp);
		}
		void Fail(string result, string key, string? message)
		{
			CorePrimary.Log("veg_build", "veg.build", result, key, sw.ElapsedMilliseconds, null, message);
			TryDelete(payload);
		}
	}

	private static (VegetationBuildResult? Build, string? Error, string? Detail) Result(JsonElement e, VegetationPlan plan, VegetationGameIndex? index, GreenPack? green, string payload, string indexCacheDir, int workers, double seconds)
	{
		if (e.TryGetProperty("entries_total", out var value) && e.TryGetProperty("entries", out var value2) && value2.GetArrayLength() != value.GetInt32())
		{
			return (Build: null, Error: "veg.primary_entries_cut", Detail: null);
		}
		VegBuildReport vegBuildReport = Report(e.GetProperty("report"));
		HashSet<string> hashSet = new HashSet<string>(vegBuildReport.Failed.Select((string f) => f.Split(':', 2)[0].Trim()), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string text = VegetationBuilder.GreenSha(green);
		foreach (VegJob job in plan.Jobs)
		{
			if (hashSet.Contains(job.Name))
			{
				continue;
			}
			if (job.Kind == VegJobKind.Stub)
			{
				dictionary[job.Name] = "stub:" + text;
				continue;
			}
			VegSource vegSource = index?.Find(job.Name);
			if (vegSource != null)
			{
				dictionary[job.Name] = vegSource.Identity;
			}
		}
		List<VegetationPayloadEntry> list = new List<VegetationPayloadEntry>();
		Dictionary<string, VegManifestEntry> dictionary2 = new Dictionary<string, VegManifestEntry>(StringComparer.OrdinalIgnoreCase);
		string fullPath = Path.GetFullPath(payload);
		foreach (JsonElement item in e.GetProperty("entries").EnumerateArray())
		{
			string text2 = item.GetProperty("name").GetString();
			string fullPath2 = Path.GetFullPath(item.GetProperty("path").GetString());
			long @int = item.GetProperty("size").GetInt64();
			string sha = item.GetProperty("sha256").GetString().ToLowerInvariant();
			if (!fullPath2.StartsWith(fullPath, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath2) || new FileInfo(fullPath2).Length != @int)
			{
				return (Build: null, Error: "veg.primary_bad_entry", Detail: $"{text2}: {item.GetProperty("path").GetString()} ({@int} Б) не файл в {fullPath}");
			}
			list.Add(new VegetationPayloadEntry(text2, fullPath2, @int, sha));
			dictionary2[text2] = new VegManifestEntry(text2, dictionary.GetValueOrDefault(text2) ?? "", sha, @int);
		}
		if (index != null)
		{
			try
			{
				index.SaveIdentities(indexCacheDir);
			}
			catch
			{
			}
		}
		double value3 = 0.0;
		if (e.TryGetProperty("phases", out var value4) && value4.TryGetProperty("work", out var value5) && value5.ValueKind == JsonValueKind.Number && value5.GetDouble() > 0.0)
		{
			value3 = (double)vegBuildReport.SourceBytes / 1048576.0 / (value5.GetDouble() / 1000.0) * (double)Math.Clamp(workers, 1, 32);
		}
		return (Build: new VegetationBuildResult(list, vegBuildReport, dictionary2, seconds)
		{
			Sources = dictionary,
			ThroughputMBps = Math.Round(value3, 2)
		}, Error: null, Detail: null);
	}

	internal static VegBuildReport Report(JsonElement r)
	{
		VegBuildReport vegBuildReport = new VegBuildReport
		{
			Jobs = I(r, "jobs"),
			Files = I(r, "files"),
			Bytes = L(r, "bytes"),
			SourceBytes = L(r, "sourceBytes"),
			Built = I(r, "built"),
			Hits = I(r, "hits"),
			Unchanged = I(r, "unchanged"),
			SharedTail = I(r, "sharedTail"),
			NotGreen = I(r, "notGreen")
		};
		S("missing", vegBuildReport.Missing);
		S("failed", vegBuildReport.Failed);
		S("rebuilt", vegBuildReport.Rebuilt);
		S("skipped", vegBuildReport.Skipped);
		if (r.TryGetProperty("parts", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty item in value.EnumerateObject())
			{
				vegBuildReport.Parts[item.Name] = new VegPartReport
				{
					Files = I(item.Value, "files"),
					Bytes = L(item.Value, "bytes"),
					Missing = I(item.Value, "missing"),
					SharedTail = I(item.Value, "sharedTail"),
					NotGreen = I(item.Value, "notGreen"),
					Unchanged = I(item.Value, "unchanged")
				};
			}
		}
		if (r.TryGetProperty("counts", out var value2) && value2.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty item2 in value2.EnumerateObject())
			{
				vegBuildReport.Counts[item2.Name] = item2.Value.GetInt64();
			}
		}
		return vegBuildReport;
		static int I(JsonElement o, string k)
		{
			if (!o.TryGetProperty(k, out var value3) || value3.ValueKind != JsonValueKind.Number)
			{
				return 0;
			}
			return value3.GetInt32();
		}
		static long L(JsonElement o, string k)
		{
			if (!o.TryGetProperty(k, out var value3) || value3.ValueKind != JsonValueKind.Number)
			{
				return 0L;
			}
			return value3.GetInt64();
		}
		void S(string k, List<string> to)
		{
			if (r.TryGetProperty(k, out var value3) && value3.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item3 in value3.EnumerateArray())
				{
					string text = item3.GetString();
					if (text != null)
					{
						to.Add(text);
					}
				}
			}
		}
	}

	private static string? KeysDir()
	{
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	private static void TryDelete(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
	}

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
	}
}
