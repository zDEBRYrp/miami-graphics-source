using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.Services.SvoyRedux;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TailInPlaceCore
{
	private const string Area = "tail-inplace";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static Func<string?> _keys = () => GunSoundKeys.FindKeysDir();

	public static string JournalFor(string updateRpf)
	{
		return Path.Combine(CoreReduxState.DirFor(updateRpf), "tail", Path.GetFileName(updateRpf).ToLowerInvariant() + ".tail.undo");
	}

	internal static void UseForTests(Func<MgCoreLoadResult>? load, Func<string?>? keys)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_keys = keys ?? ((Func<string>)(() => GunSoundKeys.FindKeysDir()));
	}

	public static async Task<TailInPlaceResult<T>> RunAsync<T>(string updateRpf, Func<T> feature, Func<T, bool> ok, IReadOnlyList<string>? stateDirs = null, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch sw = Stopwatch.StartNew();
		string text = TailLayersSwitch.DisabledReason();
		if (text != null)
		{
			return Refuse(text);
		}
		if (!File.Exists(updateRpf))
		{
			return Refuse("mg.no_target");
		}
		string text2 = JournalFor(updateRpf);
		if (File.Exists(text2) && !File.Exists(text2 + ".ok"))
		{
			return Refuse("tail.journal_pending");
		}
		MgCoreLoadResult mgCoreLoadResult = _load();
		MgCore core = mgCoreLoadResult.Core;
		if (core == null)
		{
			return Refuse(CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason));
		}
		string keys = _keys();
		if (keys == null)
		{
			return Refuse("mg.no_keys");
		}
		string work = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "tail_inplace_" + Guid.NewGuid().ToString("N").Substring(0, 10));
		List<(string Dir, string? Copy)> saved = SaveDirs(stateDirs, Path.Combine(work, "state"));
		try
		{
			T value;
			string fault;
			int patches;
			IReadOnlyList<SvoyLayerView.Op> ops;
			using (SvoyLayerView view = await Task.Run(() => SvoyLayerView.Open(updateRpf, null), ct))
			{
				view.BeginLayer();
				using (TailLayerScope scope = TailLayerScope.Enter(view, updateRpf, guardLive: false))
				{
					value = await Task.Run(feature, ct);
					fault = scope.Fault;
					patches = scope.Patches;
				}
				ops = view.EndLayer();
			}
			if (fault != null)
			{
				RestoreDirs(saved);
				return Refuse(fault);
			}
			if (!ok(value))
			{
				RestoreDirs(saved);
				return Refuse("tail.feature_failed");
			}
			if (patches == 0 || ops.Count == 0)
			{
				return new TailInPlaceResult<T>(value, Done: true, null, 0, sw.ElapsedMilliseconds);
			}
			Dictionary<string, object> layer = SvoyLayerView.ToCoreLayer(ops, Path.Combine(work, "files"), "tail-inplace", 0, null);
			Dictionary<string, object> plan = new Dictionary<string, object> { ["ops"] = PlanOps(layer) };
			string journal = JournalFor(updateRpf);
			Directory.CreateDirectory(Path.GetDirectoryName(journal));
			string fullPath = Path.GetFullPath(updateRpf);
			bool? verifyAfter = true;
			CancellationToken ct2 = ct;
			MgCoreResult mgCoreResult = await core.RpfApply(fullPath, journal, plan, null, keys, null, "update.rpf", verifyAfter, null, null, ct2);
			if (!mgCoreResult.Ok)
			{
				string text3 = CoreJournalRecovery.RollBack(core, Path.GetFullPath(updateRpf), journal);
				RestoreDirs(saved);
				return Refuse((mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}") + ((text3 == null) ? "" : ("+undo_" + text3)));
			}
			CoreJournalRecovery.Confirm(journal);
			CorePrimary.Log("tail-inplace", "rpf.apply", "core", null, sw.ElapsedMilliseconds);
			return new TailInPlaceResult<T>(value, Done: true, null, ops.Count, sw.ElapsedMilliseconds);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			RestoreDirs(saved);
			throw;
		}
		catch (Exception ex2)
		{
			RestoreDirs(saved);
			return Refuse("tail.exception:" + ex2.GetType().Name);
		}
		finally
		{
			try
			{
				Directory.Delete(work, recursive: true);
			}
			catch
			{
			}
		}
		TailInPlaceResult<T> Refuse(string why, T? value2 = default(T?))
		{
			if (why != "tail.feature_failed" && !why.StartsWith("switch.", StringComparison.Ordinal))
			{
				CorePrimary.Log("tail-inplace", "rpf.apply", "refused", why, sw.ElapsedMilliseconds);
			}
			else
			{
				Console.WriteLine("[MgCore] tail-inplace: " + why);
			}
			return new TailInPlaceResult<T>(value2, Done: false, why, 0, sw.ElapsedMilliseconds);
		}
	}

	internal static List<Dictionary<string, object?>> PlanOps(Dictionary<string, object?> layer)
	{
		List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
		foreach (Dictionary<string, object> item in (List<Dictionary<string, object>>)layer["ops"])
		{
			string value = (string)item["path"];
			if (item.TryGetValue("delete", out var value2) && value2 is bool && (bool)value2)
			{
				list.Add(new Dictionary<string, object>
				{
					["op"] = "delete",
					["path"] = value
				});
				continue;
			}
			list.Add(new Dictionary<string, object>
			{
				["op"] = "add",
				["path"] = value,
				["payload"] = new Dictionary<string, object> { ["file"] = item["file"] },
				["compression"] = item["compression"]
			});
		}
		return list;
	}

	private static List<(string Dir, string? Copy)> SaveDirs(IReadOnlyList<string>? dirs, string root)
	{
		List<(string, string)> list = new List<(string, string)>();
		if (dirs == null)
		{
			return list;
		}
		int num = 0;
		foreach (string dir in dirs)
		{
			string text = null;
			try
			{
				if (Directory.Exists(dir))
				{
					text = Path.Combine(root, num++.ToString());
					CopyDir(dir, text);
				}
			}
			catch
			{
				text = null;
			}
			list.Add((dir, text));
		}
		return list;
	}

	private static void RestoreDirs(List<(string Dir, string? Copy)> saved)
	{
		foreach (var (text, text2) in saved)
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
				if (text2 != null)
				{
					CopyDir(text2, text);
				}
			}
			catch
			{
			}
		}
	}

	private static void CopyDir(string from, string to)
	{
		Directory.CreateDirectory(to);
		foreach (string item in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
		{
			string text = Path.Combine(to, Path.GetRelativePath(from, item));
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.Copy(item, text, overwrite: true);
		}
	}
}
