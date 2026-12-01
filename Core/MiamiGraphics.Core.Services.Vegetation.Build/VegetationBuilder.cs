using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using MiamiGraphics.Core.Services.Vegetation.Index;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public static class VegetationBuilder
{
	private sealed class Prepared
	{
		public required VegJob Job;

		public string? Key;

		public string? Identity;

		public bool Missing;

		public string? Failed;

		public bool Hit;

		public byte[]? Bytes;

		public string Sha = "";

		public long SourceBytes;

		public VegJobOutcome? Outcome;
	}

	private static readonly Dictionary<string, (string Stamp, string Sha)> GreenShas = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);

	public static string GreenSha(GreenPack? green)
	{
		if (green == null)
		{
			return "-";
		}
		FileInfo fileInfo = new FileInfo(green.Path);
		string text = $"{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}";
		lock (GreenShas)
		{
			if (GreenShas.TryGetValue(fileInfo.FullName, out (string, string) value) && value.Item1 == text)
			{
				return value.Item2;
			}
			string text2 = VegHash.Sha256File(fileInfo.FullName);
			GreenShas[fileInfo.FullName] = (text, text2);
			return text2;
		}
	}

	public static async Task<VegetationBuildResult> BuildAsync(VegetationPlan plan, VegetationGameIndex index, VegetationInventory inventory, GreenPack? green, BuildOptions options, IProgress<VegProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch sw = Stopwatch.StartNew();
		int workers = Math.Clamp(options.Workers, 1, 16);
		VegBuildContext ctx = new VegBuildContext(plan.Looks, inventory, green);
		string greenSha = GreenSha(green);
		BuildCache cache = ((options.CachePath != null) ? BuildCache.Load(options.CachePath) : BuildCache.InMemory());
		cache.BeginGeneration();
		VegetationDlcReader installed = null;
		if (options.GtaRoot != null)
		{
			try
			{
				installed = VegetationDlcReader.For(options.GtaRoot);
			}
			catch
			{
				installed = null;
			}
		}
		string payloadDir = Path.Combine(Path.GetFullPath(options.WorkDir), "payload");
		Directory.CreateDirectory(payloadDir);
		VegBuildReport report = new VegBuildReport
		{
			Jobs = plan.Jobs.Count
		};
		foreach (VegJob item2 in plan.Missing)
		{
			report.Missing.Add(item2.Name);
			foreach (string part in item2.Parts)
			{
				report.Parts[part].Missing++;
			}
		}
		List<VegetationPayloadEntry> entries = new List<VegetationPayloadEntry>();
		Dictionary<string, VegManifestEntry> manifest = new Dictionary<string, VegManifestEntry>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		int total = plan.Jobs.Count;
		int done = 0;
		long workBytes = 0L;
		double workSeconds = 0.0;
		progress?.Report(new VegProgress("apply", "read", 0, total));
		CancellationToken token;
		SemaphoreSlim lanes;
		SemaphoreSlim bigLane;
		using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
		{
			token = linked.Token;
			lanes = new SemaphoreSlim(workers);
			bigLane = new SemaphoreSlim(1);
			Channel<Task<Prepared>> channel = Channel.CreateBounded<Task<Prepared>>(new BoundedChannelOptions(Math.Max(2, workers * 2))
			{
				SingleReader = true,
				SingleWriter = true,
				FullMode = BoundedChannelFullMode.Wait
			});
			List<Task<Prepared>> started = new List<Task<Prepared>>();
			Task producer = Task.Run(async () =>
			{
				try
				{
					foreach (VegJob job in plan.Jobs)
					{
						token.ThrowIfCancellationRequested();
						Task<Prepared> item = Task.Run(() => Run(job), token);
						lock (started)
						{
							started.Add(item);
						}
						await channel.Writer.WriteAsync(item, token).ConfigureAwait(continueOnCapturedContext: false);
					}
					channel.Writer.TryComplete();
				}
				catch (Exception error)
				{
					channel.Writer.TryComplete(error);
				}
			}, token);
			bool finished = false;
			try
			{
				_ = 3;
				try
				{
					await foreach (Task<Prepared> item3 in channel.Reader.ReadAllAsync(token).ConfigureAwait(continueOnCapturedContext: false))
					{
						Prepared prepared = await item3.WaitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
						Absorb(prepared);
						done++;
						progress?.Report(new VegProgress("apply", PhaseOf(prepared.Job), done, total, prepared.Job.Name));
					}
					await producer.ConfigureAwait(continueOnCapturedContext: false);
					finished = true;
				}
				catch (OperationCanceledException inner) when (ct.IsCancellationRequested)
				{
					throw new VegetationDlcException("veg:cancelled", "Сборка растительности отменена.", null, inner);
				}
			}
			finally
			{
				if (!finished)
				{
					try
					{
						linked.Cancel();
					}
					catch (ObjectDisposedException)
					{
					}
					await producer.ContinueWith((Task _) =>
					{
					}, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).ConfigureAwait(continueOnCapturedContext: false);
					Task[] tasks;
					lock (started)
					{
						tasks = ((IEnumerable<Task>)started).ToArray();
					}
					await Task.WhenAll(tasks).ContinueWith((Task _) =>
					{
					}, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			cache.Save();
			if (options.IndexCacheDir != null)
			{
				try
				{
					index.SaveIdentities(options.IndexCacheDir);
				}
				catch
				{
				}
			}
			progress?.Report(new VegProgress("apply", "done", total, total));
			double value = ((workSeconds > 0.0) ? ((double)workBytes / 1048576.0 / workSeconds * (double)workers) : 0.0);
			return new VegetationBuildResult(entries, report, manifest, sw.Elapsed.TotalSeconds)
			{
				Sources = sources,
				ThroughputMBps = Math.Round(value, 2)
			};
		}
		void Absorb(Prepared p)
		{
			VegJob job = p.Job;
			if (p.Missing)
			{
				report.Missing.Add(job.Name);
				{
					foreach (string part2 in job.Parts)
					{
						report.Parts[part2].Missing++;
					}
					return;
				}
			}
			if (p.Failed != null)
			{
				report.Failed.Add(p.Failed);
			}
			else
			{
				if (p.Key != null)
				{
					if (p.Hit)
					{
						cache.Touch(p.Key);
					}
					else
					{
						BuildCache buildCache = cache;
						string? key = p.Key;
						string name = job.Name;
						string sha = ((p.Bytes != null) ? p.Sha : null);
						long size = p.Bytes?.LongLength ?? 0;
						byte[] bytes = p.Bytes;
						buildCache.Remember(key, name, sha, size, (bytes != null && bytes.Length >= 16) ? Convert.ToHexString(bytes, 0, 16).ToLowerInvariant() : null);
					}
				}
				if (p.Identity != null)
				{
					sources[job.Name] = p.Identity;
				}
				if (p.Hit)
				{
					report.Hits++;
				}
				else
				{
					report.Built++;
					report.Rebuilt.Add(job.Name);
				}
				report.SourceBytes += p.SourceBytes;
				VegJobOutcome outcome = p.Outcome;
				if (outcome != null)
				{
					report.SharedTail += outcome.SharedTail;
					report.NotGreen += outcome.NotGreen;
					foreach (var (key2, num2) in outcome.Counts)
					{
						report.Counts[key2] = report.Counts.GetValueOrDefault(key2) + num2;
					}
					foreach (string item4 in outcome.Skipped)
					{
						if (report.Skipped.Count < 500)
						{
							report.Skipped.Add(job.Name + ": " + item4);
						}
					}
					foreach (string part3 in job.Parts)
					{
						report.Parts[part3].SharedTail += outcome.SharedTail;
						report.Parts[part3].NotGreen += outcome.NotGreen;
					}
				}
				if (p.Bytes == null)
				{
					report.Unchanged++;
					{
						foreach (string part4 in job.Parts)
						{
							report.Parts[part4].Unchanged++;
						}
						return;
					}
				}
				string text2 = Path.Combine(payloadDir, job.Name);
				File.WriteAllBytes(text2, p.Bytes);
				entries.Add(new VegetationPayloadEntry(job.Name, text2, p.Bytes.LongLength, p.Sha));
				manifest[job.Name] = new VegManifestEntry(job.Name, p.Identity ?? "", p.Sha, p.Bytes.LongLength);
				report.Files++;
				report.Bytes += p.Bytes.LongLength;
				foreach (string part5 in job.Parts)
				{
					report.Parts[part5].Files++;
					report.Parts[part5].Bytes += p.Bytes.LongLength;
				}
				p.Bytes = null;
			}
		}
		Prepared Prepare(VegJob job)
		{
			Prepared prepared2 = new Prepared
			{
				Job = job
			};
			VegSource vegSource = null;
			if (job.Kind == VegJobKind.Stub)
			{
				prepared2.Identity = "stub:" + greenSha;
			}
			else
			{
				vegSource = index.Find(job.Name);
				if (vegSource == null)
				{
					prepared2.Missing = true;
					return prepared2;
				}
				if (vegSource.IdentityKnown)
				{
					prepared2.Identity = vegSource.Identity;
				}
			}
			if (prepared2.Identity != null && TryHit(prepared2, BuildCache.Key(job, prepared2.Identity, inventory.Sha256, greenSha)))
			{
				return prepared2;
			}
			byte[] array = null;
			if (vegSource != null)
			{
				array = index.Read(vegSource, token);
				if (prepared2.Identity == null)
				{
					index.RememberBytes(vegSource, array);
					prepared2.Identity = vegSource.Identity;
					if (TryHit(prepared2, BuildCache.Key(job, prepared2.Identity, inventory.Sha256, greenSha)))
					{
						return prepared2;
					}
				}
				prepared2.SourceBytes = array.Length;
			}
			Prepared prepared3 = prepared2;
			if (prepared3.Key == null)
			{
				prepared3.Key = BuildCache.Key(job, prepared2.Identity, inventory.Sha256, greenSha);
			}
			long timestamp = Stopwatch.GetTimestamp();
			try
			{
				prepared3 = prepared2;
				prepared3.Outcome = job.Kind switch
				{
					VegJobKind.Game => FileJobRunner.Run(job, array, ctx, token), 
					VegJobKind.Grass => GrassJobRunner.Run(job, array, ctx, token), 
					_ => GrassJobRunner.Stub(job, ctx), 
				};
			}
			catch (Exception ex2) when (!(ex2 is OperationCanceledException) && !(ex2 is VegIndexStaleException))
			{
				prepared2.Failed = $"{job.Name}: {ex2.GetType().Name}: {ex2.Message}";
				return prepared2;
			}
			lock (report)
			{
				workBytes += prepared2.SourceBytes;
				workSeconds += Stopwatch.GetElapsedTime(timestamp).TotalSeconds;
			}
			prepared2.Bytes = prepared2.Outcome.Bytes;
			prepared2.Sha = ((prepared2.Bytes != null) ? VegHash.Sha256(prepared2.Bytes) : "");
			return prepared2;
		}
		async Task<Prepared> Run(VegJob job)
		{
			bool big = false;
			if (job.Kind != VegJobKind.Stub)
			{
				VegSource vegSource = index.Find(job.Name);
				if (vegSource != null && vegSource.UncompressedSize > options.BigFileBytes)
				{
					big = true;
				}
			}
			if (big)
			{
				await bigLane.WaitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
			}
			try
			{
				await lanes.WaitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
				try
				{
					token.ThrowIfCancellationRequested();
					using (BackgroundWork.LowerThread())
					{
						return Prepare(job);
					}
				}
				finally
				{
					lanes.Release();
				}
			}
			finally
			{
				if (big)
				{
					bigLane.Release();
				}
			}
		}
		bool TryHit(Prepared p, string key)
		{
			p.Key = key;
			BuildCacheEntry buildCacheEntry = cache.Lookup(key);
			if (buildCacheEntry == null)
			{
				return false;
			}
			if (buildCacheEntry.Unchanged)
			{
				p.Hit = true;
				return true;
			}
			byte[] array = null;
			try
			{
				array = installed?.TryRead(buildCacheEntry.Name);
			}
			catch
			{
				array = null;
			}
			array = BuildCache.Verify(buildCacheEntry, array);
			if (array == null)
			{
				return false;
			}
			p.Hit = true;
			p.Bytes = array;
			p.Sha = buildCacheEntry.Sha256;
			return true;
		}
	}

	public static string PhaseOf(VegJob job)
	{
		if (job.Kind != VegJobKind.Grass)
		{
			if (!job.Parts.Contains("distant") || !(job.Leaves == null))
			{
				if (!(job.Leaves?.Group == "bush") && !job.Parts.Contains("hedges"))
				{
					if (!(job.Leaves != null) && job.Cards == null)
					{
						return "grass";
					}
					return "foliage";
				}
				return "bushes";
			}
			return "distant";
		}
		return "maps";
	}
}
