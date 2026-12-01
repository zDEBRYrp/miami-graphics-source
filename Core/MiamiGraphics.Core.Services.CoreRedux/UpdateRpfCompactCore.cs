using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class UpdateRpfCompactCore
{
	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static Func<string?> _keys = () => GunSoundKeys.FindKeysDir();

	internal static void UseForTests(Func<MgCoreLoadResult>? load, Func<string?>? keys)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_keys = keys ?? ((Func<string>)(() => GunSoundKeys.FindKeysDir()));
	}

	public static string? DisabledReason()
	{
		if (Environment.GetEnvironmentVariable("MG_CORE") == "0")
		{
			return "switch.env_core";
		}
		if (!CoreReduxSettings.Core)
		{
			return "switch.setting_core";
		}
		return null;
	}

	public static async Task<UpdateRpfCompactResult> CompactAsync(string updateRpf, Func<RpfSpace, bool> worth, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch sw = Stopwatch.StartNew();
		if (!File.Exists(updateRpf))
		{
			return No("mg.no_target");
		}
		RpfSpace? rpfSpace = UpdateRpfSpace.TryMeasure(updateRpf);
		if (rpfSpace.HasValue)
		{
			RpfSpace b = rpfSpace.GetValueOrDefault();
			if (!worth(b))
			{
				return No("compact.not_needed", b);
			}
			string text = DisabledReason();
			if (text != null)
			{
				return No(text, b);
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				return No(CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), b);
			}
			string text2 = _keys();
			if (text2 == null)
			{
				return No("mg.no_keys", b);
			}
			ct.ThrowIfCancellationRequested();
			string full = Path.GetFullPath(updateRpf);
			MgCoreResult mgCoreResult;
			try
			{
				mgCoreResult = ((!CoreReduxState.HasState(full)) ? (await core.RpfCompact(full, text2, "update.rpf", true, progress).ConfigureAwait(continueOnCapturedContext: false)) : (await core.InstallCompact(full, text2, CoreReduxState.JournalFor(full), null, progress, default, "update.rpf").ConfigureAwait(continueOnCapturedContext: false)));
			}
			catch (Exception ex)
			{
				return Checked(No("core.exception:" + ex.GetType().Name, b), full);
			}
			if (!mgCoreResult.Ok)
			{
				return Checked(No(string.IsNullOrEmpty(mgCoreResult.Error?.Key) ? $"core.code_{mgCoreResult.Code}" : mgCoreResult.Error.Key, b), full);
			}
			RpfSpace? rpfSpace2 = UpdateRpfSpace.TryMeasure(full);
			string registry = ((mgCoreResult.Result.ValueKind == JsonValueKind.Object && mgCoreResult.Result.TryGetProperty("registry", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null);
			if (rpfSpace2.HasValue)
			{
				RpfSpace valueOrDefault = rpfSpace2.GetValueOrDefault();
				if (valueOrDefault.Entries != b.Entries)
				{
					return new UpdateRpfCompactResult(Done: false, $"compact.entries_changed:{b.Entries}->{valueOrDefault.Entries}", b, valueOrDefault, sw.ElapsedMilliseconds, registry);
				}
				return new UpdateRpfCompactResult(Done: true, null, b, valueOrDefault, sw.ElapsedMilliseconds, registry);
			}
			return new UpdateRpfCompactResult(Done: false, "compact.unreadable_after", b, null, sw.ElapsedMilliseconds, registry);
		}
		return No("mg.unreadable");
		UpdateRpfCompactResult No(string why, RpfSpace? before = null)
		{
			return new UpdateRpfCompactResult(Done: false, why, before, null, sw.ElapsedMilliseconds);
		}
	}

	private static UpdateRpfCompactResult Checked(UpdateRpfCompactResult r, string updateRpf)
	{
		if (UpdateRpfSpace.TryMeasure(updateRpf).HasValue)
		{
			return r;
		}
		return r with
		{
			Reason = r.Reason + "+unreadable_after"
		};
	}
}
