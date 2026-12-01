using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class LegitPrimary
{
	public sealed record Args(string? Manifest, string? Patch, string? Target, string? Clean, string? Game, string? Keys, string? PsoNames);

	public const string Redux = "legit_redux";

	public const string Update = "legit_update";

	public const string ReduxOp = "legit.redux";

	public const string UpdateOp = "legit.update_rpf";

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static Func<MgCore, string, Args, CancellationToken, Task<MgCoreResult>> _run = RunReal;

	internal static TimeSpan Timeout { get; private set; } = TimeSpan.FromSeconds(60.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_legit_primary");

	private static Task<MgCoreResult> RunReal(MgCore core, string op, Args a, CancellationToken ct)
	{
		if (!(op == "legit.redux"))
		{
			return core.RunAsync("legit.update_rpf", new Dictionary<string, object>
			{
				["target"] = a.Target,
				["clean"] = a.Clean,
				["game"] = a.Game,
				["keys"] = a.Keys,
				["pso_names"] = a.PsoNames
			}, null, ct);
		}
		return core.LegitRedux(a.Manifest, a.Patch, a.Clean, a.Game, a.Keys, a.PsoNames, ct);
	}

	public static async Task<LegitReport> CheckReduxAsync(string label, string id, string manifestJson, string? cacheDir, string? cleanRpf, string? gtaRoot, string? keysDir, Func<Task<LegitReport>> csharp)
	{
		if (CorePrimary.On("legit_redux"))
		{
			LegitReport legitReport = await TryAsync("legit_redux", "legit.redux", label, manifestJson, cacheDir, null, cleanRpf, gtaRoot, keysDir).ConfigureAwait(continueOnCapturedContext: false);
			if (legitReport == null)
			{
				legitReport = await csharp().ConfigureAwait(continueOnCapturedContext: false);
			}
			return legitReport;
		}
		LegitCoreShadow.Ticket shadow = LegitCoreShadow.Start(label, id, manifestJson, cacheDir, cleanRpf, gtaRoot, keysDir);
		Stopwatch sw = Stopwatch.StartNew();
		LegitReport legitReport2;
		try
		{
			legitReport2 = await csharp().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception e)
		{
			LegitCoreShadow.MgFailed(shadow, e, sw.ElapsedMilliseconds);
			throw;
		}
		LegitCoreShadow.Finish(shadow, legitReport2, sw.ElapsedMilliseconds);
		return legitReport2;
	}

	public static async Task<LegitReport> CheckUpdateRpfAsync(string label, string target, string? cleanRpf, string? gtaRoot, string? keysDir, Func<Task<LegitReport>> csharp)
	{
		if (CorePrimary.On("legit_update"))
		{
			LegitReport legitReport = await TryAsync("legit_update", "legit.update_rpf", label, null, null, target, cleanRpf, gtaRoot, keysDir).ConfigureAwait(continueOnCapturedContext: false);
			if (legitReport != null)
			{
				return legitReport;
			}
		}
		return await csharp().ConfigureAwait(continueOnCapturedContext: false);
	}

	private static async Task<LegitReport?> TryAsync(string area, string op, string label, string? manifestJson, string? cacheDir, string? target, string? cleanRpf, string? gtaRoot, string? keysDir)
	{
		Stopwatch sw = Stopwatch.StartNew();
		string result = "error";
		string key = "legit.exception";
		string msg = null;
		string dir = "";
		try
		{
			if (string.IsNullOrWhiteSpace(keysDir) || !File.Exists(Path.Combine(keysDir, "gtav_ng_key.dat")))
			{
				result = "refused";
				key = "legit.no_keys";
				return null;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				msg = mgCoreLoadResult.Message;
				return null;
			}
			string psoNames = LegitCoreShadow.PsoNamesDir();
			string text = null;
			string text2 = null;
			if (op == "legit.redux")
			{
				dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				Directory.CreateDirectory(dir);
				text = Path.Combine(dir, "manifest.json");
				File.WriteAllText(text, manifestJson ?? "", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				text2 = cacheDir;
				if (string.IsNullOrWhiteSpace(text2) || !Directory.Exists(text2))
				{
					text2 = Path.Combine(dir, "no_patch");
					Directory.CreateDirectory(text2);
				}
			}
			Args arg = new Args(text, text2, target, (!string.IsNullOrWhiteSpace(cleanRpf) && File.Exists(cleanRpf)) ? cleanRpf : null, string.IsNullOrWhiteSpace(gtaRoot) ? null : gtaRoot, keysDir, psoNames);
			MgCoreResult mgCoreResult;
			using (CancellationTokenSource cts = new CancellationTokenSource(Timeout))
			{
				Task<MgCoreResult> job = _run(core, op, arg, cts.Token);
				if (await Task.WhenAny(job, Task.Delay(Timeout + TimeSpan.FromSeconds(5.0))).ConfigureAwait(continueOnCapturedContext: false) != job || (cts.IsCancellationRequested && !job.IsCompletedSuccessfully))
				{
					job.ContinueWith((Task<MgCoreResult> t) => t.Exception, TaskScheduler.Default);
					result = "error";
					key = "legit.timeout";
					msg = $"{(int)Timeout.TotalSeconds} с";
					return null;
				}
				try
				{
					mgCoreResult = await job.ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					result = "error";
					key = "legit.timeout";
					msg = $"{(int)Timeout.TotalSeconds} с";
					return null;
				}
			}
			if (!mgCoreResult.Ok)
			{
				result = "refused";
				key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				msg = mgCoreResult.Error?.Message;
				return null;
			}
			LegitReport result2;
			try
			{
				result2 = FromCore(mgCoreResult.Result, label);
			}
			catch (Exception ex2)
			{
				result = "error";
				key = "legit.bad_output";
				msg = ex2.GetType().Name + ": " + ex2.Message;
				return null;
			}
			result = "core";
			key = null;
			return result2;
		}
		catch (Exception ex3)
		{
			result = "error";
			key = "legit.exception";
			msg = ex3.GetType().Name + ": " + ex3.Message;
			return null;
		}
		finally
		{
			try
			{
				if (dir.Length > 0)
				{
					Directory.Delete(dir, recursive: true);
				}
			}
			catch
			{
			}
			CorePrimary.Log(area, op, result, key, sw.ElapsedMilliseconds, null, msg);
		}
	}

	public static LegitReport FromCore(JsonElement r, string source)
	{
		LegitReport legitReport = new LegitReport
		{
			Verdict = Enum.Parse<LegitVerdictKind>(r.GetProperty("verdict").GetString() ?? ""),
			VerdictTitle = LegitCoreShadow.Render(r.GetProperty("title")),
			VerdictText = LegitCoreShadow.Render(r.GetProperty("text")),
			VerdictReasons = r.GetProperty("reasons").EnumerateArray().Select(LegitCoreShadow.Render)
				.ToList(),
			Source = source,
			DangerCount = r.GetProperty("danger").GetInt32(),
			WarningCount = r.GetProperty("warning").GetInt32(),
			ChangedCount = r.GetProperty("changed").GetInt32(),
			AddedCount = r.GetProperty("added").GetInt32(),
			DeletedCount = r.GetProperty("deleted").GetInt32(),
			CheckedCount = r.GetProperty("checked").GetInt32(),
			Unverified = (from u in r.GetProperty("unverified").EnumerateArray()
				select u.GetString() ?? "").ToList()
		};
		foreach (JsonElement item in r.GetProperty("findings").EnumerateArray())
		{
			string text = item.GetProperty("change").GetString() ?? "";
			bool flag;
			switch (text)
			{
			case "changed":
			case "added":
			case "deleted":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				throw new FormatException("change: " + text);
			}
			LegitFileFinding legitFileFinding = new LegitFileFinding
			{
				Path = (item.GetProperty("path").GetString() ?? ""),
				Change = text,
				Severity = Enum.Parse<LegitSeverity>(item.GetProperty("severity").GetString() ?? ""),
				CategoryLabel = LegitCoreShadow.Render(item.GetProperty("label")),
				Note = LegitCoreShadow.Render(item.GetProperty("note")),
				FormatOnly = item.GetProperty("format_only").GetBoolean(),
				Size = item.GetProperty("size").GetInt64(),
				WeaponRelated = item.GetProperty("weapon").GetBoolean(),
				WorldRelated = item.GetProperty("world").GetBoolean()
			};
			foreach (JsonElement item2 in item.GetProperty("diffs").EnumerateArray())
			{
				JsonElement property = item2.GetProperty("delta");
				legitFileFinding.FieldDiffs.Add(new LegitFieldDiff
				{
					Owner = (item2.GetProperty("owner").GetString() ?? ""),
					Field = LegitCoreShadow.Render(item2.GetProperty("field")),
					CleanValue = LegitCoreShadow.Render(item2.GetProperty("clean")),
					ModValue = LegitCoreShadow.Render(item2.GetProperty("mod")),
					DeltaPercent = ((property.ValueKind == JsonValueKind.Null) ? ((double?)null) : new double?(property.GetDouble())),
					IsRed = item2.GetProperty("red").GetBoolean()
				});
			}
			legitReport.Findings.Add(legitFileFinding);
		}
		return legitReport;
	}

	public static List<string> Differences(LegitReport a, LegitReport b, int max = 20)
	{
		List<string> d = new List<string>();
		if (a.Verdict != b.Verdict)
		{
			Add("verdict", a.Verdict, b.Verdict);
		}
		if (a.VerdictTitle != b.VerdictTitle)
		{
			Add("title", a.VerdictTitle, b.VerdictTitle);
		}
		if (a.VerdictText != b.VerdictText)
		{
			Add("text", a.VerdictText, b.VerdictText);
		}
		if (!a.VerdictReasons.SequenceEqual(b.VerdictReasons))
		{
			Add("reasons", string.Join(" / ", a.VerdictReasons), string.Join(" / ", b.VerdictReasons));
		}
		(int, int, int, int, int, int) tuple = (a.DangerCount, a.WarningCount, a.ChangedCount, a.AddedCount, a.DeletedCount, a.CheckedCount);
		(int, int, int, int, int, int) tuple2 = (b.DangerCount, b.WarningCount, b.ChangedCount, b.AddedCount, b.DeletedCount, b.CheckedCount);
		(int, int, int, int, int, int) tuple3 = tuple;
		(int, int, int, int, int, int) tuple4 = tuple2;
		if (tuple3.Item1 != tuple4.Item1 || tuple3.Item2 != tuple4.Item2 || tuple3.Item3 != tuple4.Item3 || tuple3.Item4 != tuple4.Item4 || tuple3.Item5 != tuple4.Item5 || tuple3.Item6 != tuple4.Item6)
		{
			Add("counts", tuple, tuple2);
		}
		if (!a.Unverified.SequenceEqual(b.Unverified))
		{
			Add("unverified", a.Unverified.Count, b.Unverified.Count);
		}
		if (a.Findings.Count != b.Findings.Count)
		{
			Add("findings", a.Findings.Count, b.Findings.Count);
		}
		for (int i = 0; i < Math.Min(a.Findings.Count, b.Findings.Count); i++)
		{
			if (d.Count >= max)
			{
				break;
			}
			LegitFileFinding legitFileFinding = a.Findings[i];
			LegitFileFinding legitFileFinding2 = b.Findings[i];
			string text = $"finding[{i}]";
			if (legitFileFinding.Path != legitFileFinding2.Path)
			{
				Add(text + ".path", legitFileFinding.Path, legitFileFinding2.Path);
			}
			if (legitFileFinding.Change != legitFileFinding2.Change)
			{
				Add(text + ".change", legitFileFinding.Change, legitFileFinding2.Change);
			}
			if (legitFileFinding.Severity != legitFileFinding2.Severity)
			{
				Add(text + ".severity", legitFileFinding.Severity, legitFileFinding2.Severity);
			}
			if (legitFileFinding.CategoryLabel != legitFileFinding2.CategoryLabel)
			{
				Add(text + ".label", legitFileFinding.CategoryLabel, legitFileFinding2.CategoryLabel);
			}
			if (legitFileFinding.Note != legitFileFinding2.Note)
			{
				Add(text + ".note", legitFileFinding.Note, legitFileFinding2.Note);
			}
			if (legitFileFinding.FormatOnly != legitFileFinding2.FormatOnly)
			{
				Add(text + ".format_only", legitFileFinding.FormatOnly, legitFileFinding2.FormatOnly);
			}
			if (legitFileFinding.Size != legitFileFinding2.Size)
			{
				Add(text + ".size", legitFileFinding.Size, legitFileFinding2.Size);
			}
			if (legitFileFinding.WeaponRelated != legitFileFinding2.WeaponRelated)
			{
				Add(text + ".weapon", legitFileFinding.WeaponRelated, legitFileFinding2.WeaponRelated);
			}
			if (legitFileFinding.WorldRelated != legitFileFinding2.WorldRelated)
			{
				Add(text + ".world", legitFileFinding.WorldRelated, legitFileFinding2.WorldRelated);
			}
			if (legitFileFinding.FieldDiffs.Count != legitFileFinding2.FieldDiffs.Count)
			{
				Add(text + ".diffs", legitFileFinding.FieldDiffs.Count, legitFileFinding2.FieldDiffs.Count);
			}
			for (int j = 0; j < Math.Min(legitFileFinding.FieldDiffs.Count, legitFileFinding2.FieldDiffs.Count); j++)
			{
				if (d.Count >= max)
				{
					break;
				}
				LegitFieldDiff legitFieldDiff = legitFileFinding.FieldDiffs[j];
				LegitFieldDiff legitFieldDiff2 = legitFileFinding2.FieldDiffs[j];
				if (legitFieldDiff.Owner != legitFieldDiff2.Owner || legitFieldDiff.Field != legitFieldDiff2.Field || legitFieldDiff.CleanValue != legitFieldDiff2.CleanValue || legitFieldDiff.ModValue != legitFieldDiff2.ModValue || legitFieldDiff.DeltaPercent != legitFieldDiff2.DeltaPercent || legitFieldDiff.IsRed != legitFieldDiff2.IsRed)
				{
					Add($"{text}.diff[{j}] {legitFileFinding.Path}", Diff(legitFieldDiff), Diff(legitFieldDiff2));
				}
			}
		}
		return d;
		void Add(string what, object? x, object? y)
		{
			if (d.Count < max)
			{
				d.Add($"{what}: {Show(x)} | {Show(y)}");
			}
		}
	}

	private static string Diff(LegitFieldDiff f)
	{
		return $"{f.Owner}.{f.Field} {f.CleanValue}→{f.ModValue} {f.DeltaPercent?.ToString("R", CultureInfo.InvariantCulture) ?? "-"}{(f.IsRed ? " red" : "")}";
	}

	private static string Show(object? o)
	{
		string text = o?.ToString() ?? "null";
		if (text.Length <= 160)
		{
			return text;
		}
		return text.Substring(0, 160) + "…";
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null, Func<MgCore, string, Args, CancellationToken, Task<MgCoreResult>>? run = null, TimeSpan? timeout = null)
	{
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_run = run ?? new Func<MgCore, string, Args, CancellationToken, Task<MgCoreResult>>(RunReal);
		Timeout = timeout ?? TimeSpan.FromSeconds(60.0);
	}
}
