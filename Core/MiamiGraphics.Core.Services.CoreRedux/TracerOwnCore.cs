using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TracerOwnCore
{
	public static string StateDirFor(string updateRpf)
	{
		return Path.Combine(CoreReduxState.DirFor(updateRpf), "fx");
	}

	public static string JournalFor(string updateRpf)
	{
		return Path.Combine(StateDirFor(updateRpf), Path.GetFileName(updateRpf).ToLowerInvariant() + ".fxundo");
	}

	public static async Task<TracerOwnCoreResult> TryApplyAsync(MgCore core, string gtaRoot, string updateRpf, string keysDir, string? cleanBase, string cacheDir, string mode, TracerOwnService.State st, Action<string>? log = null)
	{
		Stopwatch sw = Stopwatch.StartNew();
		string text = TracerOwnCoreSwitch.DisabledReason();
		if (text != null)
		{
			return No(text, null, 0L, 0L);
		}
		string text2 = mode;
		if ((!(text2 == "all") && !(text2 == "others")) || 1 == 0)
		{
			return No("fx.bad_mode", null, 0L, 0L);
		}
		string work = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "tracer_own_core_" + Guid.NewGuid().ToString("N"));
		try
		{
			List<TracerOwnService.LiveCore> before = await Task.Run(() => TracerOwnService.ReadLiveCores(updateRpf)).ConfigureAwait(continueOnCapturedContext: false);
			if (before.Count == 0)
			{
				return No("fx.no_cores", null, 0L, 0L);
			}
			TracerOwnService.Staging staging = await Task.Run(() => TracerOwnService.Stage(before, mode, st, work)).ConfigureAwait(continueOnCapturedContext: false);
			long prepareMs = sw.ElapsedMilliseconds;
			TracerOwnService.State next = new TracerOwnService.State
			{
				Mode = mode,
				At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
				Journal = staging.Journal
			};
			int changed = Enumerable.Count(staging.Cores, (TracerOwnService.StagedCore c) => c.Changed);
			if (changed == 0)
			{
				return new TracerOwnCoreResult
				{
					Applied = true,
					Written = 0,
					Skipped = staging.Skipped,
					State = next,
					Ms = sw.ElapsedMilliseconds,
					PrepareMs = prepareMs
				};
			}
			if (staging.Reverted)
			{
				return No("fx.prev_edit_in_file", null, 0L, 0L);
			}
			string text3 = StateDirFor(updateRpf);
			string journal = JournalFor(updateRpf);
			Directory.CreateDirectory(text3);
			Directory.CreateDirectory(cacheDir);
			bool flag = string.Equals(Path.GetFullPath(updateRpf), Path.GetFullPath(Path.Combine(gtaRoot, "update", "update.rpf")), StringComparison.OrdinalIgnoreCase);
			Stopwatch csw = Stopwatch.StartNew();
			MgCoreResult r;
			try
			{
				r = await core.FxApply(gtaRoot, cacheDir, Path.Combine(text3, "state"), journal, new Dictionary<string, object> { ["tracer_own"] = mode }, keysDir, string.IsNullOrWhiteSpace(cleanBase) ? null : cleanBase, flag ? null : updateRpf).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				r = MgCoreResult.Failure(100, "core.exception", ex.Message);
			}
			long coreMs = csw.ElapsedMilliseconds;
			if (!r.Ok)
			{
				bool flag2 = await UndoAsync(core, updateRpf, journal, log).ConfigureAwait(continueOnCapturedContext: false);
				string reason = (string.IsNullOrEmpty(r.Error?.Key) ? "core.unknown" : r.Error.Key);
				return No(reason, CoreReduxInstaller.Scrub(r.Error?.Message ?? ""), coreMs, 0L, !flag2);
			}
			Stopwatch vsw = Stopwatch.StartNew();
			string wrong = await Task.Run(() => Mismatch(updateRpf, staging)).ConfigureAwait(continueOnCapturedContext: false);
			long verifyMs = vsw.ElapsedMilliseconds;
			if (wrong != null)
			{
				bool flag3 = await UndoAsync(core, updateRpf, journal, log).ConfigureAwait(continueOnCapturedContext: false);
				return No("fx.parity", wrong, coreMs, verifyMs, !flag3);
			}
			CoreJournalRecovery.Confirm(journal);
			log?.Invoke($"fx.apply: ядер {changed}, подготовка C# {prepareMs} мс, ядро {coreMs} мс ({Times(r.Result)}), сверка {verifyMs} мс");
			return new TracerOwnCoreResult
			{
				Applied = true,
				Written = changed,
				Skipped = staging.Skipped,
				State = next,
				Ms = sw.ElapsedMilliseconds,
				PrepareMs = prepareMs,
				CoreMs = coreMs,
				VerifyMs = verifyMs
			};
		}
		catch (Exception ex2)
		{
			return No("fx.mg_exception", ex2.GetType().Name, 0L, 0L);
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
		TracerOwnCoreResult No(string reason2, string? detail = null, long coreMs2 = 0L, long verifyMs2 = 0L, bool undoFailed = false)
		{
			return new TracerOwnCoreResult
			{
				Applied = false,
				Reason = reason2,
				Detail = detail,
				Ms = sw.ElapsedMilliseconds,
				CoreMs = coreMs2,
				VerifyMs = verifyMs2,
				UndoFailed = undoFailed
			};
		}
	}

	internal static string? Mismatch(string updateRpf, TracerOwnService.Staging staging)
	{
		Dictionary<string, byte[]> source = PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, staging.Cores.Select((TracerOwnService.StagedCore c) => c.Core.Path).ToList());
		foreach (TracerOwnService.StagedCore s in staging.Cores)
		{
			byte[] value = source.FirstOrDefault((KeyValuePair<string, byte[]> a) => string.Equals(a.Key, s.Core.Path, StringComparison.OrdinalIgnoreCase)).Value;
			if (value == null || value.Length <= 0)
			{
				return s.Core.Path + ": пропало";
			}
			byte[] array = (s.Changed ? File.ReadAllBytes(s.File) : s.Core.Bytes);
			if (!value.AsSpan().SequenceEqual(array) && TracerLodGate.ContentSha(value) != TracerLodGate.ContentSha(array))
			{
				return s.Core.Path + (s.Changed ? ": содержимое не то, что у C#" : ": ядро изменило файл, который C# не трогал");
			}
		}
		return null;
	}

	private static async Task<bool> UndoAsync(MgCore core, string updateRpf, string journal, Action<string>? log)
	{
		if (!File.Exists(journal))
		{
			return true;
		}
		try
		{
			string text = await Task.Run(() => CoreJournalRecovery.RollBack(core, updateRpf, journal)).ConfigureAwait(continueOnCapturedContext: false);
			if (text == null)
			{
				return true;
			}
			log?.Invoke("fx.apply: откат записи ядра не прошёл (" + text + ")");
			return false;
		}
		catch (Exception ex)
		{
			log?.Invoke("fx.apply: откат записи ядра не прошёл (" + ex.GetType().Name + ")");
			return false;
		}
	}

	private static string Times(JsonElement res)
	{
		if (res.ValueKind != JsonValueKind.Object || !res.TryGetProperty("ms", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return "";
		}
		return string.Join(", ", from p in value.EnumerateObject()
			where p.Value.ValueKind == JsonValueKind.Number
			select $"{p.Name} {(long)p.Value.GetDouble()}");
	}
}
