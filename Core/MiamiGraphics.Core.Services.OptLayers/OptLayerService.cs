using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerService
{
	private readonly string _updateRpf;

	private readonly OptLayerBuilder _builder;

	private readonly OptLayerStore _store;

	private readonly Action<string, IReadOnlyList<OptLayerOp>> _apply;

	private readonly Func<string, OptLayerPackService.Snapshot> _snapshot;

	private readonly long _maxUpdateRpfBytes;

	public const long DefaultMaxUpdateRpfBytes = 3984588800L;

	public OptLayerService(string updateRpf, OptLayerBuilder builder, OptLayerStore store, Action<string, IReadOnlyList<OptLayerOp>>? apply = null, Func<string, OptLayerPackService.Snapshot>? snapshot = null, long maxUpdateRpfBytes = 3984588800L)
	{
		_updateRpf = updateRpf;
		_builder = builder;
		_store = store;
		_apply = apply ?? new Action<string, IReadOnlyList<OptLayerOp>>(OptLayerPackService.Apply);
		_snapshot = snapshot ?? new Func<string, OptLayerPackService.Snapshot>(OptLayerPackService.Read);
		_maxUpdateRpfBytes = maxUpdateRpfBytes;
	}

	public static string GameStamp(string gtaRoot)
	{
		try
		{
			IEnumerable<string> values = Directory.EnumerateFiles(gtaRoot, "*.rpf").Append(Path.Combine(gtaRoot, "update", "update.rpf")).Where(File.Exists)
				.OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase)
				.Select((string p) =>
				{
					FileInfo fileInfo = new FileInfo(p);
					return $"{fileInfo.Name}:{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}";
				});
			return string.Join(";", values);
		}
		catch
		{
			return "";
		}
	}

	public IReadOnlyList<OptLayerStatus> Status()
	{
		OptLayerState state = _store.Load();
		OptLayerPackService.Snapshot snap = null;
		try
		{
			snap = _snapshot(_updateRpf);
		}
		catch
		{
		}
		return OptLayerCatalog.All.Select((OptLayerDef def) =>
		{
			OptLayerRecord optLayerRecord = state.Layers.FirstOrDefault((OptLayerRecord l) => string.Equals(l.Id, def.Id, StringComparison.OrdinalIgnoreCase));
			bool flag = optLayerRecord?.Installed ?? false;
			bool drift = flag && (object)snap != null && !IsPresent(def, optLayerRecord, snap);
			return new OptLayerStatus(def, flag, drift, optLayerRecord?.Stats, optLayerRecord?.Estimate, optLayerRecord?.EstimateSize);
		}).ToList();
	}

	private static bool IsPresent(OptLayerDef def, OptLayerRecord r, OptLayerPackService.Snapshot snap)
	{
		if (def.Kind == OptLayerKind.Container)
		{
			return snap.Containers.Contains(def.ContainerFile);
		}
		string value;
		return snap.EntrySha.TryGetValue(def.EntryPath, out value) && value == r.Sha256;
	}

	public OptLayerStats Estimate(string id, string stamp, Action<int, string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		OptLayerBuild build = _builder.Build(id, progress, ct);
		try
		{
			_store.Update((OptLayerState s) =>
			{
				OptLayerRecord optLayerRecord = _store.Get(s, id);
				optLayerRecord.Estimate = build.Stats;
				optLayerRecord.EstimateStamp = stamp;
				optLayerRecord.EstimateSize = build.PayloadLength;
			});
			return build.Stats;
		}
		finally
		{
			if (build != null)
			{
				((IDisposable)build).Dispose();
			}
		}
	}

	public OptLayerOutcome Install(string id, Action<int, string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		OptLayerDef def;
		try
		{
			def = OptLayerCatalog.Get(id);
		}
		catch (OptLayerException ex)
		{
			return new OptLayerOutcome(Success: false, ex.Code, ex.Subject, null);
		}
		OptLayerBuild build;
		try
		{
			build = _builder.Build(def.Id, progress, ct);
		}
		catch (OptLayerException ex2)
		{
			return new OptLayerOutcome(Success: false, ex2.Code, ex2.Subject, null);
		}
		using (build)
		{
			if (def.Kind == OptLayerKind.Container && File.Exists(_updateRpf))
			{
				long length = new FileInfo(_updateRpf).Length;
				if (length + build.PayloadLength > _maxUpdateRpfBytes)
				{
					return new OptLayerOutcome(Success: false, OptLayerError.TooBig, (length + build.PayloadLength).ToString(), build.Stats);
				}
			}
			OptLayerState optLayerState = _store.Load();
			OptLayerRecord optLayerRecord = optLayerState.Layers.FirstOrDefault((OptLayerRecord l) => string.Equals(l.Id, def.Id, StringComparison.OrdinalIgnoreCase));
			List<OptLayerOp> list = new List<OptLayerOp>();
			List<string> also = new List<string>();
			foreach (OptLayerDef other in OptLayerCatalog.ExclusiveWith(def.Id))
			{
				OptLayerRecord? optLayerRecord2 = optLayerState.Layers.FirstOrDefault((OptLayerRecord l) => string.Equals(l.Id, other.Id, StringComparison.OrdinalIgnoreCase));
				if (optLayerRecord2 != null && optLayerRecord2.Installed)
				{
					list.Add(new OptLayerOp.DropContainer(other));
					also.Add(other.Id);
				}
			}
			bool keepOldBackup = false;
			if (def.Kind == OptLayerKind.Container)
			{
				list.Add(new OptLayerOp.PutContainer(def, build.ContainerPath));
			}
			else
			{
				keepOldBackup = optLayerRecord != null && optLayerRecord.Installed && optLayerRecord.Sha256 != null && build.Live != null && OptLayerPackService.Sha(build.Live) == optLayerRecord.Sha256 && _store.ReadBackup(def.Id) != null;
				if (!keepOldBackup && build.Live != null)
				{
					_store.SaveBackup(def.Id, build.Live);
				}
				list.Add(new OptLayerOp.PutEntry(def, build.Entry));
			}
			_apply(_updateRpf, list);
			_store.Update((OptLayerState s) =>
			{
				foreach (string item in also)
				{
					OptLayerRecord optLayerRecord3 = _store.Get(s, item);
					optLayerRecord3.Installed = false;
					optLayerRecord3.Sha256 = null;
				}
				OptLayerRecord optLayerRecord4 = _store.Get(s, def.Id);
				optLayerRecord4.Installed = true;
				optLayerRecord4.InstalledAt = DateTime.UtcNow;
				optLayerRecord4.Sha256 = build.Sha256;
				optLayerRecord4.Stats = build.Stats;
				if (def.Kind == OptLayerKind.Entry && !keepOldBackup)
				{
					optLayerRecord4.FromBase = build.EntryFromBase;
					optLayerRecord4.OriginalSha256 = ((build.Live == null) ? null : OptLayerPackService.Sha(build.Live));
				}
			});
			return new OptLayerOutcome(Success: true, null, null, build.Stats, LeftForeign: false, also);
		}
	}

	public OptLayerOutcome Remove(string id)
	{
		OptLayerDef def;
		try
		{
			def = OptLayerCatalog.Get(id);
		}
		catch (OptLayerException ex)
		{
			return new OptLayerOutcome(Success: false, ex.Code, ex.Subject, null);
		}
		OptLayerRecord optLayerRecord = _store.Load().Layers.FirstOrDefault((OptLayerRecord l) => string.Equals(l.Id, def.Id, StringComparison.OrdinalIgnoreCase));
		bool leftForeign = false;
		if (def.Kind == OptLayerKind.Container)
		{
			_apply(_updateRpf, new OptLayerOp[1]
			{
				new OptLayerOp.DropContainer(def)
			});
		}
		else if (optLayerRecord != null && optLayerRecord.Installed)
		{
			_snapshot(_updateRpf).EntrySha.TryGetValue(def.EntryPath, out string value);
			if (value == null || value != optLayerRecord.Sha256)
			{
				leftForeign = true;
			}
			else if (optLayerRecord.FromBase)
			{
				_apply(_updateRpf, new OptLayerOp[1]
				{
					new OptLayerOp.DeleteEntry(def)
				});
			}
			else
			{
				byte[] array = _store.ReadBackup(def.Id);
				if (array == null || (optLayerRecord.OriginalSha256 != null && OptLayerPackService.Sha(array) != optLayerRecord.OriginalSha256))
				{
					return new OptLayerOutcome(Success: false, OptLayerError.SourceMissing, def.EntryPath, optLayerRecord.Stats);
				}
				_apply(_updateRpf, new OptLayerOp[1]
				{
					new OptLayerOp.PutEntry(def, array)
				});
			}
		}
		_store.Update((OptLayerState s) =>
		{
			OptLayerRecord optLayerRecord2 = _store.Get(s, def.Id);
			optLayerRecord2.Installed = false;
			optLayerRecord2.Sha256 = null;
			optLayerRecord2.FromBase = false;
			optLayerRecord2.OriginalSha256 = null;
		});
		if (def.Kind == OptLayerKind.Entry)
		{
			_store.DropBackup(def.Id);
		}
		return new OptLayerOutcome(Success: true, null, null, optLayerRecord?.Stats, leftForeign);
	}

	public (IReadOnlyList<string> Reapplied, IReadOnlyList<string> Failed) Reapply(CancellationToken ct = default(CancellationToken))
	{
		List<OptLayerRecord> list = _store.Load().Layers.Where((OptLayerRecord l) => l.Installed).ToList();
		if (list.Count == 0)
		{
			return (Reapplied: Array.Empty<string>(), Failed: Array.Empty<string>());
		}
		OptLayerPackService.Snapshot snap = _snapshot(_updateRpf);
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		foreach (OptLayerRecord item in list)
		{
			ct.ThrowIfCancellationRequested();
			OptLayerDef def = OptLayerCatalog.Find(item.Id);
			if ((object)def != null && !IsPresent(def, item, snap))
			{
				_store.Update((OptLayerState s) =>
				{
					OptLayerRecord optLayerRecord = _store.Get(s, def.Id);
					optLayerRecord.Installed = false;
					optLayerRecord.Sha256 = null;
				});
				_store.DropBackup(def.Id);
				(Install(def.Id, null, ct).Success ? list2 : list3).Add(def.Id);
			}
		}
		return (Reapplied: list2, Failed: list3);
	}
}
